// PORT: new file (not in the original). MIT license, same as the rest of the port.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

using Microsoft.Xna.Framework.Content.Pipeline;
using Microsoft.Xna.Framework.Graphics;

namespace Boku.ContentPipeline.Effects
{
    /// <summary>
    /// Reads, fixes and rewrites a MonoGame MGFX effect for OpenGL (versions 10 and 11, the layout
    /// read by Microsoft.Xna.Framework.Graphics.Effect.ReadEffect in 3.8.6). It fixes four ways in
    /// which MonoGame's GL effects differ from what XNA did with the same .fx file:
    ///
    /// 1. Dropped uniforms: parameters declared in the source but not read by any shader are
    ///    missing from Effect.Parameters (XNA kept them). They are appended, unbound.
    /// 2. Initializer defaults ("float3 LightWrap = float3(1, .5, .5);") are not applied on GL.
    ///    They are written into the parameter data.
    /// 3. Trimmed matrices: fxc only allocates the registers a shader reads (a float4x4 used as
    ///    mul(float4(v, 1), M) gets 3), and MonoGame takes the parameter's size from one shader
    ///    and writes that many registers everywhere. A float4x4 can come out as "4x3" (the 4th
    ///    register is never written, so w = 0 and translations vanish) or, the other way round,
    ///    a 4x4 write can overflow into the next uniform. Matrix parameters get their declared
    ///    size back, and every constant buffer is re-laid out so each parameter has room for
    ///    everything MonoGame writes.
    /// 4. GLSL register numbering: MojoShader compacts "vs_uniforms_vec4"/"ps_uniforms_vec4"
    ///    (unused registers dropped, relatively addressed arrays even moved, see ARRAYBASE_n),
    ///    while MonoGame places parameters by D3D register. Every "X_cN" and ARRAYBASE_N is
    ///    rewritten to the parameter's place in the new constant buffer layout.
    /// </summary>
    public static class MgfxPatcher
    {
        const int HeaderSize = 10;

        public class Result
        {
            public byte[] Code;
            public List<string> AddedParameters = new List<string>();
            public List<string> Defaults = new List<string>();
            public List<string> ResizedMatrices = new List<string>();
            public int RemappedShaders;
            public List<string> CtabRemapped = new List<string>();
            public int SplitVertexShaders;
            public List<string> Warnings = new List<string>();
        }

        class Pass
        {
            public string Name;
            public int VertexShader, PixelShader;
            public byte[] States;       // blend / depth-stencil / rasterizer blocks, raw
        }

        class Technique
        {
            public string Name;
            public List<Pass> Passes = new List<Pass>();
        }

        class Param
        {
            public EffectParameterClass Class;
            public EffectParameterType Type;
            public string Name;
            public string Semantic;
            public int Rows;
            public int Columns;
            public List<Param> Elements = new List<Param>();
            public List<Param> Members = new List<Param>();
            public float[] Data;            // null when the record carries no data

            /// <summary>Registers MonoGame's ConstantBuffer.SetParameter writes for this parameter.</summary>
            public int Registers
            {
                get
                {
                    if (Elements.Count > 0) return Elements.Sum(e => e.Registers);
                    if (Members.Count > 0) return Members.Sum(m => m.Registers);
                    return Class == EffectParameterClass.Matrix ? Columns : Rows;
                }
            }
        }

        class CBuffer
        {
            public string Name;
            public int Size;
            public List<int> ParamIndices = new List<int>();
            public List<int> Offsets = new List<int>();
            // Filled by the re-layout: (old register base, old span, new register base) per entry.
            public List<int[]> Map = new List<int[]>();
            public int NewRegisters;
        }

        class ShaderRecord
        {
            public bool IsVertex;
            public string SourceFile, Entrypoint;   // version > 10 only
            public byte[] Bytecode;
            public byte[] Samplers;                 // raw sampler block (count byte included)
            public byte[] CBufferIndices;
            public byte[] Attributes;               // raw attribute block (count byte included)
        }

