// Usage: XsbPatch <in.xsb> [out.xsb]
// MonoGame 3.8.6.1's XACT runtime throws NotImplementedException("Pitch event") for "Set Pitch" clip events (type 7), which
// makes the whole sound bank unloadable. Kodu.xap has two such events (UI cues with a slow pitch ramp). This tool walks the
// sound bank exactly as Microsoft.Xna.Framework.Audio.SoundBank/XactSound/XactClip do and rewrites each type 7 event as a
// type 8 (Set Volume) event with an absolute value of 0 dB, which the runtime accepts and which is a no-op for these cues.
// Both event types carry the same 16-byte payload (2 bytes, flags byte, float, 9 bytes). Without an output path it only reports.
using System;
using System.IO;

static class Program
{
    static int Main(string[] args)
    {
        if (args.Length < 1) { Console.Error.WriteLine("usage: XsbPatch <in.xsb> [out.xsb]"); return 2; }
        byte[] data = File.ReadAllBytes(args[0]);
        var r = new BinaryReader(new MemoryStream(data));
        int patched = 0;
        if (r.ReadUInt32() != 1262634067) throw new Exception("Not a sound bank");
        r.ReadUInt16(); r.ReadUInt16(); r.ReadUInt16(); r.ReadUInt32(); r.ReadUInt32(); r.ReadByte();
        uint simpleCount = r.ReadUInt16(), complexCount = r.ReadUInt16();
        r.ReadUInt16(); r.ReadUInt16(); r.ReadByte(); r.ReadUInt16(); r.ReadUInt16(); r.ReadUInt16();
        uint simpleOff = r.ReadUInt32(), complexOff = r.ReadUInt32();
        var sounds = new System.Collections.Generic.List<uint>();
        if (simpleCount != 0)
        {
            r.BaseStream.Seek(simpleOff, SeekOrigin.Begin);
            for (int i = 0; i < simpleCount; i++) { r.ReadByte(); sounds.Add(r.ReadUInt32()); }
        }
        r.BaseStream.Seek(complexOff, SeekOrigin.Begin);
        for (int k = 0; k < complexCount; k++)
        {
            if (((r.ReadByte() >> 2) & 1) != 0) { sounds.Add(r.ReadUInt32()); r.ReadUInt32(); }
            else
            {
                uint off = r.ReadUInt32(); r.ReadUInt32(); long next = r.BaseStream.Position;
                r.BaseStream.Seek(off, SeekOrigin.Begin);
                uint n = r.ReadUInt16(); ushort fl = r.ReadUInt16(); r.ReadByte(); r.ReadUInt16(); r.ReadByte();
                uint mode = (uint)((fl >> 3) & 7);
                for (uint l = 0; l < n; l++)
                {
                    switch (mode)
                    {
                        case 0: r.ReadUInt16(); r.ReadByte(); r.ReadByte(); r.ReadByte(); break;
                        case 1: sounds.Add(r.ReadUInt32()); r.ReadByte(); r.ReadByte(); break;
                        case 3: sounds.Add(r.ReadUInt32()); r.ReadSingle(); r.ReadSingle(); r.ReadUInt32(); break;
                        case 4: r.ReadUInt16(); r.ReadByte(); break;
                        default: throw new NotSupportedException("recorded sound mode " + mode);
                    }
                }
                r.BaseStream.Seek(next, SeekOrigin.Begin);
            }
            r.ReadByte(); r.ReadUInt16(); r.ReadUInt16(); r.ReadByte();
        }

        foreach (uint soundOff in sounds)
        {
            r.BaseStream.Seek(soundOff, SeekOrigin.Begin);
            byte b = r.ReadByte();
            bool complex = (b & 1) != 0, hasRpc = (b & 0xE) != 0, reverb = (b & 0x10) != 0;
            r.ReadUInt16(); r.ReadByte(); r.ReadInt16(); r.ReadByte(); r.ReadUInt16();
            int clips = 0;
            if (complex) clips = r.ReadByte(); else { r.ReadUInt16(); r.ReadByte(); }
            if (hasRpc) { long p = r.BaseStream.Position; ushort len = r.ReadUInt16(); r.BaseStream.Seek(p + len, SeekOrigin.Begin); }
            if (reverb) r.BaseStream.Seek(7, SeekOrigin.Current);
            for (int c = 0; c < clips; c++)
            {
                r.ReadByte(); uint evOff = r.ReadUInt32(); r.ReadUInt16(); r.ReadUInt16();
                long afterClip = r.BaseStream.Position;
                r.BaseStream.Seek(evOff, SeekOrigin.Begin);
                int ne = r.ReadByte();
                for (int e = 0; e < ne; e++)
                {
                    long evPos = r.BaseStream.Position;
                    uint info = r.ReadUInt32(); r.ReadUInt16();
                    switch (info & 0x1F)
                    {
                        case 1: r.BaseStream.Seek(10, SeekOrigin.Current); break;
                        case 3: { r.BaseStream.Seek(7, SeekOrigin.Current); ushort n = r.ReadUInt16(); r.BaseStream.Seek(6 + 5 * n, SeekOrigin.Current); break; }
                        case 4: r.BaseStream.Seek(34, SeekOrigin.Current); break;
                        case 6: { r.BaseStream.Seek(31, SeekOrigin.Current); ushort n = r.ReadUInt16(); r.BaseStream.Seek(6 + 5 * n, SeekOrigin.Current); break; }
                        case 7:
                        {
                            Console.WriteLine($"Pitch event at 0x{evPos:X}: payload " + BitConverter.ToString(data, (int)r.BaseStream.Position, 16));
                            data[evPos] = (byte)((info & ~0x1Fu) | 8);       // type 7 -> 8 (low byte holds the type bits)
                            long pl = r.BaseStream.Position;
                            data[pl + 2] = 0;                                // flags: absolute
                            Array.Clear(data, (int)pl + 3, 4);               // value 0 (dB * 100)
                            r.BaseStream.Seek(16, SeekOrigin.Current); patched++; break;
                        }
                        case 8: r.BaseStream.Seek(16, SeekOrigin.Current); break;
                        default: throw new NotSupportedException($"event type {info & 0x1F} at 0x{evPos:X}");
                    }
                }
                r.BaseStream.Seek(afterClip, SeekOrigin.Begin);
            }
        }
        Console.WriteLine($"{sounds.Count} sounds walked, {patched} pitch event(s) {(args.Length > 1 ? "patched" : "found")}");
        if (args.Length > 1) File.WriteAllBytes(args[1], data);
        return 0;
    }
}
