// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

// PORT (Phase 5): the original TouchHook project (WinForms + Win32 WM_TOUCH hooks) is dropped. This keeps the
// event-shaped API that UnityTouchEmulation (Common.Input) was written against, but the events now come from
// MonoGame's TouchPanel, polled once per frame via Poll(). Positions are window client coordinates.
using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework.Input.Touch;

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

        // Ids that have been reported down and not yet up.
        readonly HashSet<int> active = new HashSet<int>();

        public WM_TouchHook(IntPtr windowHandle, HookType hookType) { }
        public void InstallHook() { }

        public bool IsTouchAvailable()
        {
            try { return TouchPanel.GetCapabilities().IsConnected; }
            catch (Exception) { return false; }
        }

        public int GetMaxTouches()
        {
            try { return TouchPanel.GetCapabilities().MaximumTouchCount; }
            catch (Exception) { return 0; }
        }

        /// <summary>Reads TouchPanel and raises Down/Move/Up events. Call once per frame.</summary>
        public void Poll()
        {
            TouchCollection state;
            try { state = TouchPanel.GetState(); }
            catch (Exception) { return; }

            foreach (TouchLocation loc in state)
            {
                TouchEventArgs e = new TouchEventArgs();
                e.id = loc.Id;
                e.x = (int)loc.Position.X;
                e.y = (int)loc.Position.Y;
                e.time = Environment.TickCount;

                switch (loc.State)
                {
                    case TouchLocationState.Pressed:
                        active.Add(loc.Id);
                        Raise(TouchDown, e);
                        break;

                    case TouchLocationState.Moved:
                        if (!active.Contains(loc.Id))
                        {
                            // Missed the press (it happened between polls): synthesize it.
                            active.Add(loc.Id);
                            Raise(TouchDown, e);
                        }
                        else
                        {
                            Raise(TouchMove, e);
                        }
                        break;

                    case TouchLocationState.Released:
                        if (!active.Contains(loc.Id))
                        {
                            // Pressed and released within one frame: report both.
                            Raise(TouchDown, e);
                        }
                        active.Remove(loc.Id);
                        Raise(TouchUp, e);
                        break;
                }
            }
        }

        void Raise(EventHandler<TouchEventArgs> handler, TouchEventArgs e)
        {
            if (handler != null) { handler(this, e); }
        }
    }
}