        public static Result Patch(byte[] code, List<HlslUniform> declared, List<D3D9ShaderConstants> constantTables = null)
        {
            var result = new Result();
            int version = code[4];
            if (BitConverter.ToInt32(code, 0) != 0x5846474D /* "MGFX" */ || version < 10 || version > 11)
                throw new InvalidContentException("KoduEffectProcessor: unexpected MGFX header (version " + version + ").");

            var cbuffers = new List<CBuffer>();
            var shaders = new List<ShaderRecord>();
            var parameters = new List<Param>();
            byte[] rest;

            using (var ms = new MemoryStream(code, false))
            using (var r = new BinaryReader(ms))
            {
                ms.Position = HeaderSize;

                int cbCount = r.ReadInt32();
                for (int i = 0; i < cbCount; i++)
                {
                    var cb = new CBuffer { Name = r.ReadString(), Size = r.ReadInt16() };
                    int n = r.ReadInt32();
                    for (int j = 0; j < n; j++)
                    {
                        cb.ParamIndices.Add(r.ReadInt32());
                        cb.Offsets.Add(r.ReadUInt16());
                    }
                    cbuffers.Add(cb);
                }

                int shaderCount = r.ReadInt32();
                for (int i = 0; i < shaderCount; i++)
                {
                    var s = new ShaderRecord { IsVertex = r.ReadBoolean() };
                    if (version > 10)
                    {
                        s.SourceFile = r.ReadString();
                        s.Entrypoint = r.ReadString();
                    }
                    s.Bytecode = r.ReadBytes(r.ReadInt32());

                    int start = (int)ms.Position;
                    int samplers = r.ReadByte();
                    for (int k = 0; k < samplers; k++)
                    {
                        r.ReadBytes(3);                 // type, texture slot, sampler slot
                        if (r.ReadBoolean())
                            r.ReadBytes(3 + 4 + 1 + 4 + 4 + 4);   // address UVW, border color, filter, anisotropy, max mip, mip bias
                        r.ReadString();                 // name
                        r.ReadByte();                   // parameter index
                    }
                    s.Samplers = Slice(code, start, (int)ms.Position);

                    s.CBufferIndices = r.ReadBytes(r.ReadByte());

                    start = (int)ms.Position;
                    int attributes = r.ReadByte();
                    for (int a = 0; a < attributes; a++)
                    {
                        r.ReadString();
                        r.ReadByte();
                        r.ReadByte();
                        r.ReadInt16();
                    }
                    s.Attributes = Slice(code, start, (int)ms.Position);
                    shaders.Add(s);
                }

                parameters = ReadParameters(r);
                rest = Slice(code, (int)ms.Position, code.Length);   // techniques + trailing signature
            }

            DumpIfRequested(cbuffers, shaders, parameters);

            var byName = new Dictionary<string, Param>();
            foreach (Param p in parameters)
                if (!string.IsNullOrEmpty(p.Name) && !byName.ContainsKey(p.Name))
                    byName.Add(p.Name, p);

            // (3) Matrix parameters get their declared size.
            foreach (HlslUniform u in declared)
            {
                Param p;
                if (u.Class != EffectParameterClass.Matrix || !byName.TryGetValue(u.Name, out p) || p.Class != EffectParameterClass.Matrix)
                    continue;
                bool resized = false;
                foreach (Param m in p.Elements.Count > 0 ? p.Elements : new List<Param> { p })
                    resized |= Resize(m, u.Rows, u.Columns);
                if (p.Elements.Count > 0 && (p.Rows != u.Rows || p.Columns != u.Columns))
                {
                    p.Rows = u.Rows;
                    p.Columns = u.Columns;
                    resized = true;
                }
                if (resized)
                    result.ResizedMatrices.Add(u.Name);
            }

            // Arrays get their declared length back (SetValue(T[]) throws on a longer array).
            foreach (HlslUniform u in declared)
            {
                Param p;
                if (u.ArrayLength == 0 || !byName.TryGetValue(u.Name, out p) || p.Elements.Count == 0 || p.Elements.Count >= u.ArrayLength)
                    continue;
                while (p.Elements.Count < u.ArrayLength)
                    p.Elements.Add(FromUniform(new HlslUniform
                    {
                        Class = p.Elements[0].Class, Type = p.Elements[0].Type,
                        Rows = p.Elements[0].Rows, Columns = p.Elements[0].Columns,
                    }, "", false));
                result.ResizedMatrices.Add(u.Name + "[]");
            }

            // (2) Initializer defaults.
            foreach (HlslUniform u in declared)
            {
                Param p;
                if (u.Default == null || !byName.TryGetValue(u.Name, out p) || p.Data == null || p.Data.Length != u.Default.Length)
                    continue;
                if (!p.Data.SequenceEqual(u.Default))
                {
                    Array.Copy(u.Default, p.Data, u.Default.Length);
                    result.Defaults.Add(u.Name);
                }
            }

            // (1) Dropped uniforms.
            foreach (HlslUniform u in declared)
            {
                if (byName.ContainsKey(u.Name))
                    continue;
                Param p = FromUniform(u, u.Name, true);
                parameters.Add(p);
                byName.Add(u.Name, p);
                result.AddedParameters.Add(u.Name);
            }
            if (parameters.Count > 255)
                throw new InvalidContentException("KoduEffectProcessor: more than 255 parameters.");

            // (3) Constant buffer re-layout.
            bool layoutChanged = false;
            foreach (CBuffer cb in cbuffers)
                layoutChanged |= Relayout(cb, parameters, result);

            // (4) GLSL register remap.
            if (constantTables != null && constantTables.Count != shaders.Count)
            {
                result.Warnings.Add(string.Format("{0} D3D constant tables for {1} shaders; GLSL registers follow MonoGame's offsets", constantTables.Count, shaders.Count));
                constantTables = null;
            }
            for (int si = 0; si < shaders.Count; si++)
            {
                ShaderRecord s = shaders[si];
                List<D3D9Constant> ctab = null;
                if (constantTables != null && (s.Entrypoint == null || s.Entrypoint == constantTables[si].Entrypoint))
                    ctab = constantTables[si].Constants;
                byte[] fixedCode = RemapGlsl(s, cbuffers, parameters, ctab, result);
                if (fixedCode != s.Bytecode)
                {
                    s.Bytecode = fixedCode;
                    result.RemappedShaders++;
                }
            }

            // (5) One vertex shader object per program.
            List<Technique> techniques = ReadTechniques(rest, out byte[] trailer);
            result.SplitVertexShaders = SplitVertexShaders(shaders, techniques);
            rest = WriteTechniques(techniques, trailer);

            using (var outMs = new MemoryStream(code.Length + 4096))
            using (var w = new BinaryWriter(outMs))
            {
                w.Write(code, 0, HeaderSize);

                w.Write(cbuffers.Count);
                foreach (CBuffer cb in cbuffers)
                {
                    w.Write(cb.Name);
                    w.Write((short)cb.Size);
                    w.Write(cb.ParamIndices.Count);
                    for (int j = 0; j < cb.ParamIndices.Count; j++)
                    {
                        w.Write(cb.ParamIndices[j]);
                        w.Write((ushort)cb.Offsets[j]);
                    }
                }

                w.Write(shaders.Count);
                foreach (ShaderRecord s in shaders)
                {
                    w.Write(s.IsVertex);
                    if (version > 10)
                    {
                        w.Write(s.SourceFile);
                        w.Write(s.Entrypoint);
                    }
                    w.Write(s.Bytecode.Length);
                    w.Write(s.Bytecode);
                    w.Write(s.Samplers);
                    w.Write((byte)s.CBufferIndices.Length);
                    w.Write(s.CBufferIndices);
                    w.Write(s.Attributes);
                }

                WriteParameters(w, parameters);
                w.Write(rest);
                w.Flush();
                result.Code = outMs.ToArray();
            }
            return result;
        }

