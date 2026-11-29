// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

using System;
using System.IO;

namespace Boku.Platform
{
    /// <summary>
    /// PORT (D3): a TrueType/OpenType font file as FontStashSharp needs it, plus the vertical metrics that
    /// GDI+ sizes text by. FontStashSharp's stb_truetype loader can't open a .ttc collection (it always reads
    /// offset 0), so the first face of a collection is copied out into a standalone font.
    /// </summary>
    class FontFileData
    {
        public string Path;
        public byte[] Data;
        public int UnitsPerEm;
        public int Ascender;    // hhea, positive
        public int Descender;   // hhea, negative
        public int LineGap;     // hhea
        public int WinAscent;   // OS/2 usWinAscent (where GDI puts the baseline), or Ascender without an OS/2 table

        /// <summary>Returns null if the file can't be read or is not a TrueType/OpenType font.</summary>
        public static FontFileData Load(string path)
        {
            try
            {
                byte[] file = File.ReadAllBytes(path);
                byte[] data = Tag(file, 0) == "ttcf" ? ExtractFirstFace(file) : file;
                if (data == null)
                {
                    return null;
                }

                int head = FindTable(data, "head");
                int hhea = FindTable(data, "hhea");
                if (head < 0 || hhea < 0)
                {
                    return null;
                }

                FontFileData result = new FontFileData();
                result.Path = path;
                result.Data = data;
                result.UnitsPerEm = U16(data, head + 18);
                result.Ascender = S16(data, hhea + 4);
                result.Descender = S16(data, hhea + 6);
                result.LineGap = S16(data, hhea + 8);
                int os2 = FindTable(data, "OS/2");
                result.WinAscent = os2 >= 0 && U16(data, os2 + 74) > 0 ? U16(data, os2 + 74) : result.Ascender;
                if (result.UnitsPerEm <= 0 || result.Ascender - result.Descender <= 0)
                {
                    return null;
                }
                return result;
            }
            catch (Exception e)
            {
                PortLog.Write("FontFileData.Load " + path, e);
                return null;
            }
        }

        /// <summary>
        /// Builds a standalone sfnt from face 0 of a collection: same table directory, each table copied
        /// after it with its offset rewritten (collection offsets are relative to the start of the .ttc).
        /// </summary>
        static byte[] ExtractFirstFace(byte[] ttc)
        {
            int numFonts = (int)U32(ttc, 8);
            if (numFonts < 1)
            {
                return null;
            }
            int faceStart = (int)U32(ttc, 12);
            int numTables = U16(ttc, faceStart + 4);
            int dirSize = 12 + 16 * numTables;

            int total = dirSize;
            for (int i = 0; i < numTables; i++)
            {
                int length = (int)U32(ttc, faceStart + 12 + 16 * i + 12);
                total += (length + 3) & ~3;
            }

            byte[] result = new byte[total];
            Array.Copy(ttc, faceStart, result, 0, dirSize);

            int offset = dirSize;
            for (int i = 0; i < numTables; i++)
            {
                int record = 12 + 16 * i;
                int srcOffset = (int)U32(ttc, faceStart + record + 8);
                int length = (int)U32(ttc, faceStart + record + 12);
                Array.Copy(ttc, srcOffset, result, offset, length);
                WriteU32(result, record + 8, (uint)offset);
                offset += (length + 3) & ~3;
            }
            return result;
        }

        static int FindTable(byte[] data, string tag)
        {
            int numTables = U16(data, 4);
            for (int i = 0; i < numTables; i++)
            {
                int record = 12 + 16 * i;
                if (Tag(data, record) == tag)
                {
                    return (int)U32(data, record + 8);
                }
            }
            return -1;
        }

        static string Tag(byte[] d, int o) { return new string(new[] { (char)d[o], (char)d[o + 1], (char)d[o + 2], (char)d[o + 3] }); }
        static int U16(byte[] d, int o) { return (d[o] << 8) | d[o + 1]; }
        static int S16(byte[] d, int o) { return (short)((d[o] << 8) | d[o + 1]); }
        static uint U32(byte[] d, int o) { return ((uint)d[o] << 24) | ((uint)d[o + 1] << 16) | ((uint)d[o + 2] << 8) | d[o + 3]; }
        static void WriteU32(byte[] d, int o, uint v) { d[o] = (byte)(v >> 24); d[o + 1] = (byte)(v >> 16); d[o + 2] = (byte)(v >> 8); d[o + 3] = (byte)v; }
    }
}
