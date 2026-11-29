// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.


using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

using Boku.Platform;   // PORT (D3): ISystemFontFace replaces System.Drawing.Font

namespace Boku.Common
{

    /// <summary>
    /// Simple wrapper for a System Font class that
    /// helps it act more like SpriteFonts.
    /// </summary>
    public class SystemFont
    {
        // PORT (D3): was a System.Drawing.Font; the GDI+ measuring code moved to GdiTextRasterizer.
        ISystemFontFace font;

        public ISystemFontFace Font
        {
            get { return font; }
        }

        /// <summary>
        /// graphics.DrawString adds padding at the beginning and end of a rendered
        /// string based on font size.  This is just one end, not the sum of both ends.
        /// </summary>
        public float Padding
        {
            get { return font.Padding; }
        }

        public int LineSpacing
        {
            get { return font.LineSpacing; }
        }

        public SystemFont(string familyName, float emSize, FontStyle style = FontStyle.Regular)
        {
            font = SysFont.Rasterizer.CreateFont(familyName, emSize, style);
        }

        /// <summary>
        /// Returns the actual size of the rendered string without padding.
        /// </summary>
        /// <param name="text"></param>
        /// <returns></returns>
        public Vector2 MeasureString(string text)
        {
            Vector2 result = font.MeasureString(text);

            // Remove padding.
            result.X -= 2.0f * Padding;

            return result;
        }   // end of MeasureString()

    }   // end of class SystemFont
}   // end of namespace Boku.Common
