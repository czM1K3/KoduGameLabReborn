// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

using System;
using System.IO;

using Boku.Platform;

namespace Boku.Common
{
    // PORT: the part of the game's Storage4 that BokuSettings.cs (linked from Boku) needs. The original
    // BokuPreBoot linked the whole Storage4; the port's one pulls in MonoGame and the rest of the game.
    // Same rules as the game: user space = the default user folder (the game reads its settings before it
    // applies the UserFolder override), title space = the exe folder, user space first.

    [Flags]
    public enum StorageSource
    {
        TitleSpace = 1 << 0,
        UserSpace = 1 << 1,
        All = TitleSpace | UserSpace
    }

    public static class Storage4
    {
        public static string UserLocation
        {
            get { return UserFolders.Default; }
        }

        public static string TitleLocation
        {
            get { return AppContext.BaseDirectory.TrimEnd('\\', '/'); }
        }

        public static bool FileExists(string filePath, StorageSource sources)
        {
            return Find(filePath, sources) != null;
        }

        public static Stream OpenRead(string filePath, StorageSource sources)
        {
            string fullPath = Find(filePath, sources);
            return fullPath == null ? null : File.OpenRead(fullPath);
        }

        /// <summary>Opens a file in user space for writing, replacing any old one. Unlike the game's, this throws on failure.</summary>
        public static Stream OpenWrite(string filePath)
        {
            string fullPath = FullPath(UserLocation, filePath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
            return new FileStream(fullPath, FileMode.Create, FileAccess.Write);
        }

        /// <summary>Full path of the user space file the settings are saved to.</summary>
        public static string UserPath(string filePath)
        {
            return FullPath(UserLocation, filePath);
        }

        static string Find(string filePath, StorageSource sources)
        {
            if ((sources & StorageSource.UserSpace) != 0)
            {
                string fullPath = FullPath(UserLocation, filePath);
                if (File.Exists(fullPath))
                    return fullPath;
            }
            if ((sources & StorageSource.TitleSpace) != 0)
            {
                string fullPath = FullPath(TitleLocation, filePath);
                if (File.Exists(fullPath))
                    return fullPath;
            }
            return null;
        }

        static string FullPath(string root, string relativePath)
        {
            return PlatformPath.Resolve(PlatformPath.Combine(root, relativePath));
        }
    }
}
