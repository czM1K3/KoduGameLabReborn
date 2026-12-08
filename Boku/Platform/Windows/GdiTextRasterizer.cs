// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.Versioning;

using Boku.Common;

namespace Boku.Platform.Windows
{
    using FontStyle = Boku.Common.FontStyle;
    using XnaColor = Microsoft.Xna.Framework.Color;
    using XnaRectangle = Microsoft.Xna.Framework.Rectangle;
    using XnaVector2 = Microsoft.Xna.Framework.Vector2;

    /// <summary>
    /// PORT (D3): the original GDI+ text rendering of SysFont/SystemFont, moved here unchanged behind
    /// <see cref="ISystemFontRasterizer"/>. System.Drawing.Common only works on Windows.
    /// </summary>
    [SupportedOSPlatform("windows")]
    class GdiTextRasterizer : ISystemFontRasterizer
    {
        Graphics graphics;
        Bitmap bitmap;
        Rectangle bitmapRect;
        System.Drawing.Drawing2D.Matrix identityMatrix = new System.Drawing.Drawing2D.Matrix();

        /// <summary>The DPI all text is laid out at, whatever the Windows display scaling is.</summary>
        const float LayoutDpi = 96.0f;

        public void Init(int width, int height)
        {
            bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            bitmapRect = new Rectangle(0, 0, width, height);

            // PORT: the original exe was DPI-unaware, so GDI+ always saw 96 DPI and Windows stretched the
            // whole window. The port is per-monitor DPI-aware (app.manifest), and a new Bitmap takes the
            // screen DPI, so point-sized fonts came out 1.5x too big at 150% scaling while the layout
            // (in pixels) stayed the same. Font sizes are designed for 96 DPI.
            bitmap.SetResolution(LayoutDpi, LayoutDpi);

            graphics = Graphics.FromImage(bitmap);
            graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            graphics.Clear(System.Drawing.Color.Transparent);
        }

        public ISystemFontFace CreateFont(string familyName, float emSize, FontStyle style)
        {
            return new GdiFontFace(this, new Font(familyName, emSize, (System.Drawing.FontStyle)style));
        }

        public void DrawString(ISystemFontFace face, string text, XnaVector2 entryPosition, XnaColor textColor, XnaVector2 scaling, XnaColor outlineColor, float outlineWidth)
        {
            GdiFontFace gdiFace = (GdiFontFace)face;
            Font font = gdiFace.Font;

            System.Drawing.Color brushColorFill = System.Drawing.Color.FromArgb(textColor.A, textColor.R, textColor.G, textColor.B);
            SolidBrush brushFill = new SolidBrush(brushColorFill);

            PointF position = new PointF(entryPosition.X, entryPosition.Y);

            bool scaled = false;
            if (scaling != XnaVector2.One)
            {
                System.Drawing.Drawing2D.Matrix mat = new System.Drawing.Drawing2D.Matrix();
                mat.Scale(scaling.X, scaling.Y);
                graphics.Transform = mat;
                scaled = true;
            }

            // Draw outlined?
            if (outlineWidth != 0)
            {
                System.Drawing.Color brushColorOutline = System.Drawing.Color.FromArgb(outlineColor.A, outlineColor.R, outlineColor.G, outlineColor.B);
                SolidBrush brushOutline = new SolidBrush(brushColorOutline);

                System.Drawing.Drawing2D.GraphicsPath myPath = new System.Drawing.Drawing2D.GraphicsPath();

                StringFormat format = StringFormat.GenericDefault;

                // Add the string to the path.
                myPath.AddString(text,
                    font.FontFamily,
                    (int)font.Style,
                    font.Size * 96.0f / 72.0f,
                    position,
                    format);

                // Draw outline.
                graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                // We use 2 * outlineWidth since stroke is centered on edge of text.  For instance,
                // to get an outline of 3 pixels we need to have a 6 pixel wide stroke since half
                // the outline stroke will be hidden underneath the main glyph rendering.
                Pen pen = new Pen(brushOutline, 2.0f * outlineWidth);
                pen.LineJoin = System.Drawing.Drawing2D.LineJoin.Round;
                graphics.DrawPath(pen, myPath);

                // Fill in center.
                graphics.FillPath(brushFill, myPath);

                format.Dispose();
                myPath.Dispose();
                brushOutline.Dispose();
            }
            else
            {
                // Non-outlined case.
                // Render text with offset.
                graphics.DrawString(text, font, brushFill, position);
            }

            if (scaled)
            {
                graphics.Transform = identityMatrix;
            }

            brushFill.Dispose();
        }

