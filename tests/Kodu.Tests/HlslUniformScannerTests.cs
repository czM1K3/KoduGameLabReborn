using System.Collections.Generic;
using System.IO;
using System.Linq;
using Boku.ContentPipeline.Effects;
using Microsoft.Xna.Framework.Graphics;
using Xunit;

namespace Kodu.Tests
{
    public class HlslUniformScannerTests
    {
        static List<HlslUniform> Scan(string code) { return HlslUniformScanner.Scan(code, null, null); }

        [Fact]
        public void ReportsTypesAndShapes()
        {
            var u = Scan("float a; float3 b; float4x4 c; int d; bool e; texture f;").ToDictionary(x => x.Name);

            Assert.Equal((EffectParameterClass.Scalar, 1, 1), (u["a"].Class, u["a"].Rows, u["a"].Columns));
            Assert.Equal((EffectParameterClass.Vector, 1, 3), (u["b"].Class, u["b"].Rows, u["b"].Columns));
            Assert.Equal((EffectParameterClass.Matrix, 4, 4), (u["c"].Class, u["c"].Rows, u["c"].Columns));
            Assert.Equal(EffectParameterType.Int32, u["d"].Type);
            Assert.Equal(EffectParameterType.Bool, u["e"].Type);
            Assert.Equal(EffectParameterType.Texture, u["f"].Type);
        }

        [Fact]
        public void SkipsEverythingThatIsNotAGlobalUniform()
        {
            const string code = @"
                // float lineComment;
                /* float blockComment; */
                static float s = 1;
                static const float sc = 1;
                struct VS_OUT { float4 pos : POSITION; };
                sampler2D samp = sampler_state { Texture = <tex>; };
                float4 PS(float2 uv : TEXCOORD0) : COLOR0 { float local = 1; return local; }
                technique T { pass P { PixelShader = compile ps_2_0 PS(); } }
                shared float kept;";

            Assert.Equal("kept", Assert.Single(Scan(code)).Name);
        }

        [Theory]
        [InlineData("float3 v = float3(1, .5, 0.5f);", new[] { 1f, .5f, .5f })]
        [InlineData("float3 v = 2;", new[] { 2f, 2f, 2f })]
        [InlineData("float v = 0.5f / 256.0f;", new[] { 0.5f / 256f })]
        [InlineData("float v = -(1 + 2) * 3;", new[] { -9f })]
        [InlineData("float v = 1e-3;", new[] { 0.001f })]
        [InlineData("bool v = true;", new[] { 1f })]
        [InlineData("float v : SEMANTIC < string Name = \"x\"; > = 4;", new[] { 4f })]
        public void EvaluatesInitializers(string code, float[] expected)
        {
            Assert.Equal(expected, Assert.Single(Scan(code)).Default);
        }

        [Theory]
        [InlineData("float v = SomeName;")]
        [InlineData("float3 v = float2(1, 2);")]
        public void LeavesUnknownInitializersUnset(string code)
        {
            Assert.Null(Assert.Single(Scan(code)).Default);
        }

        [Fact]
        public void StoresMatrixDefaultsColumnMajor()
        {
            var u = Assert.Single(Scan("float2x2 m = float2x2(1, 2, 3, 4);"));

            Assert.Equal(new[] { 1f, 3f, 2f, 4f }, u.Default);
        }

        [Fact]
        public void SizesArraysThroughDefines()
        {
            var u = Scan("#define COUNT (LIGHTS)\n#define LIGHTS 4\nfloat4 a[COUNT], b;");

            Assert.Equal(new[] { "a", "b" }, u.Select(x => x.Name));
            Assert.Equal(4, u[0].ArrayLength);
            Assert.Equal(0, u[1].ArrayLength);
        }

        [Fact]
        public void FollowsEachIncludeOnce()
        {
            using var dir = new TempDir();
            dir.Write("common.fxh", "float shared1;");
            string main = dir.Write("main.fx", "#include \"common.fxh\"\n#include \"common.fxh\"\nfloat own;");

            var u = HlslUniformScanner.Scan(File.ReadAllText(main), main, null);

            Assert.Equal(new[] { "shared1", "own" }, u.Select(x => x.Name));
        }

        // Billboard.fx declares WorldMatrix without using it; the game still looks it up (PORTING_NOTES R10).
        [Fact]
        public void FindsTheUnusedWorldMatrixInBillboard()
        {
            string file = Path.Combine(Repo.Root, "Boku", "Content", "Shaders", "Billboard.fx");

            var u = HlslUniformScanner.Scan(File.ReadAllText(file), file, null);

            Assert.Contains(u, x => x.Name == "WorldMatrix" && x.Class == EffectParameterClass.Matrix && x.Rows == 4 && x.Columns == 4);
        }
    }
}
