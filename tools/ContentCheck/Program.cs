// Phase 3 content smoke test. Usage: ContentCheck <dir with Content\ and ContentHiDef\> [filter]
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace ContentCheck
{
    class CheckGame : Game
    {
        readonly string root, filter;
        readonly GraphicsDeviceManager gdm;
        public int Failures;

        public CheckGame(string root, string filter)
        {
            this.root = root; this.filter = filter;
            gdm = new GraphicsDeviceManager(this) { GraphicsProfile = GraphicsProfile.HiDef, PreferredBackBufferWidth = 320, PreferredBackBufferHeight = 200 };
        }

        protected override void LoadContent()
        {
            var cm = new ContentManager(Services, root);
            var results = new Dictionary<string, List<string>>();   // error -> assets
            int ok = 0, total = 0;
            var byKind = new Dictionary<string, int[]>(); var tags = new Dictionary<string, int>();

            foreach (var file in Directory.EnumerateFiles(root, "*.xnb", SearchOption.AllDirectories).OrderBy(f => f))
            {
                string asset = Path.ChangeExtension(Path.GetRelativePath(root, file), null).Replace('\\', '/');
                if (filter != null && !asset.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;

                string kind = asset.Contains("/Shaders/") ? "Effect"
                            : asset.StartsWith("Content/Fonts/") ? "SpriteFont"
                            : asset.StartsWith("Content/Models/") && asset.IndexOf('/', 15) < 0 ? "Model"
                            : asset.StartsWith("Content/Text/Censor") ? "Censor"
                            : "Texture2D";
                total++;
                if (!byKind.TryGetValue(kind, out var k)) byKind[kind] = k = new int[2];
                k[0]++;
                try
                {
                    switch (kind)
                    {
                        case "Effect": cm.Load<Effect>(asset); break;
                        case "SpriteFont": cm.Load<SpriteFont>(asset); break;
                        case "Model": { var m = cm.Load<Model>(asset); if (m.Meshes.Count == 0) throw new Exception("Model has no meshes"); string tg = m.Tag == null ? "none" : m.Tag.GetType().Name; tags[tg] = tags.TryGetValue(tg, out var tc) ? tc + 1 : 1; break; }
                        case "Censor": cm.Load<Boku.Common.CensorContent>(asset); break;
                        default: { var t = cm.Load<Texture>(asset); if (t is Texture2D t2) { bool pot(int v) => (v & (v - 1)) == 0; if (t2.LevelCount != 1 && !(pot(t2.Width) && pot(t2.Height))) throw new Exception($"mipmapped NPOT {t2.Width}x{t2.Height}"); if (t2.Format == SurfaceFormat.Dxt1 && !(pot(t2.Width) && pot(t2.Height))) throw new Exception($"DXT NPOT {t2.Width}x{t2.Height}"); } break; }
                    }
                    ok++; k[1]++;
                }
                catch (Exception e)
                {
                    var ex = e; while (ex.InnerException != null) ex = ex.InnerException;
                    string key = kind + ": " + ex.GetType().Name + ": " + (ex.Message.Length > 160 ? ex.Message.Substring(0, 160) : ex.Message).Replace('\n', ' ');
                    if (!results.TryGetValue(key, out var l)) results[key] = l = new List<string>();
                    l.Add(asset);
                    Failures++;
                }
                cm.Unload();   // keep memory flat
            }

            Console.WriteLine($"Loaded {ok}/{total}");
            foreach (var kv in tags) Console.WriteLine($"  model Tag {kv.Key}: {kv.Value}");
            foreach (var kv in byKind) Console.WriteLine($"  {kv.Key,-11} {kv.Value[1]}/{kv.Value[0]}");
            foreach (var kv in results.OrderByDescending(r => r.Value.Count))
            {
                Console.WriteLine($"FAIL x{kv.Value.Count}: {kv.Key}");
                foreach (var a in kv.Value.Take(6)) Console.WriteLine("    " + a);
            }
            Exit();
        }
    }

    static class Program
    {
        static int Main(string[] args)
        {
            if (args.Length > 3 && args[1] == "--compare") { new CompareGame(Path.GetFullPath(args[0]), Path.GetFullPath(args[2]), args[3]).Run(); return 0; }
            if (args.Length > 2 && args[1] == "--fx") { new FxDumpGame(Path.GetFullPath(args[0]), args[2]).Run(); return 0; }
            if (args.Length > 2 && args[1] == "--font") { new FontDumpGame(Path.GetFullPath(args[0]), args.Skip(2).ToArray()).Run(); return 0; }
            var g = new CheckGame(Path.GetFullPath(args.Length > 0 ? args[0] : "."), args.Length > 1 ? args[1] : null);
            g.Run();
            return g.Failures == 0 ? 0 : 1;
        }
    }
}

namespace ContentCheck
{
    /// <summary>Model checker: compares a model built by our pipeline with the XNA-built reference .xnb.</summary>
    class CompareGame : Game
    {
        readonly string ours, reference, asset;
        public CompareGame(string ours, string reference, string asset)
        {
            this.ours = ours; this.reference = reference; this.asset = asset;
            new GraphicsDeviceManager(this) { GraphicsProfile = GraphicsProfile.HiDef, PreferredBackBufferWidth = 320, PreferredBackBufferHeight = 200 };
        }

        static void Dump(string label, Model m)
        {
            Console.WriteLine($"[{label}] bones={m.Bones.Count} meshes={m.Meshes.Count} tag={(m.Tag == null ? "null" : m.Tag.GetType().Name)}");
            foreach (var b in m.Bones) Console.WriteLine($"   bone {b.Index} '{b.Name}' parent={(b.Parent == null ? -1 : b.Parent.Index)}");
            foreach (var mesh in m.Meshes)
            {
                Console.WriteLine($"   mesh '{mesh.Name}' bone={mesh.ParentBone?.Index} parts={mesh.MeshParts.Count} sphere={mesh.BoundingSphere.Center}/{mesh.BoundingSphere.Radius:0.###} tag={(mesh.Tag == null ? "null" : mesh.Tag.GetType().Name)}");
                foreach (var p in mesh.MeshParts)
                    Console.WriteLine($"      part verts={p.NumVertices} prims={p.PrimitiveCount} stride={p.VertexBuffer.VertexDeclaration.VertexStride} elems=[{string.Join(",", p.VertexBuffer.VertexDeclaration.GetVertexElements().Select(e => e.VertexElementUsage + e.UsageIndex.ToString()))}] effect={p.Effect?.GetType().Name} tag={(p.Tag == null ? "null" : p.Tag.GetType().Name)}");
            }
        }

        protected override void LoadContent()
        {
            Dump("ours", new ContentManager(Services, ours).Load<Model>(asset));
            Dump("reference", new ContentManager(Services, reference).Load<Model>(asset));
            Exit();
        }
    }
}

namespace ContentCheck
{
    /// <summary>Effect layout dump: parameters, constant buffers (offsets), shaders (cbuffers, samplers). Uses reflection on MonoGame internals.</summary>
    class FxDumpGame : Game
    {
        readonly string root, asset;
        public FxDumpGame(string root, string asset)
        {
            this.root = root; this.asset = asset;
            new GraphicsDeviceManager(this) { GraphicsProfile = GraphicsProfile.HiDef, PreferredBackBufferWidth = 320, PreferredBackBufferHeight = 200 };
        }

        static object Get(object o, string name)
        {
            const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var t = o.GetType();
            while (t != null)
            {
                var f = t.GetField(name, F); if (f != null) return f.GetValue(o);
                var p = t.GetProperty(name, F); if (p != null) return p.GetValue(o);
                t = t.BaseType;
            }
            throw new Exception("no member " + name);
        }

        protected override void LoadContent()
        {
            var fx = new ContentManager(Services, root).Load<Effect>(asset);
            Console.WriteLine($"{asset}: {fx.Parameters.Count} parameters");
            for (int i = 0; i < fx.Parameters.Count; i++)
            {
                var p = fx.Parameters[i];
                var data = Get(p, "Data") as float[];
                Console.WriteLine($"  [{i}] {p.Name} {p.ParameterClass}/{p.ParameterType} {p.RowCount}x{p.ColumnCount} elems={p.Elements.Count}" + (data != null && data.Length <= 4 ? " = " + string.Join(",", data) : ""));
            }
            var cbs = (Array)Get(fx, "ConstantBuffers");
            for (int c = 0; c < cbs.Length; c++)
            {
                var cb = cbs.GetValue(c);
                var ps = (int[])Get(cb, "_parameters"); var offs = (int[])Get(cb, "_offsets");
                Console.WriteLine($"  cbuffer {c} '{Get(cb, "_name")}' size={((byte[])Get(cb, "_buffer")).Length}");
                for (int j = 0; j < ps.Length; j++) Console.WriteLine($"     @{offs[j],4} {fx.Parameters[ps[j]].Name}");
            }
            var shaders = (Array)Get(fx, "_shaders");
            for (int s = 0; s < shaders.Length; s++)
            {
                var sh = shaders.GetValue(s);
                var samplers = (Array)Get(sh, "Samplers");
                var sdesc = string.Join(", ", samplers.Cast<object>().Select(x => $"{Get(x, "name")}(tex{Get(x, "textureSlot")}/s{Get(x, "samplerSlot")} param={Get(x, "parameter")})"));
                var attrs = (Array)Get(sh, "Attributes");
                var adesc = string.Join(", ", attrs.Cast<object>().Select(x => $"{Get(x, "name")}={Get(x, "usage")}{Get(x, "index")}@{Get(x, "location")}"));
                Console.WriteLine($"  shader {s} {Get(sh, "Stage")} {Get(sh, "Entrypoint")} cbuffers=[{string.Join(",", (int[])Get(sh, "CBuffers"))}] samplers=[{sdesc}] attrs=[{adesc}]");
            }
            foreach (var t in fx.Techniques)
                foreach (var pass in t.Passes)
                    Console.WriteLine($"  tech {t.Name}/{pass.Name} vs={Array.IndexOf(shaders, Get(pass, "_vertexShader"))} ps={Array.IndexOf(shaders, Get(pass, "_pixelShader"))}");
            Exit();
        }
    }
}


namespace ContentCheck
{
    /// <summary>SpriteFont dump: texture format and alpha statistics (0 / partial / 255) per font.</summary>
    class FontDumpGame : Game
    {
        readonly string root; readonly string[] assets;
        public FontDumpGame(string root, string[] assets)
        {
            this.root = root; this.assets = assets;
            new GraphicsDeviceManager(this) { GraphicsProfile = GraphicsProfile.HiDef, PreferredBackBufferWidth = 320, PreferredBackBufferHeight = 200 };
        }

        protected override void LoadContent()
        {
            var cm = new ContentManager(Services, root);
            foreach (var asset in assets)
            {
                var font = cm.Load<SpriteFont>(asset);
                var tex = font.Texture;
                string stats = "";
                if (tex.Format == SurfaceFormat.Color)
                {
                    var px = new Color[tex.Width * tex.Height];
                    tex.GetData(px);
                    int zero = px.Count(p => p.A == 0), full = px.Count(p => p.A == 255);
                    stats = $" alpha: 0={zero} 255={full} partial={px.Length - zero - full}; rgb>alpha (not premultiplied) = {px.Count(p => p.R > p.A)}";
                }
                Console.WriteLine($"{asset}: {tex.Width}x{tex.Height} {tex.Format} glyphs={font.Glyphs.Length} lineSpacing={font.LineSpacing}{stats}");

                // Render "enter" dark on white (as on a key cap) and white on dark, save as PNG next to the exe.
                var rt = new RenderTarget2D(GraphicsDevice, 200, 80);
                GraphicsDevice.SetRenderTarget(rt);
                GraphicsDevice.Clear(Color.White);
                var batch = new SpriteBatch(GraphicsDevice);
                batch.Begin();
                batch.DrawString(font, "enter tab", new Vector2(4, 4), new Color(40, 40, 40));
                batch.End();
                GraphicsDevice.SetRenderTarget(null);
                string png = Path.Combine(AppContext.BaseDirectory, "font_" + asset.Replace('/', '_') + (root.Contains("Original") ? "_ref" : "") + ".png");
                using (var s = File.Create(png)) rt.SaveAsPng(s, rt.Width, rt.Height);
                Console.WriteLine("  -> " + png);
            }
            Exit();
        }
    }
}
