// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace Boku.Platform
{
    /// <summary>
    /// PORT (D3): finds font files for a family name the game asks for ("Calibri", "Arial", "Microsoft JhengHei", ...)
    /// for the FontStashSharp rasterizer. The first file is the face itself (or the closest substitute), the rest
    /// are fallbacks for characters it lacks (CJK, Arabic, Hebrew, ...).
    /// Linux: fontconfig (<c>fc-match</c>), which maps Calibri to Carlito and Arial to Liberation Sans when those are
    /// installed (same metrics). macOS: the system font folders. Windows (only when FontStashSharp is forced with
    /// KODU_TEXT_RASTERIZER=fontstash): the installed fonts listed in the registry.
    /// </summary>
    static class SystemFontLocator
    {
        /// <summary>Script fallbacks, asked from fontconfig by language.</summary>
        static readonly string[] fallbackLanguages = { "en", "zh-tw", "zh-cn", "ja", "ko", "ar", "he", "th", "hi", "el", "ru" };

        /// <summary>Fallback families for Windows and macOS (the first that exists wins per family).</summary>
        static readonly string[] fallbackFamilies =
        {
            "Segoe UI", "Arial", "Helvetica", "Arial Unicode MS", "Microsoft JhengHei", "Microsoft YaHei", "PingFang TC",
            "Hiragino Sans", "Yu Gothic", "Meiryo", "Malgun Gothic", "Apple SD Gothic Neo", "Nirmala UI", "Leelawadee UI",
            "Segoe UI Symbol",
        };

        public static List<string> Find(string family, bool bold, bool italic)
        {
            List<string> files = new List<string>();
            try
            {
                if (OperatingSystem.IsWindows())
                {
                    AddWindows(files, family, bold, italic);
                    foreach (string f in fallbackFamilies) { AddWindows(files, f, false, false); }
                }
                else if (OperatingSystem.IsMacOS())
                {
                    AddMac(files, family, bold, italic);
                    foreach (string f in fallbackFamilies) { AddMac(files, f, false, false); }
                }
                else
                {
                    AddFontconfig(files, family + ":weight=" + (bold ? "bold" : "regular") + ":slant=" + (italic ? "italic" : "roman"));
                    foreach (string lang in fallbackLanguages) { AddFontconfig(files, "sans-serif:lang=" + lang); }
                }

                if (files.Count == 0)
                {
                    AddAnyFont(files);
                }
            }
            catch (Exception e)
            {
                PortLog.Write("SystemFontLocator.Find " + family, e);
            }
            return files;
        }

        static void Add(List<string> files, string path)
        {
            if (!string.IsNullOrEmpty(path) && File.Exists(path) && !files.Contains(path))
            {
                files.Add(path);
            }
        }

        static void AddWindows(List<string> files, string family, bool bold, bool italic)
        {
            if (OperatingSystem.IsWindows())
            {
                Add(files, Windows.WindowsFontLocator.Find(family, bold, italic));
            }
        }

        static void AddFontconfig(List<string> files, string pattern)
        {
            try
            {
                ProcessStartInfo info = new ProcessStartInfo("fc-match", new[] { "-f", "%{file}", pattern });
                info.RedirectStandardOutput = true;
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
                using (Process p = Process.Start(info))
                {
                    string output = p.StandardOutput.ReadToEnd().Trim();
                    p.WaitForExit(5000);
                    Add(files, output);
                }
            }
            catch (Exception e)
            {
                // No fontconfig: AddAnyFont scans the usual folders.
                PortLog.Write("fc-match " + pattern + ": " + e.Message);
            }
        }

        static IEnumerable<string> FontFolders()
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (OperatingSystem.IsMacOS())
            {
                return new[] { "/System/Library/Fonts", "/System/Library/Fonts/Supplemental", "/Library/Fonts", Path.Combine(home, "Library", "Fonts") };
            }
            if (OperatingSystem.IsWindows())
            {
                return new[] { Environment.GetFolderPath(Environment.SpecialFolder.Fonts) };
            }
            return new[] { "/usr/share/fonts", "/usr/local/share/fonts", Path.Combine(home, ".local", "share", "fonts"), Path.Combine(home, ".fonts") };
        }

        /// <summary>macOS: file names are "Family.ttf", "Family Bold.ttf", "Family Bold Italic.ttf" (or .ttc/.otf).</summary>
        static void AddMac(List<string> files, string family, bool bold, bool italic)
        {
            string style = bold && italic ? " Bold Italic" : bold ? " Bold" : italic ? " Italic" : "";
            string[] names = style.Length > 0 ? new[] { family + style, family } : new[] { family };
            foreach (string name in names)
            {
                foreach (string folder in FontFolders())
                {
                    foreach (string ext in new[] { ".ttf", ".ttc", ".otf" })
                    {
                        string path = Path.Combine(folder, name + ext);
                        if (File.Exists(path))
                        {
                            Add(files, path);
                            return;
                        }
                        path = Path.Combine(folder, name.Replace(" ", "") + ext);
                        if (File.Exists(path))
                        {
                            Add(files, path);
                            return;
                        }
                    }
                }
            }
        }

        /// <summary>Last resort: a well-known sans font in the font folders, else the first font found.</summary>
        static void AddAnyFont(List<string> files)
        {
            string[] preferred = { "dejavusans.ttf", "liberationsans-regular.ttf", "notosans-regular.ttf", "arial.ttf", "helvetica.ttc", "segoeui.ttf" };
            List<string> all = new List<string>();
            foreach (string folder in FontFolders())
            {
                if (Directory.Exists(folder))
                {
                    try
                    {
                        all.AddRange(Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories)
                            .Where(f => f.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)
                                     || f.EndsWith(".ttc", StringComparison.OrdinalIgnoreCase)
                                     || f.EndsWith(".otf", StringComparison.OrdinalIgnoreCase)));
                    }
                    catch (Exception) { }
                }
            }
            foreach (string name in preferred)
            {
                Add(files, all.FirstOrDefault(f => string.Equals(Path.GetFileName(f), name, StringComparison.OrdinalIgnoreCase)));
            }
            if (files.Count == 0 && all.Count > 0)
            {
                Add(files, all[0]);
            }
        }
    }
}
