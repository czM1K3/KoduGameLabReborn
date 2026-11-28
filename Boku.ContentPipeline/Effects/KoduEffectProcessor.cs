// PORT: new file (not in the original). MIT license, same as the rest of the port.
//
// MonoGame's effect compiler only exports the uniforms that a compiled shader actually reads.
// XNA kept every declared parameter, and Kodu relies on that: EffectCache and many call sites
// look up and set parameters that some effects declare but never use (e.g. Billboard.fx's
// WorldMatrix). In MonoGame those lookups return null.
//
// This processor runs the stock EffectProcessor, then appends a typed parameter to the MGFX
// blob for every top-level uniform declared in the source (and its includes) that the compiler
// dropped. The added parameters are not bound to any constant buffer or sampler, so setting
// them does nothing, exactly like setting an unused parameter did in XNA.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

using Microsoft.Xna.Framework.Content.Pipeline;
using Microsoft.Xna.Framework.Content.Pipeline.Graphics;
using Microsoft.Xna.Framework.Content.Pipeline.Processors;
using Microsoft.Xna.Framework.Graphics;

namespace Boku.ContentPipeline.Effects
{
    [ContentProcessor(DisplayName = "Kodu Effect (keeps unused parameters)")]
    public class KoduEffectProcessor : EffectProcessor
    {
        public override CompiledEffectContent Process(EffectContent input, ContentProcessorContext context)
        {
            CompiledEffectContent compiled = base.Process(input, context);

            string sourceFile = input.Identity?.SourceFilename;
            List<HlslUniform> declared = HlslUniformScanner.Scan(input.EffectCode, sourceFile, context.Logger);

            byte[] code = compiled.GetEffectCode();
            List<string> added;
            byte[] patched = MgfxParameterInjector.AddMissing(code, declared, out added);

            if (added.Count == 0)
                return compiled;

            context.Logger.LogMessage("{0}: added {1} unused parameter(s): {2}",
                Path.GetFileName(sourceFile), added.Count, string.Join(", ", added));

            return new CompiledEffectContent(patched) { Identity = compiled.Identity, Name = compiled.Name };
        }
    }

    /// <summary>A top-level uniform found in HLSL source.</summary>
    public class HlslUniform
    {
        public string Name;
        public EffectParameterClass Class;
        public EffectParameterType Type;
        public int Rows;
        public int Columns;
        public int ArrayLength;     // 0 = not an array

        public bool SameShape(HlslUniform o)
        {
            return Class == o.Class && Type == o.Type && Rows == o.Rows && Columns == o.Columns && ArrayLength == o.ArrayLength;
        }

        public override string ToString()
        {
            return string.Format("{0} {1}{2}x{3} {4}{5}", Class, Type, Rows, Columns, Name,
                ArrayLength > 0 ? "[" + ArrayLength + "]" : "");
        }
    }

    /// <summary>
    /// Finds top-level (global) uniform declarations in an effect file. Inlines #include "..."
    /// (each file once), skips function bodies, structs, techniques and sampler_state blocks.
    /// #if/#ifdef branches are NOT evaluated: a uniform in an inactive branch is still reported,
    /// which is harmless (it only adds an unused parameter).
    /// </summary>
    public static class HlslUniformScanner
    {
        static readonly HashSet<string> Modifiers = new HashSet<string>
        {
            "shared", "uniform", "extern", "const", "volatile", "row_major", "column_major", "precise", "nointerpolation",
        };

        public static List<HlslUniform> Scan(string code, string sourceFile, ContentBuildLogger logger)
        {
            var defines = new Dictionary<string, string>();
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var text = new StringBuilder();
            string baseDir = sourceFile != null ? Path.GetDirectoryName(Path.GetFullPath(sourceFile)) : Directory.GetCurrentDirectory();
            if (sourceFile != null)
                visited.Add(Path.GetFullPath(sourceFile));
            Flatten(code, baseDir, visited, defines, text, logger);

            var result = new List<HlslUniform>();
            var byName = new Dictionary<string, HlslUniform>();
            foreach (string statement in TopLevelStatements(text.ToString()))
            {
                foreach (HlslUniform u in ParseDeclaration(statement, defines, logger))
                {
                    HlslUniform prev;
                    if (byName.TryGetValue(u.Name, out prev))
                    {
                        if (!prev.SameShape(u) && logger != null)
                            logger.LogWarning(null, null, "Uniform '{0}' declared twice with different types ({1} / {2}); keeping the first.", u.Name, prev, u);
                        continue;
                    }
                    byName.Add(u.Name, u);
                    result.Add(u);
                }
            }
            return result;
        }

