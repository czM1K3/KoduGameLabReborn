// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

using System;

using Microsoft.Xna.Framework;

namespace Boku.Common
{
    /// <summary>
    /// PORT (D3, §7 item 1): replaces System.Drawing.FontStyle in SysFont's public surface. Same values.
    /// </summary>
    [Flags]
    public enum FontStyle
    {
        Regular = 0,
        Bold = 1,
        Italic = 2,
        Underline = 4,
        Strikeout = 8,
    }
}

namespace Boku.Platform
{
    using FontStyle = Boku.Common.FontStyle;

    /// <summary>
    /// PORT (D3, §7 item 1): one font (family, size, style) of an <see cref="ISystemFontRasterizer"/>.
    /// The metrics follow GDI+ (Graphics.MeasureString / Font.GetHeight), which SysFont and TextBlob were written against.
    /// </summary>
    public interface ISystemFontFace : IDisposable
    {
        string Name { get; }
        /// <summary>Em size in points, as passed in.</summary>
        float Size { get; }
        FontStyle Style { get; }

        /// <summary>Space the rasterizer adds before (and after) a string; GDI+ adds about 1/6 em, others 0.</summary>
        float Padding { get; }

        /// <summary>Distance between baselines, in pixels.</summary>
        int LineSpacing { get; }

        /// <summary>Layout size of the string including <see cref="Padding"/> on both ends and trailing spaces.</summary>
        Vector2 MeasureString(string text);
    }

    /// <summary>
    /// PORT (D3, §7 item 1): the CPU text rasterizer behind SysFont. SysFont keeps the batching, caching and texture
    /// upload; the rasterizer only draws strings into its bitmap and hands the pixels back.
    /// Windows: GDI+ (<c>Platform/Windows/GdiTextRasterizer</c>, the original look). Elsewhere: FontStashSharp
    /// (<c>FontStashTextRasterizer</c>). Set <c>KODU_TEXT_RASTERIZER=fontstash</c> to use FontStashSharp on Windows too.
    /// </summary>
    public interface ISystemFontRasterizer : IDisposable
    {
        /// <summary>Allocates a transparent bitmap of the given size.</summary>
        void Init(int width, int height);

        /// <summary>Throws if the family or style is not available (SysFont then retries with the Regular style).</summary>
        ISystemFontFace CreateFont(string familyName, float emSize, FontStyle style);

        /// <summary>
        /// Draws the string with its layout box's top-left corner at <paramref name="position"/>, in bitmap pixels.
        /// <paramref name="scaling"/> scales the glyphs and the position (like a scale transform on the bitmap).
        /// <paramref name="outlineWidth"/> &gt; 0 adds an outline of that many pixels around the glyphs.
        /// </summary>
        void DrawString(ISystemFontFace font, string text, Vector2 position, Color textColor, Vector2 scaling, Color outlineColor, float outlineWidth);

        /// <summary>
        /// Copies <paramref name="rect"/> (already clipped to the bitmap) into <paramref name="rows"/>: one array per row,
        /// 4 bytes per pixel in B, G, R, A order, not premultiplied (the layout of GDI+'s Format32bppArgb).
        /// </summary>
        void ReadPixels(Rectangle rect, byte[][] rows);

        /// <summary>Makes the whole bitmap transparent again.</summary>
        void Clear();
    }
}
