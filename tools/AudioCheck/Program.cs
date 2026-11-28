// Phase 4 audio smoke test. Usage: AudioCheck <dir containing Content\Audio>
using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework.Audio;

static class Program
{
    static int Main(string[] args)
    {
        string dir = Path.Combine(Path.GetFullPath(args.Length > 0 ? args[0] : "."), "Content", "Audio");
        // TitleContainer only takes paths relative to the exe (and drops ".."), so stage the banks next to the tool.
        string stage = Path.Combine(AppContext.BaseDirectory, "Content", "Audio"); Directory.CreateDirectory(stage);
        foreach (var f in Directory.GetFiles(dir)) File.Copy(f, Path.Combine(stage, Path.GetFileName(f)), true);
        string P(string n) => Path.Combine("Content", "Audio", n);
        AudioEngine engine;
        try { engine = new AudioEngine(P("Kodu.xgs")); Console.WriteLine("AudioEngine OK"); }
        catch (Exception e) { Console.WriteLine("AudioEngine FAILED: " + e); return 1; }

        var banks = new List<WaveBank>();
        foreach (var (name, args2) in new[] { ("Startup Wave Bank.xwb", 0), ("In Memory Wave Bank.xwb", 0), ("In Memory Wave Bank2.xwb", 0), ("Streaming Wave Bank.xwb", 0) })
        {
            try { banks.Add(args2 == 1 ? new WaveBank(engine, P(name), 0, 16) : new WaveBank(engine, P(name))); Console.WriteLine("WaveBank OK: " + name); }
            catch (Exception e) { Console.WriteLine("WaveBank FAILED: " + name + ": " + Describe(e)); }
        }
        SoundBank startup = null, sb = null;
        try { startup = new SoundBank(engine, P("Startup Sound Bank.xsb")); Console.WriteLine("SoundBank OK: Startup"); }
        catch (Exception e) { Console.WriteLine("SoundBank FAILED: Startup: " + Describe(e)); }
        try { sb = new SoundBank(engine, P("Sound Bank.xsb")); Console.WriteLine("SoundBank OK: Sound Bank"); }
        catch (Exception e) { Console.WriteLine("SoundBank FAILED: Sound Bank: " + Describe(e)); }
        engine.Update();

        if (startup != null) Try(startup, "Boku Enter", true);
        if (args.Length > 2 && args[1] == "rpcvolume" && sb != null)
        {
            // AudioCheck <dir> rpcvolume <cue>: the volume factor MonoGame's RPC curves give at Volume = 0, 0.5, 1
            // (Cue.UpdateRpcCurves, private). A cue whose "Volume" curve is ignored reports 1 for every value.
            var c = sb.GetCue(args[2]);
            c.Play();
            var m = typeof(Cue).GetMethod("UpdateRpcCurves", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            foreach (float v in new[] { 0f, 0.5f, 1f })
            {
                c.SetVariable("Volume", v);
                Console.WriteLine($"{args[2]}: Volume={v} -> RPC volume factor {m.Invoke(c, null)}");
            }
            c.Stop(AudioStopOptions.Immediate);
            return 0;
        }
        if (args.Length > 1 && args[1] == "probe" && sb != null)
        {
            engine.GetCategory("Music").Stop(AudioStopOptions.Immediate); engine.GetCategory("Music").Pause(); engine.GetCategory("Music").Resume(); engine.GetCategory("Music").SetVolume(0.7f);
            foreach (var name in new[] { "Dramatic B", "UI_Water", "Boku Enter" })
            {
                var bank = name == "Boku Enter" ? startup : sb;
                try
                {
                    var c = bank.GetCue(name); c.Play();
                    var sw = System.Diagnostics.Stopwatch.StartNew(); var st = new List<string>();
                    for (int i = 0; i < 8; i++) { engine.Update(); st.Add(c.IsPlaying ? "P" : c.IsStopped ? "S" : c.IsPaused ? "p" : c.IsPreparing ? "r" : "?"); System.Threading.Thread.Sleep(100); }
                    Console.WriteLine($"{name}: {string.Join("", st)}");
                    c.Stop(AudioStopOptions.Immediate);
                }
                catch (Exception e) { Console.WriteLine(name + " FAILED: " + Describe(e)); }
            }
            return 0;
        }
        if (sb != null)
        {
            // cue names from the xap
            string xap = args.Length > 1 ? args[1] : null;
            var names = new List<string>();
            if (xap != null)
                foreach (var l in File.ReadAllLines(xap)) { var t = l.Trim(); if (t.StartsWith("Name = ") && false) names.Add(t); }
            int ok = 0, bad = 0;
            var fails = new Dictionary<string, List<string>>();
            foreach (var n in CueNames(sb))
            {
                try { var c = sb.GetCue(n); c.Play(); engine.Update(); c.Stop(AudioStopOptions.Immediate); c.Dispose(); ok++; }
                catch (Exception e) { bad++; string k = Describe(e); if (!fails.TryGetValue(k, out var l)) fails[k] = l = new List<string>(); l.Add(n); }
            }
            Console.WriteLine($"Cues: {ok} ok, {bad} failed");
            foreach (var kv in fails) Console.WriteLine($"  {kv.Value.Count}x {kv.Key}: {string.Join(", ", kv.Value.GetRange(0, Math.Min(5, kv.Value.Count)))}");
        }
        // The calls Boku.Audio makes on categories and cues
        foreach (var cat in args.Length > 2 ? new string[0] : new[] { "UI", "Foley", "Music", "EnvTemp" })
        {
            try { var c = engine.GetCategory(cat); c.SetVolume(0.5f); c.Pause(); c.Resume(); c.Stop(AudioStopOptions.Immediate); Console.WriteLine("Category OK: " + cat); }
            catch (Exception e) { Console.WriteLine("Category FAILED: " + cat + ": " + Describe(e)); }
        }
        if (sb != null)
        {
            try
            {
                var c = sb.GetCue("Dramatic B"); { var l0 = new AudioListener(); var e0 = new AudioEmitter(); c.Apply3D(l0, e0); } c.Play();
                try { c.SetVariable("Volume", 0.5f); Console.WriteLine("SetVariable Volume OK"); } catch (Exception e) { Console.WriteLine("SetVariable Volume FAILED: " + Describe(e)); }
                var l = new AudioListener(); var em = new AudioEmitter { Position = new Microsoft.Xna.Framework.Vector3(1, 0, 5) };
                try { c.Apply3D(l, em); Console.WriteLine("Apply3D OK"); } catch (Exception e) { Console.WriteLine("Apply3D FAILED: " + Describe(e)); }
                Console.WriteLine($"after Play: IsPlaying={c.IsPlaying} IsStopped={c.IsStopped}"); for (int i = 0; i < 10; i++) { engine.Update(); System.Threading.Thread.Sleep(30); }
                Console.WriteLine($"Dramatic B: IsPlaying={c.IsPlaying} IsStopped={c.IsStopped}");
                c.Stop(AudioStopOptions.Immediate);
            }
            catch (Exception e) { Console.WriteLine("Cue test FAILED: " + Describe(e)); }
        }
        return 0;
    }

    static IEnumerable<string> CueNames(SoundBank sb)
    {
        // MonoGame's SoundBank keeps the cue table private
        var f = typeof(SoundBank).GetField("_sounds", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var d = (System.Collections.IDictionary)f.GetValue(sb);
        foreach (var k in d.Keys) yield return (string)k;
    }

    static void Try(SoundBank sb, string cue, bool play)
    {
        try { var c = sb.GetCue(cue); if (play) c.Play(); Console.WriteLine("Cue OK: " + cue); }
        catch (Exception e) { Console.WriteLine("Cue FAILED: " + cue + ": " + Describe(e)); }
    }

    static string Describe(Exception e) { while (e.InnerException != null) e = e.InnerException; return e.GetType().Name + ": " + e.Message.Replace('\n', ' '); }
}
