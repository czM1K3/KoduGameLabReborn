// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace Boku.Platform
{
    /// <summary>
    /// PORT: the SDL2 calls MonoGame DesktopGL does not expose, resolved from MonoGame's own SDL2 handle
    /// (the internal <c>Sdl.NativeLibrary</c> field). A plain <c>DllImport("SDL2")</c> only finds SDL2.dll on
    /// Windows; on Linux/macOS MonoGame loads libSDL2-2.0.so.0 / libSDL2-2.0.0.dylib by its own loader, and
    /// using the same handle also guarantees the calls reach the SDL instance that owns the window.
    /// Every call returns a neutral value when SDL or the export is missing; nothing here throws.
    /// </summary>
    public static unsafe class SdlNative
    {
        static bool resolved;
        static IntPtr lib;

        /// <summary>MonoGame's SDL2 library handle, or zero. Reading the field runs MonoGame's loader if needed.</summary>
        public static IntPtr Library
        {
            get
            {
                if (!resolved)
                {
                    resolved = true;
                    try
                    {
                        Type sdl = typeof(Microsoft.Xna.Framework.Game).Assembly.GetType("Sdl");
                        FieldInfo libField = sdl == null ? null : sdl.GetField("NativeLibrary", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                        lib = libField == null ? IntPtr.Zero : (IntPtr)libField.GetValue(null);
                    }
                    catch (Exception e)
                    {
                        lib = IntPtr.Zero;
                        PortLog.Write("SdlNative: MonoGame's SDL2 handle", e);
                    }
                    if (lib == IntPtr.Zero)
                    {
                        PortLog.Write("SdlNative: MonoGame's SDL2 handle not found");
                    }
                }
                return lib;
            }
        }

        /// <summary>The address of an SDL2 export, or zero.</summary>
        public static IntPtr GetExport(string name)
        {
            IntPtr handle = Library;
            IntPtr fn;
            if (handle == IntPtr.Zero || !NativeLibrary.TryGetExport(handle, name, out fn))
            {
                return IntPtr.Zero;
            }
            return fn;
        }

        static IntPtr pGetWindowFlags, pRestoreWindow, pMaximizeWindow, pFree;
        static IntPtr pSetClipboardText, pGetClipboardText, pHasClipboardText, pShowSimpleMessageBox;

        static IntPtr Get(ref IntPtr slot, string name)
        {
            if (slot == IntPtr.Zero)
            {
                slot = GetExport(name);
            }
            return slot;
        }

        #region Window

        const uint SDL_WINDOW_MAXIMIZED = 0x00000080;

        public static bool IsMaximized(IntPtr window)
        {
            IntPtr fn = Get(ref pGetWindowFlags, "SDL_GetWindowFlags");
            if (fn == IntPtr.Zero) { return false; }
            return (((delegate* unmanaged[Cdecl]<IntPtr, uint>)fn)(window) & SDL_WINDOW_MAXIMIZED) != 0;
        }

        /// <summary>Restore, then maximize (a window still flagged maximized ignores a plain maximize).</summary>
        public static void Maximize(IntPtr window)
        {
            IntPtr restore = Get(ref pRestoreWindow, "SDL_RestoreWindow");
            IntPtr maximize = Get(ref pMaximizeWindow, "SDL_MaximizeWindow");
            if (restore == IntPtr.Zero || maximize == IntPtr.Zero) { return; }
            ((delegate* unmanaged[Cdecl]<IntPtr, void>)restore)(window);
            ((delegate* unmanaged[Cdecl]<IntPtr, void>)maximize)(window);
        }

        #endregion

        #region Clipboard

        /// <summary>False if SDL can't be reached (the caller then keeps its own copy).</summary>
        public static bool ClipboardAvailable
        {
            get
            {
                return Get(ref pSetClipboardText, "SDL_SetClipboardText") != IntPtr.Zero
                    && Get(ref pGetClipboardText, "SDL_GetClipboardText") != IntPtr.Zero
                    && Get(ref pHasClipboardText, "SDL_HasClipboardText") != IntPtr.Zero
                    && Get(ref pFree, "SDL_free") != IntPtr.Zero;
            }
        }

        public static bool HasClipboardText()
        {
            IntPtr fn = Get(ref pHasClipboardText, "SDL_HasClipboardText");
            return fn != IntPtr.Zero && ((delegate* unmanaged[Cdecl]<int>)fn)() != 0;
        }

        /// <summary>The clipboard text, or null on failure (SDL returns "" for an empty clipboard).</summary>
        public static string GetClipboardText()
        {
            IntPtr fn = Get(ref pGetClipboardText, "SDL_GetClipboardText");
            IntPtr free = Get(ref pFree, "SDL_free");
            if (fn == IntPtr.Zero || free == IntPtr.Zero) { return null; }
            IntPtr text = ((delegate* unmanaged[Cdecl]<IntPtr>)fn)();
            if (text == IntPtr.Zero) { return null; }
            try { return Marshal.PtrToStringUTF8(text); }
            finally { ((delegate* unmanaged[Cdecl]<IntPtr, void>)free)(text); }
        }

        /// <summary>True on success.</summary>
        public static bool SetClipboardText(string text)
        {
            IntPtr fn = Get(ref pSetClipboardText, "SDL_SetClipboardText");
            if (fn == IntPtr.Zero) { return false; }
            fixed (byte* p = Utf8(text))
            {
                return ((delegate* unmanaged[Cdecl]<byte*, int>)fn)(p) == 0;
            }
        }

        #endregion

        #region Hints

        static IntPtr pSetHint, pSetEnv;

        /// <summary>SDL_SetHint at normal priority: an environment variable of the same name still wins. Call before SDL_Init.</summary>
        public static bool SetHint(string name, string value)
        {
            IntPtr fn = Get(ref pSetHint, "SDL_SetHint");
            if (fn == IntPtr.Zero) { return false; }
            fixed (byte* n = Utf8(name))
            fixed (byte* v = Utf8(value))
            {
                return ((delegate* unmanaged[Cdecl]<byte*, byte*, int>)fn)(n, v) != 0;
            }
        }

        /// <summary>
        /// SDL_setenv (the C runtime's setenv). Needed for the settings SDL2 reads with getenv only: .NET's
        /// Environment.SetEnvironmentVariable does not reach the native environment off Windows.
        /// </summary>
        public static bool SetEnv(string name, string value, bool overwrite)
        {
            IntPtr fn = Get(ref pSetEnv, "SDL_setenv");
            if (fn == IntPtr.Zero) { return false; }
            fixed (byte* n = Utf8(name))
            fixed (byte* v = Utf8(value))
            {
                return ((delegate* unmanaged[Cdecl]<byte*, byte*, int, int>)fn)(n, v, overwrite ? 1 : 0) == 0;
            }
        }

        static IntPtr pGetCurrentVideoDriver, pGetMouseState;

        /// <summary>SDL_GetMouseState: the position relative to the window with mouse focus. False if SDL can't be reached.</summary>
        public static bool GetMouseState(out int x, out int y)
        {
            x = y = 0;
            IntPtr fn = Get(ref pGetMouseState, "SDL_GetMouseState");
            if (fn == IntPtr.Zero) { return false; }
            int mx, my;
            ((delegate* unmanaged[Cdecl]<int*, int*, uint>)fn)(&mx, &my);
            x = mx;
            y = my;
            return true;
        }

        /// <summary>"wayland", "x11", "windows", "cocoa", ... or null.</summary>
        public static string CurrentVideoDriver()
        {
            IntPtr fn = Get(ref pGetCurrentVideoDriver, "SDL_GetCurrentVideoDriver");
            if (fn == IntPtr.Zero) { return null; }
            IntPtr name = ((delegate* unmanaged[Cdecl]<IntPtr>)fn)();
            return name == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(name);
        }

        #endregion

        #region Message box

        public const uint SDL_MESSAGEBOX_ERROR = 0x10;
        public const uint SDL_MESSAGEBOX_WARNING = 0x20;
        public const uint SDL_MESSAGEBOX_INFORMATION = 0x40;

        /// <summary>Modal message box (works before SDL_Init). True if it was shown.</summary>
        public static bool ShowSimpleMessageBox(uint flags, string title, string message, IntPtr window)
        {
            IntPtr fn = Get(ref pShowSimpleMessageBox, "SDL_ShowSimpleMessageBox");
            if (fn == IntPtr.Zero) { return false; }
            fixed (byte* t = Utf8(title))
            fixed (byte* m = Utf8(message))
            {
                return ((delegate* unmanaged[Cdecl]<uint, byte*, byte*, IntPtr, int>)fn)(flags, t, m, window) == 0;
            }
        }

        #endregion

        /// <summary>Zero-terminated UTF-8.</summary>
        static byte[] Utf8(string s)
        {
            s = s ?? string.Empty;
            byte[] bytes = new byte[Encoding.UTF8.GetByteCount(s) + 1];
            Encoding.UTF8.GetBytes(s, 0, s.Length, bytes, 0);
            return bytes;
        }
    }
}
