// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

using System;
using System.Diagnostics;

namespace Boku.Platform
{
    /// <summary>
    /// PORT: the window/host facade that replaces MainForm + XNAControl.
    /// Everything the game used to ask the WinForms window about goes through here.
    /// </summary>
    public interface IHostWindow
    {
        string Title { get; set; }
        bool IsFocused { get; }
        int ClientWidth { get; }
        int ClientHeight { get; }
        /// <summary>Window position on the desktop.</summary>
        Microsoft.Xna.Framework.Point Location { get; }
        bool TopMost { get; set; }
        bool IsFullScreen { get; }
        void ToggleFullScreen();
        void RequestExit();
    }

    /// <summary>
    /// Service locator for the OS-specific implementations. Windows implementations are registered
    /// by Platform/Windows; other OSes get the null/log implementations below until ported.
    /// </summary>
    public static class PlatformServices
    {
        public static IPlatformDialogs Dialogs = new NullPlatformDialogs();
        public static IPlatformClipboard Clipboard = new NullPlatformClipboard();

        /// <summary>PORT (R9): null until a platform registers one; Storage4 then uses a <see cref="FileMachineIdentity"/>.</summary>
        public static IMachineIdentity MachineIdentity = null;

        /// <summary>PORT: replaces SystemInformation.MouseButtonsSwapped.</summary>
        public static bool MouseButtonsSwapped
        {
            get { return OperatingSystem.IsWindows() && Windows.WindowsPlatform.MouseButtonsSwapped(); }
        }

        /// <summary>
        /// PORT: touch points the touch screen supports, 0 if there is none or the OS can't tell. SDL only
        /// learns about a touch device on its first touch, so this asks the OS instead (Windows only for now).
        /// </summary>
        public static int MaxTouchPoints
        {
            get { return OperatingSystem.IsWindows() ? Windows.WindowsPlatform.MaxTouchPoints() : 0; }
        }

        public static void Init()
        {
            if (OperatingSystem.IsWindows())
            {
                Windows.WindowsPlatform.Register();
            }
        }
    }

    class NullPlatformDialogs : IPlatformDialogs
    {
        public void ShowMessage(string text, string caption, MessageIcon icon)
        {
            Debug.WriteLine("[" + caption + "] " + text);
        }
        public string[] ShowOpenFilesDialog(string title, string filter, string initialDirectory) { return null; }
        public string ShowSaveFileDialog(string title, string filter, string initialDirectory, string defaultFileName) { return null; }
    }

    class NullPlatformClipboard : IPlatformClipboard
    {
        string text = string.Empty;
        public bool ContainsText() { return text.Length > 0; }
        public string GetText() { return text; }
        public void SetText(string t) { text = t ?? string.Empty; }
    }
}