        /// <summary>
        /// MonoGame's GL backend caches programs per (vertex shader hash, pixel shader hash) but
        /// stores the attribute locations on the vertex Shader object, refreshed only when a new
        /// program is linked (Shader.GetVertexAttributeLocations). A vertex shader paired with
        /// several pixel shaders keeps the locations of the last program linked; when a pixel
        /// shader leaves some varyings unused the driver can number the attributes differently,
        /// and the other programs then bind e.g. BlendIndices to the wrong location (invisible
        /// skinned trees). An identical vertex shader in another effect can even hit the cache
        /// and never get its locations at all. So every (vertex shader, pixel shader) pair gets
        /// its own vertex shader record, tagged with a unique comment so its hash is unique too.
        /// </summary>
        static int SplitVertexShaders(List<ShaderRecord> shaders, List<Technique> techniques)
        {
            var owner = new Dictionary<int, int>();                 // vertex shader index -> pixel shader it is bound to
            var copies = new Dictionary<long, int>();               // (vs, ps) -> index of the copy
            int added = 0;
            foreach (Technique t in techniques)
            {
                foreach (Pass p in t.Passes)
                {
                    if (p.VertexShader < 0)
                        continue;
                    int bound;
                    if (!owner.TryGetValue(p.VertexShader, out bound))
                    {
                        owner.Add(p.VertexShader, p.PixelShader);
                        continue;
                    }
                    if (bound == p.PixelShader)
                        continue;
                    long key = ((long)p.VertexShader << 32) | (uint)p.PixelShader;
                    int copy;
                    if (!copies.TryGetValue(key, out copy))
                    {
                        ShaderRecord src = shaders[p.VertexShader];
                        shaders.Add(new ShaderRecord
                        {
                            IsVertex = src.IsVertex, SourceFile = src.SourceFile, Entrypoint = src.Entrypoint,
                            Bytecode = src.Bytecode, Samplers = src.Samplers,
                            CBufferIndices = src.CBufferIndices, Attributes = src.Attributes,
                        });
                        copy = shaders.Count - 1;
                        copies.Add(key, copy);
                        added++;
                    }
                    p.VertexShader = copy;
                }
            }

            // Unique tag in every vertex shader (also makes the hash unique across effects).
            for (int i = 0; i < shaders.Count; i++)
            {
                ShaderRecord s = shaders[i];
                if (!s.IsVertex)
                    continue;
                string glsl = Encoding.Latin1.GetString(s.Bytecode);
                if (!glsl.Contains("uniform") && !glsl.Contains("void main"))
                    continue;   // not GLSL
                string tag = "\n// kodu: " + (CurrentEffectName ?? "effect") + " vs" + i + "\n";
                int nul = glsl.IndexOf('\0');
                glsl = nul >= 0 ? glsl.Insert(nul, tag) : glsl + tag;
                s.Bytecode = Encoding.Latin1.GetBytes(glsl);
            }
            return added;
        }