        static readonly Regex IncludeRx = new Regex("^\\s*#\\s*include\\s*[\"<]([^\">]+)[\">]", RegexOptions.Compiled);
        static readonly Regex DefineRx = new Regex("^\\s*#\\s*define\\s+([A-Za-z_]\\w*)(?:\\s+(.*))?$", RegexOptions.Compiled);

        static void Flatten(string code, string dir, HashSet<string> visited, Dictionary<string, string> defines, StringBuilder output, ContentBuildLogger logger)
        {
            code = StripComments(code);
            string[] lines = code.Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (!line.TrimStart().StartsWith("#"))
                {
                    output.AppendLine(line);
                    continue;
                }
                // Preprocessor directive, possibly continued with '\'.
                string directive = line;
                while (directive.EndsWith("\\") && i + 1 < lines.Length)
                    directive = directive.Substring(0, directive.Length - 1) + " " + lines[++i];
                output.AppendLine();

                Match m = IncludeRx.Match(directive);
                if (m.Success)
                {
                    string path = Path.GetFullPath(Path.Combine(dir, m.Groups[1].Value));
                    if (!File.Exists(path))
                    {
                        if (logger != null)
                            logger.LogWarning(null, null, "Include not found while scanning uniforms: {0}", path);
                        continue;
                    }
                    if (visited.Add(path))
                        Flatten(File.ReadAllText(path), Path.GetDirectoryName(path), visited, defines, output, logger);
                    continue;
                }
                m = DefineRx.Match(directive);
                if (m.Success && !defines.ContainsKey(m.Groups[1].Value))
                    defines[m.Groups[1].Value] = m.Groups[2].Value.Trim();
            }
        }

        static string StripComments(string s)
        {
            var sb = new StringBuilder(s.Length);
            int i = 0;
            while (i < s.Length)
            {
                if (s[i] == '/' && i + 1 < s.Length && s[i + 1] == '/')
                {
                    while (i < s.Length && s[i] != '\n') i++;
                }
                else if (s[i] == '/' && i + 1 < s.Length && s[i + 1] == '*')
                {
                    i += 2;
                    while (i + 1 < s.Length && !(s[i] == '*' && s[i + 1] == '/'))
                    {
                        if (s[i] == '\n') sb.Append('\n');   // keep line structure for directives
                        i++;
                    }
                    i += 2;
                }
                else if (s[i] == '"')
                {
                    sb.Append(s[i++]);
                    while (i < s.Length && s[i] != '"' && s[i] != '\n') sb.Append(s[i++]);
                    if (i < s.Length) sb.Append(s[i++]);
                }
                else
                {
                    sb.Append(s[i++]);
                }
            }
            return sb.ToString();
        }

