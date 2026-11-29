// PORT: new file (not in the original). MIT license, same as the rest of the port.

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

using Microsoft.Xna.Framework.Content.Pipeline;
using Microsoft.Xna.Framework.Content.Pipeline.Graphics;
using MonoGame.Effect;

namespace Boku.ContentPipeline.Effects
{
    /// <summary>One entry of a D3D9 shader's constant table (CTAB).</summary>
    public class D3D9Constant
    {
        public const int Float4 = 2;     // D3DXRS_FLOAT4

        public string Name;
        public int RegisterSet;
        public int Index;
        public int Count;

        public override string ToString()
        {
            return string.Format("{0} set{1} c{2}+{3}", Name, RegisterSet, Index, Count);
        }
    }

    /// <summary>The CTAB of one shader of an effect, in MGFX shader order.</summary>
    public class D3D9ShaderConstants
    {
        public string Entrypoint;
        public List<D3D9Constant> Constants;
    }

    /// <summary>
    /// Reads the D3D registers fxc gave each uniform of each shader of an effect.
    ///
    /// MonoGame's GL effect compiler (ShaderData.CreateGLSL) does not place a uniform at its D3D
    /// register: it sorts the uniforms with every array first, then packs them. MojoShader's GLSL
    /// keeps the D3D register order (unless an array is relatively addressed), so when fxc puts
    /// a constantly indexed array after scalars (PreCursorPS in Terrain_FD.fx reads Inversion[0]
    /// from c4), MonoGame's parameter offsets point at other uniforms. The MGFX file only holds
    /// the GLSL, so the effect is compiled again here exactly as MonoGame does it, and the CTAB is
    /// read from the same D3D bytecode MojoShader translated.
    /// </summary>
    public static class D3D9ConstantTable
    {
        class NullOutput : IEffectCompilerOutput
        {
            public void WriteWarning(string file, int line, int column, string message) { }
            public void WriteError(string file, int line, int column, string message) { }
        }

        /// <summary>
        /// Returns the constant tables in MGFX shader order, or null (with a warning) if they
        /// cannot be read; the patcher then keeps MonoGame's offsets.
        /// </summary>
        public static List<D3D9ShaderConstants> Compile(EffectContent input, ContentProcessorContext context, bool debug, string defines)
        {
            try
            {
                var options = new Options
                {
                    SourceFile = input.Identity.SourceFilename,
                    Profile = ShaderProfile.GetProfileForPlatform(context.TargetPlatform),
                    Debug = debug,
                    Defines = defines,
                    OutputFile = context.OutputFilename,
                };
                ShaderResult shaderResult = ShaderResult.FromFile(options.SourceFile, options, new NullOutput());

                // EffectObject and ShaderData are internal to MonoGame.Framework.Content.Pipeline.
                Type effectType = typeof(ShaderResult).Assembly.GetType("MonoGame.Effect.EffectObject", true);
                MethodInfo compileEffect = effectType.GetMethod("CompileEffect", BindingFlags.Public | BindingFlags.Static);
                object[] args = { shaderResult, null };
                object effect = compileEffect.Invoke(null, args);
                var shaders = (IList)effectType.GetProperty("Shaders").GetValue(effect);

                var result = new List<D3D9ShaderConstants>(shaders.Count);
                foreach (object shader in shaders)
                {
                    Type t = shader.GetType();
                    result.Add(new D3D9ShaderConstants
                    {
                        Entrypoint = (string)t.GetProperty("Entrypoint").GetValue(shader),
                        Constants = Parse((byte[])t.GetProperty("Bytecode").GetValue(shader)),
                    });
                }
                return result;
            }
            catch (Exception e)
            {
                if (e is TargetInvocationException && e.InnerException != null)
                    e = e.InnerException;
                context.Logger.LogWarning(null, input.Identity,
                    "KoduEffectProcessor: could not read the D3D constant tables ({0}); GLSL registers follow MonoGame's offsets", e.Message);
                return null;
            }
        }

        /// <summary>Parses the CTAB comment block of D3D9 shader bytecode (null if there is none).</summary>
        public static List<D3D9Constant> Parse(byte[] bytecode)
        {
            if (bytecode == null || bytecode.Length < 8)
                return null;
            int pos = 4;    // version token
            while (pos + 4 <= bytecode.Length)
            {
                uint token = BitConverter.ToUInt32(bytecode, pos);
                if ((token & 0xFFFF) != 0xFFFE)     // not a comment: the instructions start
                    return null;
                int length = (int)(token >> 16) * 4;
                int data = pos + 4;
                if (length >= 4 && data + length <= bytecode.Length && BitConverter.ToUInt32(bytecode, data) == 0x42415443 /* "CTAB" */)
                    return ParseCtab(bytecode, data + 4, length - 4);
                pos = data + length;
            }
            return null;
        }

        static List<D3D9Constant> ParseCtab(byte[] code, int start, int length)
        {
            // D3DXSHADER_CONSTANTTABLE: Size, Creator, Version, Constants, ConstantInfo, Flags, Target.
            int count = BitConverter.ToInt32(code, start + 12);
            int info = BitConverter.ToInt32(code, start + 16);
            var list = new List<D3D9Constant>(count);
            for (int i = 0; i < count; i++)
            {
                // D3DXSHADER_CONSTANTINFO: Name, RegisterSet, RegisterIndex, RegisterCount, Reserved, TypeInfo, DefaultValue.
                int at = start + info + i * 20;
                if (at + 20 > start + length)
                    break;
                list.Add(new D3D9Constant
                {
                    Name = ReadString(code, start + BitConverter.ToInt32(code, at)),
                    RegisterSet = BitConverter.ToUInt16(code, at + 4),
                    Index = BitConverter.ToUInt16(code, at + 6),
                    Count = BitConverter.ToUInt16(code, at + 8),
                });
            }
            return list;
        }

        static string ReadString(byte[] code, int at)
        {
            int end = at;
            while (end < code.Length && code[end] != 0)
                end++;
            return Encoding.ASCII.GetString(code, at, end - at);
        }
    }
}
