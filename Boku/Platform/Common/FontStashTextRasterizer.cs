// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

using System;
using System.Collections.Generic;

using FontStashSharp;
using FontStashSharp.Interfaces;

using Microsoft.Xna.Framework;

namespace Boku.Platform
{
    using FontStyle = Boku.Common.FontStyle;

    /// <summary>
    /// PORT (D3, §7 item 1): SysFont's text rasterizer for Linux/macOS, built on FontStashSharp (stb_truetype, fully
    /// managed). FontStashSharp lays out and rasterizes the glyphs into CPU-side atlases (<see cref="AlphaTexture"/>);
    /// this class blits them into its own premultiplied BGRA bitmap, which SysFont then uploads like the GDI+ one.
    /// No GPU state is touched, so it can't disturb the game's rendering.
    /// Differences from GDI+: no padding around strings (Padding is 0), outlines are a dilation of the glyph
    /// coverage instead of a stroked path, no hinting, and the font files are whatever <see cref="SystemFontLocator"/>
    /// finds (metric-compatible substitutes on most Linux systems).
    /// </summary>
    class FontStashTextRasterizer : ISystemFontRasterizer
    {
        int width, height;
        byte[] pixels;                       // premultiplied B, G, R, A
        int dirtyX0, dirtyY0, dirtyX1, dirtyY1;  // area to clear; empty when x1 <= x0

        byte[] coverage = new byte[0];       // glyph coverage of the string being drawn
        byte[] outline = new byte[0];        // dilated coverage for the outline

        readonly BlitRenderer renderer;
        readonly Dictionary<string, FontFamilyEntry> families = new Dictionary<string, FontFamilyEntry>();

        public FontStashTextRasterizer()
        {
            renderer = new BlitRenderer();
        }

        public void Init(int width, int height)
        {
            this.width = width;
            this.height = height;
            pixels = new byte[width * height * 4];
            dirtyX0 = dirtyY0 = dirtyX1 = dirtyY1 = 0;
        }

        #region Fonts

        /// <summary>One FontSystem per (family, bold, italic): the primary file plus the script fallbacks.</summary>
        class FontFamilyEntry
        {
            public FontSystem System;
            public FontFileData Primary;
        }

        FontFamilyEntry GetFamily(string familyName, FontStyle style)
        {
            bool bold = (style & FontStyle.Bold) != 0;
            bool italic = (style & FontStyle.Italic) != 0;
            string key = familyName + "|" + bold + "|" + italic;

            FontFamilyEntry entry;
            if (families.TryGetValue(key, out entry))
            {
                return entry;
            }

            entry = new FontFamilyEntry();
            FontSystemSettings settings = new FontSystemSettings();
            settings.TextureWidth = 1024;
            settings.TextureHeight = 1024;
            settings.PremultiplyAlpha = false;
            entry.System = new FontSystem(settings);

            List<string> loaded = new List<string>();
            foreach (string path in SystemFontLocator.Find(familyName, bold, italic))
            {
                FontFileData data = FontFileData.Load(path);
                if (data == null)
                {
                    continue;
                }
                try
                {
                    entry.System.AddFont(data.Data);
                }
                catch (Exception e)
                {
                    PortLog.Write("FontStash AddFont " + path + ": " + e.Message);
                    continue;
                }
                if (entry.Primary == null)
                {
                    entry.Primary = data;
                }
                loaded.Add(System.IO.Path.GetFileName(path));
            }

            if (entry.Primary == null)
            {
                throw new InvalidOperationException("No usable font file found for \"" + familyName + "\"");
            }

            PortLog.Write("FontStash: \"" + familyName + "\" " + style + " -> " + string.Join(", ", loaded));
            families[key] = entry;
            return entry;
        }

        public ISystemFontFace CreateFont(string familyName, float emSize, FontStyle style)
        {
            return new Face(GetFamily(familyName, style), familyName, emSize, style);
        }

        class Face : ISystemFontFace
        {
            readonly FontFamilyEntry family;
            readonly float emPixels;
            readonly Dictionary<float, DynamicSpriteFont> sized = new Dictionary<float, DynamicSpriteFont>();

            public string Name { get; private set; }
            public float Size { get; private set; }
            public FontStyle Style { get; private set; }
            public float Padding { get { return 0.0f; } }
            public int LineSpacing { get; private set; }

