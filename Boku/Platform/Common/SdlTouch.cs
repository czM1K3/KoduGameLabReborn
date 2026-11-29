// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Boku.Platform
{
    /// <summary>
    /// PORT: touch input for DesktopGL. MonoGame 3.8.6.1 DesktopGL has no touch support: TouchPanel
    /// always reports "not connected" and SdlGamePlatform drops SDL's finger events. SDL itself does
    /// produce them (it registers the window for WM_TOUCH on Windows, and handles touch on X11/Wayland/macOS),
    /// so this adds an SDL event watch on MonoGame's own SDL2 instance and queues the finger events.
    /// The watch runs on the thread that pumps events (MonoGame's run loop), Drain() runs in the game update.
    /// </summary>
    public static class SdlTouch
    {
        public enum Phase { Down, Move, Up }

        public struct Contact
        {
            public Phase Phase;
            public int Id;
            /// <summary>0..1 across the window client area.</summary>
            public float X, Y;
        }

        const uint SDL_FINGERDOWN = 0x700;
        const uint SDL_FINGERUP = 0x701;
        const uint SDL_FINGERMOTION = 0x702;
        const long SDL_MOUSE_TOUCHID = -1;   // touches SDL synthesizes from the mouse

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate int SdlEventFilter(IntPtr userdata, IntPtr sdlEvent);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate void SdlAddEventWatch(SdlEventFilter filter, IntPtr userdata);

        // Keeps the delegate alive for as long as SDL holds the function pointer.
        static SdlEventFilter watch;
        static bool started;

        static readonly object sync = new object();
        static readonly List<Contact> pending = new List<Contact>();

        // SDL finger ids are 64-bit and arbitrary (on Windows: the WM_TOUCH contact id). Kodu wants small ints.
        static readonly Dictionary<long, int> ids = new Dictionary<long, int>();
        static int nextId = 1;

        /// <summary>True once the event watch is installed.</summary>
        public static bool Available { get { return watch != null; } }

        public static void Start()
        {
            if (started) { return; }
            started = true;

            try
            {
                // MonoGame loads SDL2 through its own loader; use the very same library handle so the watch
                // is installed on the SDL instance that owns the window.
                Type sdl = typeof(Microsoft.Xna.Framework.Game).Assembly.GetType("Sdl");
                FieldInfo field = sdl == null ? null : sdl.GetField("NativeLibrary", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                IntPtr lib = field == null ? IntPtr.Zero : (IntPtr)field.GetValue(null);
                if (lib == IntPtr.Zero)
                {
                    PortLog.Write("SdlTouch: MonoGame's SDL2 handle not found, no touch input");
                    return;
                }

                IntPtr fn;
                if (!NativeLibrary.TryGetExport(lib, "SDL_AddEventWatch", out fn))
                {
                    PortLog.Write("SdlTouch: SDL_AddEventWatch not exported, no touch input");
                    return;
                }

                SdlAddEventWatch addEventWatch = Marshal.GetDelegateForFunctionPointer<SdlAddEventWatch>(fn);
                watch = OnSdlEvent;
                addEventWatch(watch, IntPtr.Zero);
                PortLog.Write("SdlTouch: SDL finger events hooked");
            }
            catch (Exception e)
            {
                watch = null;
                PortLog.Write("SdlTouch.Start", e);
            }
        }

        // SDL_TouchFingerEvent: Uint32 type, Uint32 timestamp, Sint64 touchId, Sint64 fingerId,
        // float x, y, dx, dy, pressure, Uint32 windowID. x/y are normalized to the window.
        static int OnSdlEvent(IntPtr userdata, IntPtr ev)
        {
            try
            {
                uint type = (uint)Marshal.ReadInt32(ev, 0);
                if (type != SDL_FINGERDOWN && type != SDL_FINGERUP && type != SDL_FINGERMOTION)
                {
                    return 1;
                }

                long touchId = Marshal.ReadInt64(ev, 8);
                if (touchId == SDL_MOUSE_TOUCHID)
                {
                    return 1;
                }

                long fingerId = Marshal.ReadInt64(ev, 16);
                Contact c = new Contact();
                c.X = BitConverter.Int32BitsToSingle(Marshal.ReadInt32(ev, 24));
                c.Y = BitConverter.Int32BitsToSingle(Marshal.ReadInt32(ev, 28));
                c.Phase = type == SDL_FINGERDOWN ? Phase.Down : type == SDL_FINGERUP ? Phase.Up : Phase.Move;

                lock (sync)
                {
                    int id;
                    if (!ids.TryGetValue(fingerId, out id))
                    {
                        if (c.Phase != Phase.Down)
                        {
                            // A move/up for a finger we never saw go down (it started before the hook). Skip it.
                            return 1;
                        }
                        id = nextId++;
                        ids[fingerId] = id;
                    }
                    if (c.Phase == Phase.Up)
                    {
                        ids.Remove(fingerId);
                    }
                    c.Id = id;
                    pending.Add(c);
                }
            }
            catch (Exception)
            {
                // Never throw into native code.
            }
            return 1;
        }

        /// <summary>Moves the finger events queued since the last call into <paramref name="into"/>.</summary>
        public static void Drain(List<Contact> into)
        {
            lock (sync)
            {
                into.AddRange(pending);
                pending.Clear();
            }
        }
    }
}
