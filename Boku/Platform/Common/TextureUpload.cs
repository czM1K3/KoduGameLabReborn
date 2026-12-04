// PORT: new file (not in the original). MIT license, same as the rest of the port.

using System;
using System.Reflection;
using System.Runtime.InteropServices;

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Boku.Platform
{
    /// <summary>
    /// PORT: Texture2D.SetData for textures that change every frame, without MonoGame GL's glFinish.
    /// MonoGame 3.8.6 DesktopGL ends every Texture2D.SetData with glFinish(), which makes the CPU wait until the GPU
    /// has drawn everything queued so far. XNA/D3D9 had no such wait. Kodu re-uploads SysFont text whenever a string
    /// changes (a score or timer on screen: every frame), so the CPU and the GPU took turns instead of overlapping;
    /// fast GPUs whose driver queues work deeply (NVIDIA) lost the most.
    /// This path does the same glTexSubImage2D, restores the 2D binding of the active unit like MonoGame does, and
    /// skips the glFinish. GL orders the upload after the draws already issued, so earlier draws still see the old texels.
    /// Only plain 4-byte formats on the main thread; anything else (or a failure to reach GL) falls back to SetData.
    /// Fragile against a MonoGame upgrade: reads the internal Texture.glTexture field.
    /// </summary>
    public static unsafe class TextureUpload
    {
        const int GL_TEXTURE_2D = 0x0DE1;
        const int GL_TEXTURE_BINDING_2D = 0x8069;
        const int GL_UNPACK_ALIGNMENT = 0x0CF5;
        const int GL_RGBA = 0x1908;
        const int GL_UNSIGNED_BYTE = 0x1401;

        static bool initialized;
        static bool available;
        static FieldInfo glTextureField;
        static delegate* unmanaged[Stdcall]<int, int*, void> glGetIntegerv;
        static delegate* unmanaged[Stdcall]<int, int, void> glBindTexture;
        static delegate* unmanaged[Stdcall]<int, int, void> glPixelStorei;
        static delegate* unmanaged[Stdcall]<int, int, int, int, int, int, int, int, void*, void> glTexSubImage2D;

        /// <summary>Same arguments as Texture2D.SetData(level, rect, data, startIndex, elementCount).</summary>
        public static void SetData<T>(Texture2D texture, int level, Rectangle rect, T[] data, int startIndex, int elementCount) where T : unmanaged
        {
            if (!TrySetData(texture, level, rect, data, startIndex, elementCount))
            {
                texture.SetData<T>(level, rect, data, startIndex, elementCount);
            }
        }

        static bool TrySetData<T>(Texture2D texture, int level, Rectangle rect, T[] data, int startIndex, int elementCount) where T : unmanaged
        {
            if (sizeof(T) != 4 || texture == null || texture.IsDisposed || texture.Format != SurfaceFormat.Color
                || data == null || System.Threading.Thread.CurrentThread.ManagedThreadId != BokuGame.ThreadId
                || !Initialize())
            {
                return false;
            }

            // The checks MonoGame's SetData would have made (it throws; we let it, through the fallback).
            int levelWidth = Math.Max(1, texture.Width >> level);
            int levelHeight = Math.Max(1, texture.Height >> level);
            if (level < 0 || level >= texture.LevelCount || rect.Width <= 0 || rect.Height <= 0
                || rect.X < 0 || rect.Y < 0 || rect.Right > levelWidth || rect.Bottom > levelHeight
                || elementCount != rect.Width * rect.Height || startIndex < 0 || startIndex + elementCount > data.Length)
            {
                return false;
            }

            int name = (int)glTextureField.GetValue(texture);
            if (name <= 0)
            {
                return false;   // GL texture not created yet: MonoGame's path creates it.
            }

            int previous;
            glGetIntegerv(GL_TEXTURE_BINDING_2D, &previous);
            if (previous != name)
            {
                glBindTexture(GL_TEXTURE_2D, name);
            }
            glPixelStorei(GL_UNPACK_ALIGNMENT, 4);
            fixed (T* p = &data[startIndex])
            {
                glTexSubImage2D(GL_TEXTURE_2D, level, rect.X, rect.Y, rect.Width, rect.Height, GL_RGBA, GL_UNSIGNED_BYTE, p);
            }
            if (previous != name)
            {
                glBindTexture(GL_TEXTURE_2D, previous);
            }
            return true;
        }

        static bool Initialize()
        {
            if (initialized)
            {
                return available;
            }
            initialized = true;
            try
            {
                glTextureField = typeof(Texture).GetField("glTexture", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                IntPtr getProc = SdlNative.GetExport("SDL_GL_GetProcAddress");
                if (glTextureField == null || glTextureField.FieldType != typeof(int) || getProc == IntPtr.Zero)
                {
                    PortLog.Write("TextureUpload: MonoGame internals or SDL_GL_GetProcAddress not found, using Texture2D.SetData");
                    return false;
                }
                var proc = (delegate* unmanaged[Cdecl]<byte*, IntPtr>)getProc;
                IntPtr Resolve(string fn)
                {
                    IntPtr ansi = Marshal.StringToHGlobalAnsi(fn);
                    try { return proc((byte*)ansi); }
                    finally { Marshal.FreeHGlobal(ansi); }
                }
                IntPtr getInteger = Resolve("glGetIntegerv");
                IntPtr bind = Resolve("glBindTexture");
                IntPtr pixelStore = Resolve("glPixelStorei");
                IntPtr subImage = Resolve("glTexSubImage2D");
                if (getInteger == IntPtr.Zero || bind == IntPtr.Zero || pixelStore == IntPtr.Zero || subImage == IntPtr.Zero)
                {
                    PortLog.Write("TextureUpload: GL entry points not found, using Texture2D.SetData");
                    return false;
                }
                glGetIntegerv = (delegate* unmanaged[Stdcall]<int, int*, void>)getInteger;
                glBindTexture = (delegate* unmanaged[Stdcall]<int, int, void>)bind;
                glPixelStorei = (delegate* unmanaged[Stdcall]<int, int, void>)pixelStore;
                glTexSubImage2D = (delegate* unmanaged[Stdcall]<int, int, int, int, int, int, int, int, void*, void>)subImage;
                available = true;
            }
            catch (Exception e)
            {
                PortLog.Write("TextureUpload: init failed, using Texture2D.SetData", e);
            }
            return available;
        }
    }
}