            public Face(FontFamilyEntry family, string name, float emSize, FontStyle style)
            {
                this.family = family;
                Name = name;
                Size = emSize;
                Style = style;

                // GDI+ sizes fonts by the em (points at 96 dpi); FontStashSharp by ascender - descender.
                FontFileData f = family.Primary;
                emPixels = emSize * 96.0f / 72.0f;
                LineSpacing = (int)(emPixels * (f.Ascender - f.Descender + f.LineGap) / f.UnitsPerEm);
            }

            /// <summary>The FontStashSharp font for this face, scaled by <paramref name="scale"/>.</summary>
            /// <summary>
            /// GDI+ puts the baseline at the OS/2 win ascent below the layout top, FontStashSharp at the hhea ascender.
            /// For Calibri that is about 0.2 em, which moved all text up and clipped key-cap labels.
            /// </summary>
            public float BaselineShift
            {
                get
                {
                    FontFileData f = family.Primary;
                    return emPixels * (f.WinAscent - f.Ascender) / f.UnitsPerEm;
                }
            }

            public DynamicSpriteFont Get(float scale)
            {
                DynamicSpriteFont font;
                if (!sized.TryGetValue(scale, out font))
                {
                    FontFileData f = family.Primary;
                    float size = emPixels * scale * (f.Ascender - f.Descender) / f.UnitsPerEm;
                    font = family.System.GetFont(Math.Max(1.0f, size));
                    sized[scale] = font;
                }
                return font;
            }

            public Vector2 MeasureString(string text)
            {
                if (string.IsNullOrEmpty(text))
                {
                    return new Vector2(0, LineSpacing);
                }
                int lines = 1;
                foreach (char c in text)
                {
                    if (c == '\n') { ++lines; }
                }
                System.Numerics.Vector2 size = Get(1.0f).MeasureString(text);
                return new Vector2(size.X, lines * LineSpacing);
            }

            public override string ToString()
            {
                return "[FontStash: Name=" + Name + ", Size=" + Size + ", Style=" + Style + "]";
            }

            public void Dispose()
            {
                // The FontSystem is shared by every size of the family and lives as long as the rasterizer.
            }
        }

        #endregion

        #region Drawing

        public void DrawString(ISystemFontFace face, string text, Vector2 position, Color textColor, Vector2 scaling, Color outlineColor, float outlineWidth)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            Face f = (Face)face;
            if (scaling.X <= 0 || scaling.Y <= 0)
            {
                return;
            }

            // Like GDI+ under a scale transform: the position is scaled too. Glyphs are rasterized at the
            // vertical scale; a different horizontal scale stretches them.
            DynamicSpriteFont font = f.Get(scaling.Y);
            System.Numerics.Vector2 origin = new System.Numerics.Vector2(position.X * scaling.X, (position.Y + f.BaselineShift) * scaling.Y);
            System.Numerics.Vector2 stretch = new System.Numerics.Vector2(scaling.X / scaling.Y, 1.0f);

            Bounds bounds = font.TextBounds(text, origin, stretch);
            int pad = (int)Math.Ceiling(outlineWidth) + 2;
            int x0 = Math.Max(0, (int)Math.Floor(Math.Min(bounds.X, origin.X)) - pad);
            int y0 = Math.Max(0, (int)Math.Floor(Math.Min(bounds.Y, origin.Y)) - pad);
            int x1 = Math.Min(width, (int)Math.Ceiling(bounds.X2) + pad);
            int y1 = Math.Min(height, (int)Math.Ceiling(bounds.Y2) + pad);
            if (x1 <= x0 || y1 <= y0)
            {
                return;
            }

            int w = x1 - x0;
            int h = y1 - y0;
            if (coverage.Length < w * h)
            {
                coverage = new byte[w * h];
                outline = new byte[w * h];
            }
            Array.Clear(coverage, 0, w * h);

            renderer.Begin(coverage, x0, y0, w, h);
            font.DrawText(renderer, text, origin, FSColor.White, scale: stretch);

            if (outlineWidth > 0 && outlineColor.A > 0)
            {
                Dilate(coverage, outline, w, h, outlineWidth);
                Composite(outline, x0, y0, w, h, outlineColor);
            }
            if (textColor.A > 0)
            {
                Composite(coverage, x0, y0, w, h, textColor);
            }

