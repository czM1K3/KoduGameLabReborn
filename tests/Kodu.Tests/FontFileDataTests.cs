using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Boku.Platform;
using Xunit;

namespace Kodu.Tests
{
    public sealed class FontFileDataTests : IDisposable
    {
        readonly TempDir dir = new TempDir();

        public FontFileDataTests()
        {
            // A failed load is logged; keep that out of the player's real Log.txt.
            typeof(PortLog).GetField("path", BindingFlags.NonPublic | BindingFlags.Static)
                .SetValue(null, Path.Combine(Path.GetTempPath(), "kodu-tests-log.txt"));
        }

        public void Dispose() { dir.Dispose(); }

        [Fact]
        public void ReadsVerticalMetrics()
        {
            FontFileData font = FontFileData.Load(dir.Write("a.ttf", Font(winAscent: 1900)));

            Assert.Equal(2048, font.UnitsPerEm);
            Assert.Equal(1500, font.Ascender);
            Assert.Equal(-500, font.Descender);
            Assert.Equal(90, font.LineGap);
            Assert.Equal(1900, font.WinAscent);
        }

        [Fact]
        public void UsesAscenderWhenThereIsNoOs2Table()
        {
            FontFileData font = FontFileData.Load(dir.Write("a.ttf", Font(winAscent: null)));

            Assert.Equal(1500, font.WinAscent);
        }

        [Fact]
        public void ExtractsTheFirstFaceOfACollection()
        {
            const int faceStart = 16;
            byte[] face = Font(winAscent: 1900, baseOffset: faceStart);
            var ttc = new List<byte>(Encoding.ASCII.GetBytes("ttcf"));
            ttc.AddRange(BigEndian(0x00010000));
            ttc.AddRange(BigEndian(1));
            ttc.AddRange(BigEndian(faceStart));
            ttc.AddRange(face);

            FontFileData font = FontFileData.Load(dir.Write("a.ttc", ttc.ToArray()));

            Assert.Equal(2048, font.UnitsPerEm);
            Assert.Equal(1900, font.WinAscent);
            Assert.NotEqual("ttcf", Encoding.ASCII.GetString(font.Data, 0, 4));
        }

        [Fact]
        public void ReturnsNullForBadFiles()
        {
            Assert.Null(FontFileData.Load(dir.Write("junk.ttf", "not a font at all")));
            Assert.Null(FontFileData.Load(Path.Combine(dir.Path, "missing.ttf")));
        }

        static byte[] BigEndian(int v) { return new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v }; }

        static void PutU16(byte[] t, int offset, int v) { t[offset] = (byte)(v >> 8); t[offset + 1] = (byte)v; }

        /// <summary>A minimal sfnt: table directory plus head, hhea and (optionally) OS/2.</summary>
        static byte[] Font(int? winAscent, int baseOffset = 0)
        {
            var tables = new List<(string Tag, byte[] Data)> { ("head", new byte[54]), ("hhea", new byte[36]) };
            PutU16(tables[0].Data, 18, 2048);
            PutU16(tables[1].Data, 4, 1500);
            PutU16(tables[1].Data, 6, -500);
            PutU16(tables[1].Data, 8, 90);
            if (winAscent != null)
            {
                var os2 = new byte[78];
                PutU16(os2, 74, winAscent.Value);
                tables.Add(("OS/2", os2));
            }

            var file = new List<byte>(BigEndian(0x00010000));
            file.AddRange(new byte[] { 0, (byte)tables.Count, 0, 0, 0, 0, 0, 0 });
            int offset = 12 + 16 * tables.Count;
            foreach (var t in tables)
            {
                file.AddRange(Encoding.ASCII.GetBytes(t.Tag));
                file.AddRange(BigEndian(0));
                file.AddRange(BigEndian(baseOffset + offset));
                file.AddRange(BigEndian(t.Data.Length));
                offset += (t.Data.Length + 3) & ~3;
            }
            foreach (var t in tables)
            {
                file.AddRange(t.Data);
                file.AddRange(new byte[((t.Data.Length + 3) & ~3) - t.Data.Length]);
            }
            return file.ToArray();
        }
    }
}
