// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

using System;
using System.IO;

namespace Boku.Platform
{
    /// <summary>
    /// PORT (Linux/macOS, PORTING_NOTES §7 items 2 and 3): the game builds paths with '\' (about 1250 literals)
    /// and mixes the casing of file names, which only works on Windows. Instead of editing every literal, the
    /// file access choke points (Storage4, the ContentManager, the few direct File/Directory calls) pass their
    /// paths through here.
    /// On Windows every method returns its input unchanged (or calls the System.IO method it replaces), so the
    /// Windows build behaves exactly as before.
    /// </summary>
    public static class PlatformPath
    {
        static readonly bool windows = OperatingSystem.IsWindows();

        /// <summary>True where '\' is not a path separator and the file system may be case-sensitive.</summary>
        public static bool NeedsFixup { get { return !windows; } }

        /// <summary>'\' → '/' off Windows. Does not touch the file system.</summary>
        public static string Native(string path)
        {
            if (windows || string.IsNullOrEmpty(path))
            {
                return path;
            }
            return path.Replace('\\', '/');
        }

        /// <summary>Path.Combine on the native forms of both parts.</summary>
        public static string Combine(string a, string b)
        {
            if (windows)
            {
                return Path.Combine(a, b);
            }
            return Path.Combine(Native(a) ?? string.Empty, Native(b) ?? string.Empty);
        }

        /// <summary>
        /// The native path, with every existing component matched case-insensitively when the exact name is not
        /// there. Components that don't exist (a file about to be written) are kept as given, so this works for
        /// reads and writes alike. On Windows: the input unchanged.
        /// </summary>
        public static string Resolve(string path)
        {
            if (windows || string.IsNullOrEmpty(path))
            {
                return path;
            }

            path = Native(path);
            if (File.Exists(path) || Directory.Exists(path))
            {
                return path;
            }

            try
            {
                string root = Path.GetPathRoot(path);
                string current = string.IsNullOrEmpty(root) ? string.Empty : root;
                string[] parts = path.Substring(current.Length).Split('/', StringSplitOptions.RemoveEmptyEntries);

                for (int i = 0; i < parts.Length; i++)
                {
                    string part = parts[i];
                    string exact = current.Length == 0 ? part : Path.Combine(current, part);

                    if (part == "." || part == ".." || File.Exists(exact) || Directory.Exists(exact))
                    {
                        current = exact;
                        continue;
                    }

                    string match = FindIgnoreCase(current.Length == 0 ? "." : current, part);
                    if (match == null)
                    {
                        // Not there in any casing: keep the rest of the path as given.
                        for (; i < parts.Length; i++)
                        {
                            current = current.Length == 0 ? parts[i] : Path.Combine(current, parts[i]);
                        }
                        break;
                    }
                    current = current.Length == 0 ? match : Path.Combine(current, match);
                }
                return current;
            }
            catch
            {
                return path;
            }
        }

        static string FindIgnoreCase(string dir, string name)
        {
            if (!Directory.Exists(dir))
            {
                return null;
            }
            foreach (string entry in Directory.EnumerateFileSystemEntries(dir))
            {
                string entryName = Path.GetFileName(entry);
                if (string.Equals(entryName, name, StringComparison.OrdinalIgnoreCase))
                {
                    return entryName;
                }
            }
            return null;
        }

        /// <summary>Directory.GetFiles with the Windows behaviour (case-insensitive pattern) everywhere.</summary>
        public static string[] GetFiles(string dir, string pattern)
        {
            if (windows)
            {
                return Directory.GetFiles(dir, pattern);
            }
            EnumerationOptions options = new EnumerationOptions
            {
                MatchCasing = MatchCasing.CaseInsensitive,
                MatchType = MatchType.Win32,
                RecurseSubdirectories = false,
                IgnoreInaccessible = false,
                AttributesToSkip = 0,
            };
            return Directory.GetFiles(dir, pattern, options);
        }

        // Path helpers that also split on '\' off Windows (game code passes them paths built with '\').
        public static string GetFileName(string path) { return Path.GetFileName(Native(path)); }
        public static string GetFileNameWithoutExtension(string path) { return Path.GetFileNameWithoutExtension(Native(path)); }
        public static string GetDirectoryName(string path) { return Path.GetDirectoryName(Native(path)); }
    }
}