        static List<Technique> ReadTechniques(byte[] rest, out byte[] trailer)
        {
            var list = new List<Technique>();
            using (var ms = new MemoryStream(rest, false))
            using (var r = new BinaryReader(ms))
            {
                int count = r.ReadInt32();
                for (int i = 0; i < count; i++)
                {
                    var t = new Technique { Name = r.ReadString() };
                    if (r.ReadInt32() != 0)
                        throw new InvalidContentException("KoduEffectProcessor: MGFX annotations are not supported.");
                    int passes = r.ReadInt32();
                    for (int k = 0; k < passes; k++)
                    {
                        var p = new Pass { Name = r.ReadString() };
                        if (r.ReadInt32() != 0)
                            throw new InvalidContentException("KoduEffectProcessor: MGFX annotations are not supported.");
                        p.VertexShader = r.ReadInt32();
                        p.PixelShader = r.ReadInt32();
                        int start = (int)ms.Position;
                        if (r.ReadBoolean()) r.ReadBytes(14 + 4);           // blend state
                        if (r.ReadBoolean()) r.ReadBytes(25);               // depth-stencil state
                        if (r.ReadBoolean()) r.ReadBytes(12);               // rasterizer state
                        p.States = Slice(rest, start, (int)ms.Position);
                        t.Passes.Add(p);
                    }
                    list.Add(t);
                }
                trailer = Slice(rest, (int)ms.Position, rest.Length);
            }
            return list;
        }

