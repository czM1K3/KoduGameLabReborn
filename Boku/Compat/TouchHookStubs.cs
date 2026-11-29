// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

// PORT (Phase 5): the original TouchHook project (WinForms + Win32 WM_TOUCH hooks) is dropped. This keeps the
// event-shaped API that UnityTouchEmulation (Common.Input) was written against; the events are raised from
// Poll(), once per frame. Positions are window client coordinates.
// PORT (Phase 6): the events used to come from MonoGame's TouchPanel, which DesktopGL never fills (no touch
// support in MonoGame 3.8.6.1 DesktopGL), so the game never switched to touch mode. They now come from SDL's
// finger events (Boku.Platform.SdlTouch).
using System;
using System.Collections.Generic;
using Boku.Platform;

namespace TouchHook
{
    public enum HookType { WH_GETMESSAGE = 3, WH_CALLWNDPROC = 4 }

    public class TouchEventArgs : EventArgs
    {
        public bool IsPrimaryContact { get { return false; } }
        public int x;
        public int y;
        public int id;
        public int mask;
        public int flags;
        public int time;
        public int contactX;
        public int contactY;
    }

    public class WM_TouchHook
    {
        public static bool DisableNativePressAndHoldGesture = false;

        public event EventHandler<TouchEventArgs> TouchDown;
        public event EventHandler<TouchEventArgs> TouchMove;
        public event EventHandler<TouchEventArgs> TouchUp;

        readonly List<SdlTouch.Contact> contacts = new List<SdlTouch.Contact>();
        readonly List<SdlTouch.Contact> deferred = new List<SdlTouch.Contact>();
        readonly HashSet<int> downThisFrame = new HashSet<int>();

        public WM_TouchHook(IntPtr windowHandle, HookType hookType) { }

        public void InstallHook()
        {
            SdlTouch.Start();
        }

        public bool IsTouchAvailable()
        {
            return SdlTouch.Available && PlatformServices.MaxTouchPoints > 0;
        }

        public int GetMaxTouches()
        {
            return PlatformServices.MaxTouchPoints;
        }

        /// <summary>Raises Down/Move/Up for the finger events SDL reported since the last call. Call once per frame.</summary>
        public void Poll()
        {
            contacts.Clear();
            contacts.AddRange(deferred);
            deferred.Clear();
            SdlTouch.Drain(contacts);
            if (contacts.Count == 0)
            {
                return;
            }

            // A quick tap can deliver Down and Up in the same frame; the game would then never see the finger
            // as touching. Hold such an Up (and anything after it) back to the next frame.
            downThisFrame.Clear();
            for (int i = 0; i < contacts.Count; ++i)
            {
                SdlTouch.Contact c = contacts[i];
                if (c.Phase == SdlTouch.Phase.Down)
                {
                    downThisFrame.Add(c.Id);
                }
                else if (c.Phase == SdlTouch.Phase.Up && downThisFrame.Contains(c.Id))
                {
                    deferred.AddRange(contacts.GetRange(i, contacts.Count - i));
                    contacts.RemoveRange(i, contacts.Count - i);
                    break;
                }
            }

            KoduGame host = KoduGame.Instance;
            int width = host != null ? host.ClientWidth : 0;
            int height = host != null ? host.ClientHeight : 0;

            foreach (SdlTouch.Contact c in contacts)
            {
                TouchEventArgs e = new TouchEventArgs();
                e.id = c.Id;
                e.x = (int)(c.X * width);
                e.y = (int)(c.Y * height);
                e.time = Environment.TickCount;

                switch (c.Phase)
                {
                    case SdlTouch.Phase.Down: Raise(TouchDown, e); break;
                    case SdlTouch.Phase.Move: Raise(TouchMove, e); break;
                    case SdlTouch.Phase.Up: Raise(TouchUp, e); break;
                }
            }
        }

        void Raise(EventHandler<TouchEventArgs> handler, TouchEventArgs e)
        {
            if (handler != null) { handler(this, e); }
        }
    }
}
