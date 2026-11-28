// PORT: new file (not in the original). MIT license, same as the rest of the port.

using System;
using System.Collections.Generic;

using Microsoft.Xna.Framework.Graphics;

namespace Boku.Platform
{
    /// <summary>
    /// Load-time fixes for models built by XNA (the fallback .xnb files, PORTING_NOTES R4).
    /// </summary>
    public static class ModelFixups
    {
        /// <summary>
        /// PORT: XNA (D3D9) reads VertexElementFormat.Color as normalized bytes (UBYTE4N) whatever
        /// the usage. MonoGame's OpenGL backend only normalizes bytes when the *usage* is Color,
        /// so a BlendWeight0 stored as Color reaches the skinning shader as 0..255 instead of
        /// 0..1, and skinned models blow up (skin.fx: lastWeight = 1 - sum of the others).
        /// Rewrites such vertex buffers with the weights as NormalizedShort4 (normalized on GL),
        /// same values. Idempotent: a fixed buffer has no Color-format weights left.
        /// </summary>
        public static void Apply(Model model)
        {
            var replaced = new Dictionary<VertexBuffer, VertexBuffer>();
            foreach (ModelMesh mesh in model.Meshes)
            {
                foreach (ModelMeshPart part in mesh.MeshParts)
                {
                    VertexBuffer vb = part.VertexBuffer;
                    if (vb == null)
                        continue;
                    VertexBuffer fixedVb;
                    if (!replaced.TryGetValue(vb, out fixedVb))
                    {
                        fixedVb = NormalizeColorWeights(vb);
                        replaced.Add(vb, fixedVb);
                    }
                    if (fixedVb != vb)
                        part.VertexBuffer = fixedVb;
                }
            }
            foreach (var kv in replaced)
                if (kv.Value != kv.Key)
                    kv.Key.Dispose();
        }

        static VertexBuffer NormalizeColorWeights(VertexBuffer vb)
        {
            VertexDeclaration decl = vb.VertexDeclaration;
            VertexElement[] elements = decl.GetVertexElements();
            int weightIdx = Array.FindIndex(elements, e =>
                e.VertexElementUsage == VertexElementUsage.BlendWeight && e.VertexElementFormat == VertexElementFormat.Color);
            if (weightIdx < 0)
                return vb;

            // New layout: the weights grow from 4 to 8 bytes; everything after them moves by 4.
            int oldStride = decl.VertexStride;
            int newStride = oldStride + 4;
            int weightOffset = elements[weightIdx].Offset;
            var newElements = new VertexElement[elements.Length];
            for (int i = 0; i < elements.Length; i++)
            {
                VertexElement e = elements[i];
                int offset = e.Offset > weightOffset ? e.Offset + 4 : e.Offset;
                VertexElementFormat format = i == weightIdx ? VertexElementFormat.NormalizedShort4 : e.VertexElementFormat;
                newElements[i] = new VertexElement(offset, format, e.VertexElementUsage, e.UsageIndex);
            }

            int count = vb.VertexCount;
            byte[] src = new byte[count * oldStride];
            vb.GetData(src);
            byte[] dst = new byte[count * newStride];
            for (int v = 0; v < count; v++)
            {
                int s = v * oldStride;
                int d = v * newStride;
                // Bytes before the weights, the weights themselves, and the bytes after them.
                Buffer.BlockCopy(src, s, dst, d, weightOffset);
                for (int c = 0; c < 4; c++)
                {
                    short w = (short)Math.Round(src[s + weightOffset + c] * (32767.0 / 255.0));
                    dst[d + weightOffset + 2 * c] = (byte)(w & 0xff);
                    dst[d + weightOffset + 2 * c + 1] = (byte)(w >> 8);
                }
                Buffer.BlockCopy(src, s + weightOffset + 4, dst, d + weightOffset + 8, oldStride - weightOffset - 4);
            }

            var result = new VertexBuffer(vb.GraphicsDevice, new VertexDeclaration(newStride, newElements), count, vb.BufferUsage);
            result.SetData(dst);
            return result;
        }
    }
}
