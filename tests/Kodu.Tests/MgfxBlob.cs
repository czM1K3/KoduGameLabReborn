using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Xna.Framework.Graphics;

namespace Kodu.Tests
{
    /// <summary>
    /// Writes and reads hand-made MGFX effects (the layout of MonoGame 3.8.6's Effect.ReadEffect),
    /// without samplers, attributes, render states or annotations.
    /// </summary>
    class MgfxBlob
    {
        public class Param
        {
            public EffectParameterClass Class = EffectParameterClass.Vector;
            public EffectParameterType Type = EffectParameterType.Single;
            public string Name = "";
            public int Rows = 1, Columns = 4;
            public List<Param> Elements = new List<Param>();
            public float[] Data;
        }

        public class CBuffer
        {
            public int Size;
            public List<(int Param, int Offset)> Entries = new List<(int, int)>();
        }

        public class Shader
        {
            public bool IsVertex;
            public string Entrypoint = "Main";
            public string Code = "";
        }

        public int Version = 10;
        public List<CBuffer> CBuffers = new List<CBuffer>();
        public List<Shader> Shaders = new List<Shader>();
        public List<Param> Params = new List<Param>();
        public List<(int Vertex, int Pixel)> Passes = new List<(int, int)>();

        public byte[] Write()
        {
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(Encoding.ASCII.GetBytes("MGFX"));
            w.Write((byte)Version);
            w.Write((byte)0);       // profile
            w.Write(0);             // effect key

            w.Write(CBuffers.Count);
            foreach (CBuffer cb in CBuffers)
            {
                w.Write("cb");
                w.Write((short)cb.Size);
                w.Write(cb.Entries.Count);
                foreach (var e in cb.Entries)
                {
                    w.Write(e.Param);
                    w.Write((ushort)e.Offset);
                }
            }

            w.Write(Shaders.Count);
            foreach (Shader s in Shaders)
            {
                w.Write(s.IsVertex);
                if (Version > 10)
                {
                    w.Write("test.fx");
                    w.Write(s.Entrypoint);
                }
                byte[] code = Encoding.Latin1.GetBytes(s.Code);
                w.Write(code.Length);
                w.Write(code);
                w.Write((byte)0);                       // samplers
                w.Write((byte)CBuffers.Count);
                for (int i = 0; i < CBuffers.Count; i++)
                    w.Write((byte)i);
                w.Write((byte)0);                       // attributes
            }

            WriteParams(w, Params);

            w.Write(1);             // techniques
            w.Write("T");
            w.Write(0);
            w.Write(Passes.Count);
            foreach (var p in Passes)
            {
                w.Write("P");
                w.Write(0);
                w.Write(p.Vertex);
                w.Write(p.Pixel);
                w.Write(false);
                w.Write(false);
                w.Write(false);
            }
            w.Write(Encoding.ASCII.GetBytes("MGFX"));
            return ms.ToArray();
        }

        public static MgfxBlob Read(byte[] code)
        {
            var blob = new MgfxBlob { Version = code[4] };
            var r = new BinaryReader(new MemoryStream(code));
            r.ReadBytes(10);
            for (int i = r.ReadInt32(); i > 0; i--)
            {
                r.ReadString();
                var cb = new CBuffer { Size = r.ReadInt16() };
                for (int j = r.ReadInt32(); j > 0; j--)
                    cb.Entries.Add((r.ReadInt32(), r.ReadUInt16()));
                blob.CBuffers.Add(cb);
            }
            for (int i = r.ReadInt32(); i > 0; i--)
            {
                var s = new Shader { IsVertex = r.ReadBoolean() };
                if (blob.Version > 10)
                {
                    r.ReadString();
                    s.Entrypoint = r.ReadString();
                }
                s.Code = Encoding.Latin1.GetString(r.ReadBytes(r.ReadInt32()));
                r.ReadByte();
                r.ReadBytes(r.ReadByte());
                r.ReadByte();
                blob.Shaders.Add(s);
            }
            blob.Params = ReadParams(r);
            r.ReadInt32();
            r.ReadString();
            r.ReadInt32();
            for (int i = r.ReadInt32(); i > 0; i--)
            {
                r.ReadString();
                r.ReadInt32();
                blob.Passes.Add((r.ReadInt32(), r.ReadInt32()));
                r.ReadBytes(3);
            }
            if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "MGFX" || r.BaseStream.Position != code.Length)
                throw new InvalidDataException("Malformed MGFX trailer.");
            return blob;
        }

        static bool HasData(Param p)
        {
            return p.Elements.Count == 0 && (p.Type == EffectParameterType.Single || p.Type == EffectParameterType.Int32 || p.Type == EffectParameterType.Bool);
        }

        static void WriteParams(BinaryWriter w, List<Param> list)
        {
            w.Write(list.Count);
            foreach (Param p in list)
            {
                w.Write((byte)p.Class);
                w.Write((byte)p.Type);
                w.Write(p.Name);
                w.Write("");            // semantic
                w.Write(0);             // annotations
                w.Write((byte)p.Rows);
                w.Write((byte)p.Columns);
                WriteParams(w, p.Elements);
                w.Write(0);             // struct members
                if (HasData(p))
                    foreach (float f in p.Data ?? new float[p.Rows * p.Columns])
                        w.Write(f);
            }
        }

        static List<Param> ReadParams(BinaryReader r)
        {
            var list = new List<Param>();
            for (int i = r.ReadInt32(); i > 0; i--)
            {
                var p = new Param { Class = (EffectParameterClass)r.ReadByte(), Type = (EffectParameterType)r.ReadByte(), Name = r.ReadString() };
                r.ReadString();
                r.ReadInt32();
                p.Rows = r.ReadByte();
                p.Columns = r.ReadByte();
                p.Elements = ReadParams(r);
                ReadParams(r);
                if (HasData(p))
                    p.Data = Enumerable.Range(0, p.Rows * p.Columns).Select(_ => r.ReadSingle()).ToArray();
                list.Add(p);
            }
            return list;
        }
    }
}
