// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

using System;

using Avalonia;

namespace Boku.SettingsApp
{
    /// <summary>
    /// PORT: BokuSettings, the "Kodu Settings" tool. Replaces the WinForms BokuPreBoot. The patch check of
    /// the original's Main (start a newer exe from a Patch folder) was already dead code and is not ported.
    /// </summary>
    static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }

        // Also used by the Avalonia designer.
        public static AppBuilder BuildAvaloniaApp()
        {
            return AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .LogToTrace();
        }
    }
}