        public void ReadPixels(XnaRectangle rect, byte[][] rows)
        {
            Rectangle batchRect = new Rectangle(rect.X, rect.Y, rect.Width, rect.Height);

            // Lock down source bits.
            BitmapData bmpData = bitmap.LockBits(batchRect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);

            // Get the address of the first line.
            IntPtr ptr = bmpData.Scan0;
            // Copy data for each scanline.
            for (int i = 0; i < bmpData.Height; i++)
            {
                System.Runtime.InteropServices.Marshal.Copy(ptr + i * bmpData.Stride, rows[i], 0, bmpData.Width * 4);
            }
            bitmap.UnlockBits(bmpData);
        }

        public void Clear()
        {
            // TODO (****) is there a dirty rect version of this that is faster?
            // Maybe try DrawRectangle?
            graphics.Clear(System.Drawing.Color.Transparent);
        }

        public void Dispose()
        {
            if (graphics != null) { graphics.Dispose(); graphics = null; }
            if (bitmap != null) { bitmap.Dispose(); bitmap = null; }
        }

        /// <summary>Was SystemFont's System.Drawing.Font.</summary>
        class GdiFontFace : ISystemFontFace
        {
            readonly GdiTextRasterizer owner;
            float padding;

            public readonly Font Font;

            public GdiFontFace(GdiTextRasterizer owner, Font font)
            {
                this.owner = owner;
                Font = font;
            }

            public string Name { get { return Font.Name; } }
            public float Size { get { return Font.Size; } }
            public FontStyle Style { get { return (FontStyle)Font.Style; } }

            /// <summary>
            /// graphics.DrawString adds padding at the beginning and end of a rendered
            /// string based on font size.  This is just one end, not the sum of both ends.
            /// </summary>
            public float Padding
            {
                get
                {
                    if (padding == 0)
                    {
                        StringFormat format = new StringFormat(StringFormatFlags.MeasureTrailingSpaces);
                        SizeF m = owner.graphics.MeasureString("M", Font, PointF.Empty, format);
                        SizeF mm = owner.graphics.MeasureString("MM", Font, PointF.Empty, format);

                        padding = Math.Max(0.0f, (2.0f * m.Width - mm.Width) / 2.0f);
                    }
                    return padding;
                }
            }

            public int LineSpacing
            {
                // PORT: cached. Font.GetHeight() gets a screen DC and builds a Graphics on every call, and
                // Scoreboard asks for it per flying score per frame: 43% of the frame time in a world with
                // thousands of scoring actors. The font never changes, so the value doesn't either.
                get
                {
                    if (lineSpacing < 0)
                    {
                        // PORT: GetHeight() uses the screen DPI; see Init.
                        lineSpacing = (int)Font.GetHeight(LayoutDpi);
                    }
                    return lineSpacing;
                }
            }
            int lineSpacing = -1;

            public XnaVector2 MeasureString(string text)
            {
                StringFormat format = new StringFormat(StringFormatFlags.MeasureTrailingSpaces);
                SizeF size = owner.graphics.MeasureString(text, Font, PointF.Empty, format);
                return new XnaVector2(size.Width, size.Height);
            }

            public override string ToString()
            {
                return Font.ToString();
            }

            public void Dispose()
            {
                Font.Dispose();
            }
        }
    }
}
