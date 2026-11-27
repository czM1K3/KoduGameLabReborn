// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

// PORT: the original TouchHook project (WinForms + Win32 WM_TOUCH hooks) is dropped. These are empty
// stand-ins so UnityTouchEmulation keeps compiling. They never raise events, so touch is reported as unavailable.
// Phase 5: replace with MonoGame TouchPanel.
using System;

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

        public event EventHandler<TouchEventArgs> TouchDown { add { } remove { } }
        public event EventHandler<TouchEventArgs> TouchMove { add { } remove { } }
        public event EventHandler<TouchEventArgs> TouchUp { add { } remove { } }

        public WM_TouchHook(IntPtr windowHandle, HookType hookType) { }
        public void InstallHook() { }
        public bool IsTouchAvailable() { return false; }
        public int GetMaxTouches() { return 0; }
    }
}
