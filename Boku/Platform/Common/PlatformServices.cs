// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

using System;
using System.Diagnostics;
using Microsoft.Xna.Framework.Input;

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
        public static IPlatformDialogs Dialogs = new PortablePlatformDialogs();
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

        /// <summary>
        /// PORT (D6, §7 item 4): the default user folder (saved worlds, options, logs).
        /// Windows: Documents\SavedGames\Boku\Player1, unchanged, so existing worlds are found.
        /// Linux: $XDG_DATA_HOME/Kodu (default ~/.local/share/Kodu). macOS: ~/Library/Application Support/Kodu.
        /// </summary>
        public static string DefaultUserFolder
        {
            get
            {
                if (defaultUserFolder == null)
                {
                    if (OperatingSystem.IsWindows())
                    {
                        defaultUserFolder = System.IO.Path.Combine(
                            Environment.GetFolderPath(Environment.SpecialFolder.Personal), @"SavedGames\Boku\Player1");
                    }
                    else if (OperatingSystem.IsMacOS())
                    {
                        defaultUserFolder = System.IO.Path.Combine(
                            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", "Kodu");
                    }
                    else
                    {
                        string dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
                        if (string.IsNullOrEmpty(dataHome) || !System.IO.Path.IsPathRooted(dataHome))
                        {
                            dataHome = System.IO.Path.Combine(
                                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
                        }
                        defaultUserFolder = System.IO.Path.Combine(dataHome, "Kodu");
                    }
                }
                return defaultUserFolder;
            }
        }
        static string defaultUserFolder;

        /// <summary>
        /// PORT (D3, §7 item 1): SysFont's text rasterizer. Windows: GDI+ (the original look). Elsewhere, or with
        /// the environment variable KODU_TEXT_RASTERIZER=fontstash: FontStashSharp.
        /// </summary>
        public static ISystemFontRasterizer CreateTextRasterizer()
        {
            bool forceFontStash = string.Equals(Environment.GetEnvironmentVariable("KODU_TEXT_RASTERIZER"), "fontstash", StringComparison.OrdinalIgnoreCase);
            if (OperatingSystem.IsWindows() && !forceFontStash)
            {
                PortLog.Write("Text rasterizer: GDI+");
                return new Windows.GdiTextRasterizer();
            }
            PortLog.Write("Text rasterizer: FontStashSharp");
            return new FontStashTextRasterizer();
        }

        /// <summary>
        /// PORT: opens a web link in the default browser. The original called Process.Start(url), which on .NET 5+
        /// no longer goes through the shell (UseShellExecute defaults to false) and throws on every OS.
        /// With UseShellExecute .NET uses the Windows shell, xdg-open on Linux and open on macOS.
        /// </summary>
        public static void OpenUrl(string url)
        {
            try
            {
                using (Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })) { }
            }
            catch (Exception e)
            {
                PortLog.Write("OpenUrl " + url, e);
            }
        }

        /// <summary>
        /// PORT (Linux): true when the game runs under gamescope (Valve's micro-compositor: Steam Deck game mode,
        /// or nested with `gamescope -- ...`). gamescope sets GAMESCOPE_WAYLAND_DISPLAY for its clients, and its
        /// session sets XDG_CURRENT_DESKTOP=gamescope.
        /// </summary>
        public static bool IsRunningInGamescope
        {
            get
            {
                if (!OperatingSystem.IsLinux())
                    return false;
                if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GAMESCOPE_WAYLAND_DISPLAY")))
                    return true;
                string desktop = Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP");
                return desktop != null && desktop.IndexOf("gamescope", StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }

        /// <summary>
        /// PORT (Linux): run as a native Wayland client when there is a Wayland session. SDL2 (what MonoGame
        /// DesktopGL uses) prefers X11 whenever DISPLAY is set, so under a Wayland compositor it went through
        /// XWayland. "wayland,x11" keeps X11 as the fallback (no Wayland libraries, compositor refuses).
        /// SDL_VIDEODRIVER in the environment still overrides this (e.g. SDL_VIDEODRIVER=x11).
        /// The Wayland app_id defaults to the executable name ("dotnet" when started as `dotnet Boku.dll`),
        /// so it is set to "kodu" unless SDL_VIDEO_WAYLAND_WMCLASS is already set. Must run before SDL_Init
        /// (the KoduGame constructor).
        /// </summary>
        public static void PrepareSdlVideo()
        {
            if (!OperatingSystem.IsLinux())
                return;
            string session = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY");
            string driver = Environment.GetEnvironmentVariable("SDL_VIDEODRIVER");
            if (!string.IsNullOrEmpty(driver))
            {
                PortLog.Write("SDL video driver from SDL_VIDEODRIVER: " + driver);
            }
            else if (!string.IsNullOrEmpty(session))
            {
                bool ok = SdlNative.SetHint("SDL_VIDEODRIVER", "wayland,x11");
                PortLog.Write("Wayland session: SDL video driver hint wayland,x11" + (ok ? "" : " (failed)"));
            }
            SdlNative.SetEnv("SDL_VIDEO_WAYLAND_WMCLASS", "kodu", false);
        }

        static int waylandVideo = -1;   // -1 = not known yet (SDL not initialized), 0 = no, 1 = yes

        /// <summary>True once SDL runs with its Wayland video driver.</summary>
        public static bool IsWaylandVideo
        {
            get
            {
                if (waylandVideo < 0)
                {
                    string driver = SdlNative.CurrentVideoDriver();
                    if (driver == null)
                        return false;   // before SDL_Init: ask again later
                    waylandVideo = driver == "wayland" ? 1 : 0;
                }
                return waylandVideo == 1;
            }
        }

        /// <summary>
        /// PORT (Wayland): Mouse.GetState() with a correct position. MonoGame (Mouse.SDL.cs) computes the
        /// position as SDL_GetGlobalMouseState minus the window position. Wayland has neither: SDL2 returns
        /// the window-relative position as the "global" one, and reports the window position as the origin
        /// of the display the window is on. On any display not at (0,0) the mouse was shifted by that origin
        /// (off screen for Kodu, so every click was dropped). Under Wayland the position comes from
        /// SDL_GetMouseState (window-relative) instead; buttons and wheel stay MonoGame's.
        /// </summary>
        public static MouseState GetMouseState()
        {
            MouseState state = Mouse.GetState();
            int x, y;
            if (!IsWaylandVideo || !SdlNative.GetMouseState(out x, out y))
                return state;
            return new MouseState(x, y, state.ScrollWheelValue, state.LeftButton, state.MiddleButton, state.RightButton,
                state.XButton1, state.XButton2, state.HorizontalScrollWheelValue);
        }

        public static void Init()
        {
            if (OperatingSystem.IsWindows())
            {
                Windows.WindowsPlatform.Register();
            }
        }
    }

    /// <summary>
    /// PORT (§7 item 7): non-Windows message boxes through SDL_ShowSimpleMessageBox (logged too).
    /// File pickers through zenity/kdialog (Linux) or osascript (macOS), see UnixFileDialogs (§7 item 8).
    /// </summary>
    class PortablePlatformDialogs : IPlatformDialogs
    {
        public void ShowMessage(string text, string caption, MessageIcon icon)
        {
            Debug.WriteLine("[" + caption + "] " + text);
            PortLog.Write("Message box [" + caption + "] " + text);

            uint flags = icon == MessageIcon.Error ? SdlNative.SDL_MESSAGEBOX_ERROR
                : icon == MessageIcon.Warning ? SdlNative.SDL_MESSAGEBOX_WARNING
                : SdlNative.SDL_MESSAGEBOX_INFORMATION;
            try
            {
                // PORT: Game.Window throws once the game is disposed (crash report after a failed start); show it unparented then.
                IntPtr window = IntPtr.Zero;
                try { if (KoduGame.Instance != null) window = KoduGame.Instance.Window.Handle; } catch (Exception) { }
                SdlNative.ShowSimpleMessageBox(flags, caption, text, window);
            }
            catch (Exception e)
            {
                PortLog.Write("SDL_ShowSimpleMessageBox", e);
            }
        }
        public string[] ShowOpenFilesDialog(string title, string filter, string initialDirectory) { return UnixFileDialogs.Open(title, filter, initialDirectory); }
        public string ShowSaveFileDialog(string title, string filter, string initialDirectory, string defaultFileName) { return UnixFileDialogs.Save(title, filter, initialDirectory, defaultFileName); }
    }

    /// <summary>
    /// PORT (§7 item 6): non-Windows clipboard through SDL. Keeps an in-process copy for when SDL is not
    /// reachable or its video subsystem is not up yet (SDL's clipboard needs it).
    /// </summary>
    class NullPlatformClipboard : IPlatformClipboard
    {
        string text = string.Empty;

        public bool ContainsText()
        {
            try
            {
                if (SdlNative.ClipboardAvailable && SdlNative.HasClipboardText()) { return true; }
            }
            catch (Exception e) { PortLog.Write("SDL clipboard", e); }
            return text.Length > 0;
        }

        public string GetText()
        {
            try
            {
                if (SdlNative.ClipboardAvailable && SdlNative.HasClipboardText())
                {
                    string s = SdlNative.GetClipboardText();
                    if (s != null) { return s; }
                }
            }
            catch (Exception e) { PortLog.Write("SDL clipboard", e); }
            return text;
        }

        public void SetText(string t)
        {
            text = t ?? string.Empty;
            try
            {
                if (SdlNative.ClipboardAvailable)
                {
                    SdlNative.SetClipboardText(text);
                }
            }
            catch (Exception e) { PortLog.Write("SDL clipboard", e); }
        }
    }
}
