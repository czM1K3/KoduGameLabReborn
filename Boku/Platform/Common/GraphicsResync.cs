// PORT: new file (not in the original). MIT license, same as the rest of the port.

using Microsoft.Xna.Framework.Graphics;

namespace Boku.Platform
{
    /// <summary>
    /// Works around MonoGame GL losing track of texture bindings when textures are created.
    /// </summary>
    public static class GraphicsResync
    {
        /// <summary>
        /// Call after creating or loading textures (directly or through content). MonoGame's
        /// Texture2D construction binds the new GL texture on the active unit and does not restore
        /// the previous one, so GraphicsDevice.Textures thinks a different texture is bound there.
        /// The next sampler state applied to that unit then goes to the new texture (which can make
        /// it "incomplete": a mipmapped filter on a one-level texture samples opaque black), and
        /// the slot is not rebound because the collection sees no change. Clearing the slots forces
        /// every unit to be bound again before the next draw.
        /// </summary>
        public static void AfterResourceCreated(GraphicsDevice device)
        {
            if (device == null || device.IsDisposed)
                return;
            for (int i = 0; i < 16; i++)
            {
                try
                {
                    device.Textures[i] = null;
                }
                catch (System.IndexOutOfRangeException)
                {
                    break;  // fewer texture units than 16
                }
            }
        }
    }
}