        /// <summary>
        /// Splits the flattened source into depth-0 statements. Brace blocks are dropped; a block
        /// that belongs to a function, technique, pass or cbuffer also ends the statement.
        /// </summary>
        static IEnumerable<string> TopLevelStatements(string s)
        {
            var buf = new StringBuilder();
            int i = 0;
            while (i < s.Length)
            {
                char c = s[i];
                if (c == '"')
                {
                    i++;
                    while (i < s.Length && s[i] != '"') i++;
                    i++;
                    buf.Append("\"\"");
                }
                else if (c == '{')
                {
                    int depth = 0;
                    do
                    {
                        if (s[i] == '{') depth++;
                        else if (s[i] == '}') depth--;
                        i++;
                    } while (i < s.Length && depth > 0);

                    string head = buf.ToString().Trim();
                    bool isFunction = head.Contains("(") && !head.Contains("=");
                    string first = head.Split(new[] { ' ', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
                    if (isFunction || first.StartsWith("technique") || first == "pass" || first == "cbuffer" || first == "tbuffer")
                        buf.Clear();
                    else
                        buf.Append(" {} ");
                }
                else if (c == '<' && !buf.ToString().Contains("="))
                {
                    // Annotation block: "name : SEM < string x = "y"; > = init;"
                    int depth = 0;
                    do
                    {
                        if (s[i] == '<') depth++;
                        else if (s[i] == '>') depth--;
                        i++;
                    } while (i < s.Length && depth > 0);
                }
                else if (c == ';')
                {
                    i++;
                    string st = buf.ToString().Trim();
                    buf.Clear();
                    if (st.Length > 0)
                        yield return st;
                }
                else
                {
                    buf.Append(c);
                    i++;
                }
            }
        }

        static readonly Regex TypeRx = new Regex("^(float|half|double|int|uint|dword|bool)([1-4])?(?:x([1-4]))?$", RegexOptions.Compiled);
        static readonly Regex DeclRx = new Regex("^([A-Za-z_]\\w*)\\s*(?:\\[([^\\]]*)\\])?\\s*(?::.*)?(?:=.*)?$", RegexOptions.Compiled | RegexOptions.Singleline);

        static IEnumerable<HlslUniform> ParseDeclaration(string st, Dictionary<string, string> defines, ContentBuildLogger logger)
        {
            st = Regex.Replace(st, "\\s+", " ").Trim();
            // Drop any initializer before splitting so commas inside "= {1,2}" or "= float2(1,2)" don't split.
            List<string> tokens = st.Split(' ').ToList();
            int t = 0;
            while (t < tokens.Count && Modifiers.Contains(tokens[t])) t++;
            if (t >= tokens.Count || tokens[t] == "static" || tokens[t] == "struct" || tokens[t] == "typedef")
                yield break;
            if (tokens.Take(t).Contains("static"))
                yield break;

            string typeName = tokens[t];
            HlslUniform proto = MapType(typeName);
            if (proto == null)
                yield break;    // samplers, structs, strings, technique-like leftovers

            string rest = string.Join(" ", tokens.Skip(t + 1));
            foreach (string decl in SplitDeclarators(rest))
            {
                Match m = DeclRx.Match(decl.Trim());
                if (!m.Success)
                    continue;
                var u = new HlslUniform
                {
                    Name = m.Groups[1].Value,
                    Class = proto.Class,
                    Type = proto.Type,
                    Rows = proto.Rows,
                    Columns = proto.Columns,
                };
                if (m.Groups[2].Success)
                {
                    int n;
                    if (!TryEvalInt(m.Groups[2].Value, defines, out n) || n <= 0)
                    {
                        if (logger != null)
                            logger.LogWarning(null, null, "Can't size array uniform '{0}[{1}]'; skipped.", u.Name, m.Groups[2].Value);
                        continue;
                    }
                    u.ArrayLength = n;
                }
                yield return u;
            }
        }

        static IEnumerable<string> SplitDeclarators(string s)
        {
            int depth = 0;
            bool inInit = false;
            var cur = new StringBuilder();
            foreach (char c in s)
            {
                if (c == '(' || c == '{' || c == '[') depth++;
                else if (c == ')' || c == '}' || c == ']') depth--;
                else if (c == '=' && depth == 0) inInit = true;
                if (c == ',' && depth == 0)
                {
                    yield return cur.ToString();
                    cur.Clear();
                    inInit = false;
                    continue;
                }
                if (!inInit || c == '=')
                    cur.Append(c);
            }
            if (cur.Length > 0)
                yield return cur.ToString();
        }

        static bool TryEvalInt(string expr, Dictionary<string, string> defines, out int value)
        {
            for (int guard = 0; guard < 8; guard++)
            {
                expr = Regex.Replace(expr, "/[/*].*$", "").Trim();
                while (expr.StartsWith("(") && expr.EndsWith(")"))
                    expr = expr.Substring(1, expr.Length - 2).Trim();
                if (int.TryParse(expr, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                    return true;
                string def;
                if (!defines.TryGetValue(expr, out def))
                    break;
                expr = def;
            }
            value = 0;
            return false;
        }

        static HlslUniform MapType(string typeName)
        {
            switch (typeName)
            {
                case "texture":
                case "Texture":
                    return new HlslUniform { Class = EffectParameterClass.Object, Type = EffectParameterType.Texture };
                case "texture1D":
                case "Texture1D":
                    return new HlslUniform { Class = EffectParameterClass.Object, Type = EffectParameterType.Texture1D };
                case "texture2D":
                case "Texture2D":
                    return new HlslUniform { Class = EffectParameterClass.Object, Type = EffectParameterType.Texture2D };
                case "texture3D":
                case "Texture3D":
                    return new HlslUniform { Class = EffectParameterClass.Object, Type = EffectParameterType.Texture3D };
                case "textureCUBE":
                case "TextureCube":
                case "TextureCUBE":
                    return new HlslUniform { Class = EffectParameterClass.Object, Type = EffectParameterType.TextureCube };
                case "matrix":
                    return new HlslUniform { Class = EffectParameterClass.Matrix, Type = EffectParameterType.Single, Rows = 4, Columns = 4 };
                case "vector":
                    return new HlslUniform { Class = EffectParameterClass.Vector, Type = EffectParameterType.Single, Rows = 1, Columns = 4 };
            }

            Match m = TypeRx.Match(typeName);
            if (!m.Success)
                return null;

            EffectParameterType type;
            switch (m.Groups[1].Value)
            {
                case "bool": type = EffectParameterType.Bool; break;
                case "int":
                case "uint":
                case "dword": type = EffectParameterType.Int32; break;
                default: type = EffectParameterType.Single; break;
            }
            if (m.Groups[3].Success)
            {
                return new HlslUniform
                {
                    Class = EffectParameterClass.Matrix, Type = type,
                    Rows = int.Parse(m.Groups[2].Value), Columns = int.Parse(m.Groups[3].Value),
                };
            }
            if (m.Groups[2].Success)
                return new HlslUniform { Class = EffectParameterClass.Vector, Type = type, Rows = 1, Columns = int.Parse(m.Groups[2].Value) };
            return new HlslUniform { Class = EffectParameterClass.Scalar, Type = type, Rows = 1, Columns = 1 };
        }
    }

    /// <summary>
    /// Reads just enough of a MonoGame MGFX effect (versions 10 and 11, layout of
    /// Microsoft.Xna.Framework.Graphics.Effect.ReadEffect in 3.8.6) to find the parameter list,
    /// and appends parameters to it. Constant buffers and samplers refer to parameters by index,
    /// so appending keeps every existing reference valid.
    /// </summary>
    public static class MgfxParameterInjector
    {
        const int HeaderSize = 10;

        public static byte[] AddMissing(byte[] code, List<HlslUniform> declared, out List<string> added)
        {
            added = new List<string>();
            int version = code[4];
            if (BitConverter.ToInt32(code, 0) != 0x5846474D /* "MGFX" */ || version < 10 || version > 11)
                throw new InvalidContentException("KoduEffectProcessor: unexpected MGFX header (version " + version + ").");

            int paramCountPos, paramEnd;
            var existing = new HashSet<string>();
            using (var ms = new MemoryStream(code, false))
            using (var r = new BinaryReader(ms))
            {
                ms.Position = HeaderSize;
                SkipConstantBuffers(r);
                SkipShaders(r, version);
                paramCountPos = (int)ms.Position;
                int count = r.ReadInt32();
                for (int i = 0; i < count; i++)
                    existing.Add(ReadParameter(r));
                paramEnd = (int)ms.Position;
            }

            var missing = declared.Where(u => !existing.Contains(u.Name)).ToList();
            if (missing.Count == 0)
                return code;
            int oldCount = BitConverter.ToInt32(code, paramCountPos);
            if (oldCount + missing.Count > 255)
                throw new InvalidContentException("KoduEffectProcessor: more than 255 parameters.");

            using (var ms = new MemoryStream(code.Length + missing.Count * 64))
            using (var w = new BinaryWriter(ms))
            {
                w.Write(code, 0, paramCountPos);
                w.Write(oldCount + missing.Count);
                w.Write(code, paramCountPos + 4, paramEnd - (paramCountPos + 4));
                foreach (HlslUniform u in missing)
                {
                    WriteParameter(w, u, u.Name, true);
                    added.Add(u.Name);
                }
                w.Write(code, paramEnd, code.Length - paramEnd);
                w.Flush();
                return ms.ToArray();
            }
        }

        static void SkipConstantBuffers(BinaryReader r)
        {
            int count = r.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                r.ReadString();
                r.ReadInt16();
                int n = r.ReadInt32();
                for (int j = 0; j < n; j++)
                {
                    r.ReadInt32();
                    r.ReadUInt16();
                }
            }
        }

        static void SkipShaders(BinaryReader r, int version)
        {
            int count = r.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                r.ReadBoolean();
                if (version > 10)
                {
                    r.ReadString();
                    r.ReadString();
                }
                int len = r.ReadInt32();
                r.ReadBytes(len);
                int samplers = r.ReadByte();
                for (int s = 0; s < samplers; s++)
                {
                    r.ReadBytes(3);                 // type, texture slot, sampler slot
                    if (r.ReadBoolean())
                        r.ReadBytes(3 + 4 + 1 + 4 + 4 + 4);   // address UVW, border color, filter, anisotropy, max mip, mip bias
                    r.ReadString();                 // name
                    r.ReadByte();                   // parameter index
                }
                int cbuffers = r.ReadByte();
                r.ReadBytes(cbuffers);
                int attributes = r.ReadByte();
                for (int a = 0; a < attributes; a++)
                {
                    r.ReadString();
                    r.ReadByte();
                    r.ReadByte();
                    r.ReadInt16();
                }
            }
        }

        /// <summary>Reads one parameter (recursively) and returns its name.</summary>
        static string ReadParameter(BinaryReader r)
        {
            r.ReadByte();                           // class
            var type = (EffectParameterType)r.ReadByte();
            string name = r.ReadString();
            r.ReadString();                         // semantic
            int annotations = r.ReadInt32();
            if (annotations != 0)
                throw new InvalidContentException("KoduEffectProcessor: MGFX annotations are not supported.");
            int rows = r.ReadByte();
            int cols = r.ReadByte();
            int elements = r.ReadInt32();
            for (int i = 0; i < elements; i++) ReadParameter(r);
            int members = r.ReadInt32();
            for (int i = 0; i < members; i++) ReadParameter(r);
            if (elements == 0 && members == 0 &&
                (type == EffectParameterType.Bool || type == EffectParameterType.Int32 || type == EffectParameterType.Single))
            {
                r.ReadBytes(rows * cols * 4);
            }
            return name;
        }

        static void WriteParameter(BinaryWriter w, HlslUniform u, string name, bool outer)
        {
            bool array = outer && u.ArrayLength > 0;
            w.Write((byte)u.Class);
            w.Write((byte)u.Type);
            w.Write(name);
            w.Write("");                            // semantic
            w.Write(0);                             // annotations
            w.Write((byte)u.Rows);
            w.Write((byte)u.Columns);
            if (array)
            {
                w.Write(u.ArrayLength);
                for (int i = 0; i < u.ArrayLength; i++)
                    WriteParameter(w, u, "", false);
            }
            else
            {
                w.Write(0);
            }
            w.Write(0);                             // struct members
            if (!array && (u.Type == EffectParameterType.Bool || u.Type == EffectParameterType.Int32 || u.Type == EffectParameterType.Single))
            {
                for (int i = 0; i < u.Rows * u.Columns; i++)
                    w.Write(0f);
            }
        }
    }
}
