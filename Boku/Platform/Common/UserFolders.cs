// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

using System;
using System.IO;

namespace Boku.Platform
{
    /// <summary>
    /// PORT (D6, §7 item 4): the default user folder (saved worlds, options, logs, the user copy of
    /// "Content\Xml\Boku Settings.xml"). Plain BCL so BokuSettings (the settings app) links this file too.
    /// Windows: Documents\SavedGames\Boku\Player1, unchanged, so existing worlds are found.
    /// Linux: $XDG_DATA_HOME/Kodu (default ~/.local/share/Kodu). macOS: ~/Library/Application Support/Kodu.
    /// </summary>
    public static class UserFolders
    {
        static string defaultUserFolder;

        public static string Default
        {
            get
            {
                if (defaultUserFolder == null)
                {
                    if (OperatingSystem.IsWindows())
                    {
                        defaultUserFolder = Path.Combine(
                            Environment.GetFolderPath(Environment.SpecialFolder.Personal), @"SavedGames\Boku\Player1");
                    }
                    else if (OperatingSystem.IsMacOS())
                    {
                        defaultUserFolder = Path.Combine(
                            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", "Kodu");
                    }
                    else
                    {
                        string dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
                        if (string.IsNullOrEmpty(dataHome) || !Path.IsPathRooted(dataHome))
                        {
                            dataHome = Path.Combine(
                                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
                        }
                        defaultUserFolder = Path.Combine(dataHome, "Kodu");
                    }
                }
                return defaultUserFolder;
            }
        }
    }
}
