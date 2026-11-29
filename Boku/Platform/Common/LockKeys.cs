// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

using System;
using Microsoft.Xna.Framework.Input;

namespace Boku.Platform
{
    /// <summary>
    /// PORT (Linux): Caps Lock / Num Lock state. The original read Console.CapsLock/NumberLock, which only
    /// work on Windows (PlatformNotSupportedException elsewhere: crash on the first typed letter).
    /// Windows keeps the Console calls; other platforms use SDL's key modifier state through MonoGame.
    /// </summary>
    public static class LockKeys
    {
        public static bool CapsLock
        {
            get { return OperatingSystem.IsWindows() ? Console.CapsLock : Keyboard.GetState().CapsLock; }
        }

        public static bool NumLock
        {
            get { return OperatingSystem.IsWindows() ? Console.NumberLock : Keyboard.GetState().NumLock; }
        }
    }
}