        static byte[] WriteTechniques(List<Technique> techniques, byte[] trailer)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(techniques.Count);
                foreach (Technique t in techniques)
                {
                    w.Write(t.Name);
                    w.Write(0);
                    w.Write(t.Passes.Count);
                    foreach (Pass p in t.Passes)
                    {
                        w.Write(p.Name);
                        w.Write(0);
                        w.Write(p.VertexShader);
                        w.Write(p.PixelShader);
                        w.Write(p.States);
                    }
                }
                w.Write(trailer);
                w.Flush();
                return ms.ToArray();
            }
        }

        /// <summary>Name of the effect being processed, for the diagnostic dump.</summary>
        [ThreadStatic] public static string CurrentEffectName;

        /// <summary>
        /// Diagnostic: with the environment variable KODU_FX_DUMP set to a folder, writes the
        /// unpatched constant buffers and each shader's GLSL to &lt;folder&gt;/&lt;effect&gt;.txt.
        /// </summary>
        static void DumpIfRequested(List<CBuffer> cbuffers, List<ShaderRecord> shaders, List<Param> parameters)
        {
            string dir = Environment.GetEnvironmentVariable("KODU_FX_DUMP");
            if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(CurrentEffectName))
                return;
            Directory.CreateDirectory(dir);
            var sb = new StringBuilder();
            for (int i = 0; i < cbuffers.Count; i++)
            {
                CBuffer cb = cbuffers[i];
                sb.AppendLine(string.Format("cbuffer {0} '{1}' size={2}", i, cb.Name, cb.Size));
                for (int j = 0; j < cb.ParamIndices.Count; j++)
                {
                    Param p = parameters[cb.ParamIndices[j]];
                    sb.AppendLine(string.Format("    @{0,5} (c{1}) {2} {3}x{4} elems={5}", cb.Offsets[j], cb.Offsets[j] / 16, p.Name, p.Rows, p.Columns, p.Elements.Count));
                }
            }
            for (int i = 0; i < shaders.Count; i++)
            {
                ShaderRecord s = shaders[i];
                sb.AppendLine(string.Format("===== shader {0} {1} {2} cbuffers=[{3}]", i, s.IsVertex ? "VS" : "PS", s.Entrypoint, string.Join(",", s.CBufferIndices)));
                sb.AppendLine(Encoding.Latin1.GetString(s.Bytecode));
            }
            File.WriteAllText(Path.Combine(dir, CurrentEffectName + ".txt"), sb.ToString());
        }

        static byte[] Slice(byte[] a, int from, int to)
        {
            var s = new byte[to - from];
            Array.Copy(a, from, s, 0, s.Length);
            return s;
        }

        /// <summary>Changes a (non-array) matrix parameter's size, keeping the overlapping values.</summary>
        static bool Resize(Param m, int rows, int columns)
        {
            if (m.Rows == rows && m.Columns == columns)
                return false;
            if (m.Data != null)
            {
                // Data is column-major: data[c * Rows + r].
                var data = new float[rows * columns];
                for (int c = 0; c < Math.Min(columns, m.Columns); c++)
                    for (int r = 0; r < Math.Min(rows, m.Rows); r++)
                        data[c * rows + r] = m.Data[c * m.Rows + r];
                m.Data = data;
            }
            m.Rows = rows;
            m.Columns = columns;
            return true;
        }

        /// <summary>
        /// Gives each parameter of the buffer at least the registers MonoGame writes for it
        /// (and at least the registers the shaders address), in the original order.
        /// </summary>
        static bool Relayout(CBuffer cb, List<Param> parameters, Result result)
        {
            var order = Enumerable.Range(0, cb.ParamIndices.Count).OrderBy(i => cb.Offsets[i]).ToList();
            int oldRegisters = (cb.Size + 15) / 16;
            int next = 0;
            bool changed = false;
            var newOffsets = new int[cb.Offsets.Count];
            for (int k = 0; k < order.Count; k++)
            {
                int i = order[k];
                int oldBase = cb.Offsets[i] / 16;
                int oldEnd = k + 1 < order.Count ? cb.Offsets[order[k + 1]] / 16 : oldRegisters;
                int span = Math.Max(oldEnd - oldBase, 1);
                int full = parameters[cb.ParamIndices[i]].Registers;
                if (cb.Offsets[i] % 16 != 0)
                    result.Warnings.Add(string.Format("cbuffer {0}: parameter {1} is not register aligned", cb.Name, parameters[cb.ParamIndices[i]].Name));
                cb.Map.Add(new[] { oldBase, span, next });
                newOffsets[i] = next * 16;
                if (next != oldBase || full > span)
                    changed = true;
                next += Math.Max(span, full);
            }
            for (int i = 0; i < newOffsets.Length; i++)
                cb.Offsets[i] = newOffsets[i];
            cb.NewRegisters = next;
            cb.Size = next * 16;
            if (cb.Size > short.MaxValue)
                throw new InvalidContentException("KoduEffectProcessor: constant buffer too large after re-layout.");
            return changed;
        }

        static readonly Regex RegisterDefineRx = new Regex("#define (vs|ps)_c(\\d+) (vs|ps)_uniforms_vec4\\[(\\d+)\\]", RegexOptions.Compiled);
        static readonly Regex ArrayBaseRx = new Regex("#define ARRAYBASE_(\\d+) (\\d+)", RegexOptions.Compiled);
        static readonly Regex UniformArrayRx = new Regex("uniform vec4 (vs|ps)_uniforms_vec4\\[(\\d+)\\];", RegexOptions.Compiled);

        /// <summary>
        /// Rewrites "X_cN" and ARRAYBASE_N so that D3D register N lands where the re-laid-out
        /// constant buffer puts it. Returns the same array if the bytecode is not MojoShader GLSL
        /// or nothing changes.
        /// </summary>
        static byte[] RemapGlsl(ShaderRecord s, List<CBuffer> cbuffers, List<Param> parameters, List<D3D9Constant> ctab, Result result)
        {
            // Latin-1 keeps every byte as one char, so the rest of the text round-trips exactly.
            Encoding latin1 = Encoding.Latin1;
            string glsl = latin1.GetString(s.Bytecode);
            Match decl = UniformArrayRx.Match(glsl);
            if (!decl.Success)
                return s.Bytecode;

            if (s.CBufferIndices.Length != 1)
            {
                result.Warnings.Add(string.Format("shader {0} uses {1} constant buffers; GLSL registers not remapped", s.Entrypoint, s.CBufferIndices.Length));
                return s.Bytecode;
            }
            CBuffer cb = cbuffers[s.CBufferIndices[0]];

            // MonoGame's offsets taken as D3D registers. MonoGame packs arrays first, so this is
            // only right when fxc happened to allocate the arrays first too.
            Func<int, int> byOffsets = reg =>
            {
                foreach (int[] e in cb.Map)
                    if (reg >= e[0] && reg < e[0] + e[1])
                        return e[2] + (reg - e[0]);
                return -1;
            };
            // The shader's CTAB: D3D register N belongs to uniform X, placed at X's new offset.
            Func<int, int> byCtab = reg =>
            {
                if (ctab == null)
                    return -1;
                foreach (D3D9Constant c in ctab)
                {
                    if (c.RegisterSet != D3D9Constant.Float4 || reg < c.Index || reg >= c.Index + c.Count)
                        continue;
                    for (int k = 0; k < cb.ParamIndices.Count; k++)
                        if (parameters[cb.ParamIndices[k]].Name == c.Name)
                            return cb.Offsets[k] / 16 + (reg - c.Index);
                }
                return -1;
            };
            bool ctabDiffers = false;
            Func<int, int> map = reg =>
            {
                int old = byOffsets(reg);
                int idx = byCtab(reg);
                if (idx >= 0)
                {
                    ctabDiffers |= idx != old;
                    return idx;
                }
                if (old >= 0)
                    return old;
                result.Warnings.Add(string.Format("shader {0}: register c{1} is outside every parameter", s.Entrypoint, reg));
                return reg;
            };

            int maxIndex = -1;
            glsl = RegisterDefineRx.Replace(glsl, m =>
            {
                int idx = map(int.Parse(m.Groups[2].Value));
                maxIndex = Math.Max(maxIndex, idx);
                return "#define " + m.Groups[1].Value + "_c" + m.Groups[2].Value + " " + m.Groups[3].Value + "_uniforms_vec4[" + idx + "]";
            });
            glsl = ArrayBaseRx.Replace(glsl, m =>
            {
                int idx = map(int.Parse(m.Groups[1].Value));
                maxIndex = Math.Max(maxIndex, idx);
                return "#define ARRAYBASE_" + m.Groups[1].Value + " " + idx;
            });
            if (ctabDiffers)
                result.CtabRemapped.Add(s.Entrypoint ?? "?");
            int size = Math.Max(cb.NewRegisters, maxIndex + 1);
            glsl = UniformArrayRx.Replace(glsl, "uniform vec4 $1_uniforms_vec4[" + size + "];", 1);

            byte[] bytes = latin1.GetBytes(glsl);
            return bytes.SequenceEqual(s.Bytecode) ? s.Bytecode : bytes;
        }

        static List<Param> ReadParameters(BinaryReader r)
        {
            int count = r.ReadInt32();
            var list = new List<Param>(count);
            for (int i = 0; i < count; i++)
            {
                var p = new Param
                {
                    Class = (EffectParameterClass)r.ReadByte(),
                    Type = (EffectParameterType)r.ReadByte(),
                    Name = r.ReadString(),
                    Semantic = r.ReadString(),
                };
                if (r.ReadInt32() != 0)
                    throw new InvalidContentException("KoduEffectProcessor: MGFX annotations are not supported.");
                p.Rows = r.ReadByte();
                p.Columns = r.ReadByte();
                p.Elements = ReadParameters(r);
                p.Members = ReadParameters(r);
                if (p.Elements.Count == 0 && p.Members.Count == 0 && HasData(p.Type))
                {
                    p.Data = new float[p.Rows * p.Columns];
                    for (int k = 0; k < p.Data.Length; k++)
                        p.Data[k] = r.ReadSingle();
                }
                list.Add(p);
            }
            return list;
        }

        static void WriteParameters(BinaryWriter w, List<Param> list)
        {
            w.Write(list.Count);
            foreach (Param p in list)
            {
                w.Write((byte)p.Class);
                w.Write((byte)p.Type);
                w.Write(p.Name ?? "");
                w.Write(p.Semantic ?? "");
                w.Write(0);                             // annotations
                w.Write((byte)p.Rows);
                w.Write((byte)p.Columns);
                WriteParameters(w, p.Elements);
                WriteParameters(w, p.Members);
                if (p.Elements.Count == 0 && p.Members.Count == 0 && HasData(p.Type))
                {
                    float[] data = p.Data ?? new float[p.Rows * p.Columns];
                    for (int k = 0; k < p.Rows * p.Columns; k++)
                        w.Write(k < data.Length ? data[k] : 0f);
                }
            }
        }

        static bool HasData(EffectParameterType t)
        {
            return t == EffectParameterType.Bool || t == EffectParameterType.Int32 || t == EffectParameterType.Single;
        }

        static Param FromUniform(HlslUniform u, string name, bool outer)
        {
            var p = new Param
            {
                Class = u.Class,
                Type = u.Type,
                Name = name,
                Semantic = "",
                Rows = u.Rows,
                Columns = u.Columns,
            };
            if (outer && u.ArrayLength > 0)
            {
                for (int i = 0; i < u.ArrayLength; i++)
                    p.Elements.Add(FromUniform(u, "", false));
            }
            else if (HasData(u.Type))
            {
                p.Data = u.Default != null && u.Default.Length == u.Rows * u.Columns
                    ? (float[])u.Default.Clone()
                    : new float[u.Rows * u.Columns];
            }
            return p;
        }
    }
}