            if (dirtyX1 <= dirtyX0)
            {
                dirtyX0 = x0; dirtyY0 = y0; dirtyX1 = x1; dirtyY1 = y1;
            }
            else
            {
                dirtyX0 = Math.Min(dirtyX0, x0);
                dirtyY0 = Math.Min(dirtyY0, y0);
                dirtyX1 = Math.Max(dirtyX1, x1);
                dirtyY1 = Math.Max(dirtyY1, y1);
            }
        }

        /// <summary>
        /// Outline mask: each pixel takes the strongest coverage within <paramref name="radius"/> pixels, faded over the
        /// last pixel for anti-aliasing. Matches GDI+'s round-joined stroke of width 2 * radius closely enough.
        /// </summary>
        static void Dilate(byte[] src, byte[] dst, int w, int h, float radius)
        {
            int r = (int)Math.Ceiling(radius + 0.5f);
            List<int> dx = new List<int>();
            List<int> dy = new List<int>();
            List<float> weight = new List<float>();
            for (int y = -r; y <= r; y++)
            {
                for (int x = -r; x <= r; x++)
                {
                    float wgt = MathHelper.Clamp(radius + 0.5f - (float)Math.Sqrt(x * x + y * y), 0.0f, 1.0f);
                    if (wgt > 0)
                    {
                        dx.Add(x); dy.Add(y); weight.Add(wgt);
                    }
                }
            }

            int n = weight.Count;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float best = 0;
                    for (int k = 0; k < n; k++)
                    {
                        int sx = x + dx[k];
                        int sy = y + dy[k];
                        if (sx < 0 || sy < 0 || sx >= w || sy >= h)
                        {
                            continue;
                        }
                        float v = src[sy * w + sx] * weight[k];
                        if (v > best) { best = v; }
                    }
                    dst[y * w + x] = (byte)Math.Min(255.0f, best + 0.5f);
                }
            }
        }

        /// <summary>"Over" blend of a solid color through a coverage mask into the premultiplied bitmap.</summary>
        void Composite(byte[] mask, int x0, int y0, int w, int h, Color color)
        {
            for (int y = 0; y < h; y++)
            {
                int row = ((y0 + y) * width + x0) * 4;
                for (int x = 0; x < w; x++)
                {
                    int a = mask[y * w + x] * color.A / 255;
                    if (a == 0)
                    {
                        continue;
                    }
                    int p = row + x * 4;
                    int inv = 255 - a;
                    pixels[p + 0] = (byte)((color.B * a + pixels[p + 0] * inv + 127) / 255);
                    pixels[p + 1] = (byte)((color.G * a + pixels[p + 1] * inv + 127) / 255);
                    pixels[p + 2] = (byte)((color.R * a + pixels[p + 2] * inv + 127) / 255);
                    pixels[p + 3] = (byte)(a + (pixels[p + 3] * inv + 127) / 255);
                }
            }
        }

        public void ReadPixels(Rectangle rect, byte[][] rows)
        {
            for (int y = 0; y < rect.Height; y++)
            {
                byte[] row = rows[y];
                int src = ((rect.Y + y) * width + rect.X) * 4;
                for (int x = 0; x < rect.Width; x++)
                {
                    int s = src + x * 4;
                    int d = x * 4;
                    int a = pixels[s + 3];
                    if (a == 0)
                    {
                        row[d] = row[d + 1] = row[d + 2] = row[d + 3] = 0;
                    }
                    else
                    {
                        // Back to straight alpha, like GDI+'s Format32bppArgb read of a PArgb bitmap.
                        row[d + 0] = (byte)Math.Min(255, pixels[s + 0] * 255 / a);
                        row[d + 1] = (byte)Math.Min(255, pixels[s + 1] * 255 / a);
                        row[d + 2] = (byte)Math.Min(255, pixels[s + 2] * 255 / a);
                        row[d + 3] = (byte)a;
                    }
                }
            }
        }

        public void Clear()
        {
            if (dirtyX1 > dirtyX0)
            {
                for (int y = dirtyY0; y < dirtyY1; y++)
                {
                    Array.Clear(pixels, (y * width + dirtyX0) * 4, (dirtyX1 - dirtyX0) * 4);
                }
            }
            dirtyX0 = dirtyY0 = dirtyX1 = dirtyY1 = 0;
        }

        public void Dispose()
        {
            foreach (FontFamilyEntry entry in families.Values)
            {
                entry.System.Dispose();
            }
            families.Clear();
            pixels = null;
        }

        #endregion

        #region FontStashSharp glue

        /// <summary>FontStashSharp's glyph atlas, kept on the CPU (alpha only).</summary>
        class AlphaTexture
        {
            public int Width, Height;
            public byte[] Alpha;
        }

        class AlphaTextureManager : ITexture2DManager
        {
            public object CreateTexture(int width, int height)
            {
                return new AlphaTexture { Width = width, Height = height, Alpha = new byte[width * height] };
            }

            public System.Drawing.Point GetTextureSize(object texture)
            {
                AlphaTexture t = (AlphaTexture)texture;
                return new System.Drawing.Point(t.Width, t.Height);
            }

            public void SetTextureData(object texture, System.Drawing.Rectangle bounds, byte[] data)
            {
                // data is RGBA, 4 bytes per pixel, for the given bounds. Glyphs are white, so alpha is the coverage.
                AlphaTexture t = (AlphaTexture)texture;
                for (int y = 0; y < bounds.Height; y++)
                {
                    int dst = (bounds.Y + y) * t.Width + bounds.X;
                    int src = y * bounds.Width * 4 + 3;
                    for (int x = 0; x < bounds.Width; x++)
                    {
                        t.Alpha[dst + x] = data[src + x * 4];
                    }
                }
            }
        }

        /// <summary>Receives FontStashSharp's glyph quads and accumulates their coverage (bilinear, so fractional positions and scales work).</summary>
        class BlitRenderer : IFontStashRenderer
        {
            readonly AlphaTextureManager textures = new AlphaTextureManager();
            byte[] target;
            int originX, originY, targetW, targetH;

            public BlitRenderer()
            {
            }

            public ITexture2DManager TextureManager { get { return textures; } }

            public void Begin(byte[] target, int originX, int originY, int w, int h)
            {
                this.target = target;
                this.originX = originX;
                this.originY = originY;
                targetW = w;
                targetH = h;
            }

            public void Draw(object texture, System.Numerics.Vector2 pos, System.Drawing.Rectangle? src, FSColor color, float rotation, System.Numerics.Vector2 scale, float depth)
            {
                AlphaTexture t = texture as AlphaTexture;
                if (t == null || scale.X <= 0 || scale.Y <= 0)
                {
                    return;
                }
                System.Drawing.Rectangle s = src ?? new System.Drawing.Rectangle(0, 0, t.Width, t.Height);
                if (s.Width <= 0 || s.Height <= 0)
                {
                    return;
                }

                // Destination area in target pixels.
                float left = pos.X - originX;
                float top = pos.Y - originY;
                float right = left + s.Width * scale.X;
                float bottom = top + s.Height * scale.Y;
                int dx0 = Math.Max(0, (int)Math.Floor(left));
                int dy0 = Math.Max(0, (int)Math.Floor(top));
                int dx1 = Math.Min(targetW, (int)Math.Ceiling(right));
                int dy1 = Math.Min(targetH, (int)Math.Ceiling(bottom));

                for (int y = dy0; y < dy1; y++)
                {
                    // Source coordinates of the destination pixel centre.
                    float sy = (y + 0.5f - top) / scale.Y - 0.5f;
                    int iy = (int)Math.Floor(sy);
                    float fy = sy - iy;
                    for (int x = dx0; x < dx1; x++)
                    {
                        float sx = (x + 0.5f - left) / scale.X - 0.5f;
                        int ix = (int)Math.Floor(sx);
                        float fx = sx - ix;

                        float v = Sample(t, s, ix, iy) * (1 - fx) * (1 - fy)
                                + Sample(t, s, ix + 1, iy) * fx * (1 - fy)
                                + Sample(t, s, ix, iy + 1) * (1 - fx) * fy
                                + Sample(t, s, ix + 1, iy + 1) * fx * fy;
                        if (v <= 0)
                        {
                            continue;
                        }

                        // Overlapping glyphs combine like "over" in alpha.
                        int i = y * targetW + x;
                        float a = target[i] / 255.0f;
                        float b = v / 255.0f;
                        target[i] = (byte)Math.Min(255.0f, (a + b * (1 - a)) * 255.0f + 0.5f);
                    }
                }
            }

            static float Sample(AlphaTexture t, System.Drawing.Rectangle s, int x, int y)
            {
                if (x < 0 || y < 0 || x >= s.Width || y >= s.Height)
                {
                    return 0;
                }
                return t.Alpha[(s.Y + y) * t.Width + s.X + x];
            }
        }

        #endregion
    }
}
