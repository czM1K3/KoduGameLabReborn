using System.Collections.Generic;
using System.Linq;
using Boku.ContentPipeline.Effects;
using Microsoft.Xna.Framework.Content.Pipeline;
using Microsoft.Xna.Framework.Graphics;
using Xunit;

namespace Kodu.Tests
{
    public class MgfxPatcherTests
    {
        static List<HlslUniform> Declared(string hlsl) { return HlslUniformScanner.Scan(hlsl, null, null); }

        static MgfxBlob.Param Vector(string name) { return new MgfxBlob.Param { Name = name }; }

        /// <summary>A float4x4 of which fxc only allocated three registers, followed by a float4.</summary>
        static MgfxBlob TrimmedMatrix(int version)
        {
            var blob = new MgfxBlob { Version = version };
            blob.Params.Add(new MgfxBlob.Param
            {
                Class = EffectParameterClass.Matrix, Name = "World", Rows = 4, Columns = 3,
                Data = Enumerable.Range(1, 12).Select(i => (float)i).ToArray(),
            });
            blob.Params.Add(Vector("Tint"));
            blob.CBuffers.Add(new MgfxBlob.CBuffer { Size = 64, Entries = { (0, 0), (1, 48) } });
            blob.Shaders.Add(new MgfxBlob.Shader
            {
                Code = "uniform vec4 ps_uniforms_vec4[4];\n" +
                       "#define ps_c0 ps_uniforms_vec4[0]\n" +
                       "#define ps_c3 ps_uniforms_vec4[3]\n" +
                       "void main() {}\n",
            });
            return blob;
        }

        [Theory]
        [InlineData(10)]
        [InlineData(11)]
        public void RestoresMatrixSizeAndMovesLaterRegisters(int version)
        {
            var result = MgfxPatcher.Patch(TrimmedMatrix(version).Write(), Declared("float4x4 World; float4 Tint;"));
            MgfxBlob patched = MgfxBlob.Read(result.Code);

            Assert.Equal(new[] { "World" }, result.ResizedMatrices);
            Assert.Equal((4, 4), (patched.Params[0].Rows, patched.Params[0].Columns));
            Assert.Equal(Enumerable.Range(1, 12).Select(i => (float)i).Concat(new float[4]), patched.Params[0].Data);
            Assert.Equal(new[] { (0, 0), (1, 64) }, patched.CBuffers[0].Entries);
            Assert.Equal(80, patched.CBuffers[0].Size);
            Assert.Contains("uniform vec4 ps_uniforms_vec4[5];", patched.Shaders[0].Code);
            Assert.Contains("#define ps_c3 ps_uniforms_vec4[4]", patched.Shaders[0].Code);
            Assert.Empty(result.Warnings);
        }

        [Fact]
        public void AddsDroppedUniformsAndAppliesDefaults()
        {
            var blob = new MgfxBlob();
            blob.Params.Add(new MgfxBlob.Param { Name = "LightWrap", Columns = 3 });

            var result = MgfxPatcher.Patch(blob.Write(),
                Declared("float3 LightWrap = float3(1, .5, .5); float4x4 WorldMatrix; float4 Lights[2];"));
            var p = MgfxBlob.Read(result.Code).Params.ToDictionary(x => x.Name);

            Assert.Equal(new[] { 1f, .5f, .5f }, p["LightWrap"].Data);
            Assert.Equal(new[] { "LightWrap" }, result.Defaults);
            Assert.Equal(new[] { "WorldMatrix", "Lights" }, result.AddedParameters);
            Assert.Equal(16, p["WorldMatrix"].Data.Length);
            Assert.Equal(2, p["Lights"].Elements.Count);
        }

        [Fact]
        public void RestoresTruncatedArrayLength()
        {
            var blob = new MgfxBlob();
            var array = Vector("Lights");
            array.Elements.Add(Vector(""));
            blob.Params.Add(array);

            var result = MgfxPatcher.Patch(blob.Write(), Declared("float4 Lights[3];"));

            Assert.Equal(3, MgfxBlob.Read(result.Code).Params[0].Elements.Count);
        }

        // MonoGame packs arrays first; fxc may not. The constant table says which register is which.
        [Fact]
        public void PlacesRegistersByTheConstantTable()
        {
            var blob = new MgfxBlob { Version = 11 };
            blob.Params.Add(Vector("Inversion"));
            blob.Params.Add(Vector("Scale"));
            blob.CBuffers.Add(new MgfxBlob.CBuffer { Size = 32, Entries = { (0, 0), (1, 16) } });
            blob.Shaders.Add(new MgfxBlob.Shader
            {
                Entrypoint = "PreCursorPS",
                Code = "uniform vec4 ps_uniforms_vec4[2];\n#define ps_c0 ps_uniforms_vec4[0]\n#define ps_c1 ps_uniforms_vec4[1]\nvoid main() {}\n",
            });
            var ctab = new List<D3D9ShaderConstants>
            {
                new D3D9ShaderConstants
                {
                    Entrypoint = "PreCursorPS",
                    Constants = new List<D3D9Constant>
                    {
                        new D3D9Constant { Name = "Scale", RegisterSet = D3D9Constant.Float4, Index = 0, Count = 1 },
                        new D3D9Constant { Name = "Inversion", RegisterSet = D3D9Constant.Float4, Index = 1, Count = 1 },
                    },
                },
            };

            var result = MgfxPatcher.Patch(blob.Write(), new List<HlslUniform>(), ctab);
            string glsl = MgfxBlob.Read(result.Code).Shaders[0].Code;

            Assert.Contains("#define ps_c0 ps_uniforms_vec4[1]", glsl);
            Assert.Contains("#define ps_c1 ps_uniforms_vec4[0]", glsl);
            Assert.Equal(new[] { "PreCursorPS" }, result.CtabRemapped);
        }

        [Fact]
        public void GivesEachVertexPixelPairItsOwnVertexShader()
        {
            var blob = new MgfxBlob();
            blob.Shaders.Add(new MgfxBlob.Shader { IsVertex = true, Code = "void main() {}\n" });
            blob.Shaders.Add(new MgfxBlob.Shader { Code = "void main() {} // a\n" });
            blob.Shaders.Add(new MgfxBlob.Shader { Code = "void main() {} // b\n" });
            blob.Passes.AddRange(new[] { (0, 1), (0, 2), (0, 2), (0, 1) });

            var result = MgfxPatcher.Patch(blob.Write(), new List<HlslUniform>());
            MgfxBlob patched = MgfxBlob.Read(result.Code);

            Assert.Equal(1, result.SplitVertexShaders);
            Assert.Equal(new[] { (0, 1), (3, 2), (3, 2), (0, 1) }, patched.Passes);
            Assert.NotEqual(patched.Shaders[0].Code, patched.Shaders[3].Code);
        }

        [Theory]
        [InlineData(9)]
        [InlineData(12)]
        public void RejectsOtherMgfxVersions(int version)
        {
            var blob = new MgfxBlob { Version = version };

            Assert.Throws<InvalidContentException>(() => MgfxPatcher.Patch(blob.Write(), new List<HlslUniform>()));
        }
    }
}
