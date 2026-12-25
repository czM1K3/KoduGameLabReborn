// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Boku.Platform.Windows
{
    /// <summary>Win32 implementations of the platform interfaces.</summary>
    static class WindowsPlatform
    {
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
        public static bool MouseButtonsSwapped() { return GetSystemMetrics(23 /* SM_SWAPBUTTON */) != 0; }

        /// <summary>Touch points the digitizer supports, 0 without a touch screen (SM_MAXIMUMTOUCHES).</summary>
        public static int MaxTouchPoints() { return GetSystemMetrics(95 /* SM_MAXIMUMTOUCHES */); }

        public static void Register()
        {
            PlatformServices.Dialogs = new WindowsDialogs();
            PlatformServices.Clipboard = new WindowsClipboard();
            PlatformServices.MachineIdentity = new WindowsMachineIdentity();
        }
    }

    class WindowsDialogs : IPlatformDialogs
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "MessageBoxW")]
        static extern int MessageBox(IntPtr hWnd, string text, string caption, uint type);

        public void ShowMessage(string text, string caption, MessageIcon icon)
        {
            uint type = 0; // MB_OK
            switch (icon)
            {
                case MessageIcon.Information: type |= 0x40; break;
                case MessageIcon.Warning: type |= 0x30; break;
                case MessageIcon.Error: type |= 0x10; break;
            }
            MessageBox(IntPtr.Zero, text, caption, type);
        }

        // PORT (Phase 5): comdlg32 pickers, see WindowsFileDialogs.
        public string[] ShowOpenFilesDialog(string title, string filter, string initialDirectory)
        {
            return WindowsFileDialogs.Open(title, filter, initialDirectory);
        }

        public string ShowSaveFileDialog(string title, string filter, string initialDirectory, string defaultFileName)
        {
            return WindowsFileDialogs.Save(title, filter, initialDirectory, defaultFileName);
        }

        public PrintResult PrintTextFile(string path, out string error)
        {
            return WindowsPrinting.PrintTextFile(path, out error);
        }
    }

    class WindowsClipboard : IPlatformClipboard
    {
        const uint CF_UNICODETEXT = 13;
        const uint GMEM_MOVEABLE = 0x0002;

        [DllImport("user32.dll")] static extern bool OpenClipboard(IntPtr hWndNewOwner);
        [DllImport("user32.dll")] static extern bool CloseClipboard();
        [DllImport("user32.dll")] static extern bool EmptyClipboard();
        [DllImport("user32.dll")] static extern bool IsClipboardFormatAvailable(uint format);
        [DllImport("user32.dll")] static extern IntPtr GetClipboardData(uint format);
        [DllImport("user32.dll")] static extern IntPtr SetClipboardData(uint format, IntPtr hMem);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr hMem);
        [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr hMem);

        public bool ContainsText()
        {
            return IsClipboardFormatAvailable(CF_UNICODETEXT);
        }

        public string GetText()
        {
            if (!OpenClipboard(IntPtr.Zero)) return string.Empty;
            try
            {
                IntPtr h = GetClipboardData(CF_UNICODETEXT);
                if (h == IntPtr.Zero) return string.Empty;
                IntPtr p = GlobalLock(h);
                if (p == IntPtr.Zero) return string.Empty;
                try { return Marshal.PtrToStringUni(p) ?? string.Empty; }
                finally { GlobalUnlock(h); }
            }
            finally { CloseClipboard(); }
        }

        public void SetText(string text)
        {
            text = text ?? string.Empty;
            if (!OpenClipboard(IntPtr.Zero)) return;
            try
            {
                EmptyClipboard();
                int bytes = (text.Length + 1) * 2;
                IntPtr h = GlobalAlloc(GMEM_MOVEABLE, (UIntPtr)bytes);
                if (h == IntPtr.Zero) return;
                IntPtr p = GlobalLock(h);
                Marshal.Copy((text + "\0").ToCharArray(), 0, p, text.Length + 1);
                GlobalUnlock(h);
                SetClipboardData(CF_UNICODETEXT, h);
            }
            finally { CloseClipboard(); }
        }
    }
}
