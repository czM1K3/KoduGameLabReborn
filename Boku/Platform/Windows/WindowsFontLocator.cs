// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Versioning;

using Microsoft.Win32;

namespace Boku.Platform.Windows
{
    /// <summary>
    /// PORT (D3): font family → file through the registry's installed-font list. Only used when the FontStashSharp
    /// rasterizer is forced on Windows (KODU_TEXT_RASTERIZER=fontstash) to test the Linux/macOS text path here.
    /// </summary>
    [SupportedOSPlatform("windows")]
    static class WindowsFontLocator
    {
        const string FontsKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts";

        // "calibri bold" → full path. Built once.
        static Dictionary<string, string> fonts;

        public static string Find(string family, bool bold, bool italic)
        {
            if (fonts == null)
            {
                fonts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                Read(Registry.CurrentUser);
                Read(Registry.LocalMachine);
            }

            string style = bold && italic ? " Bold Italic" : bold ? " Bold" : italic ? " Italic" : "";
            string path;
            if (fonts.TryGetValue(family + style, out path) || fonts.TryGetValue(family, out path))
            {
                return path;
            }
            return null;
        }

        static void Read(RegistryKey root)
        {
            string fontDir = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            using (RegistryKey key = root.OpenSubKey(FontsKey))
            {
                if (key == null)
                {
                    return;
                }
                foreach (string valueName in key.GetValueNames())
                {
                    string file = key.GetValue(valueName) as string;
                    if (string.IsNullOrEmpty(file))
                    {
                        continue;
                    }
                    string path = Path.IsPathRooted(file) ? file : Path.Combine(fontDir, file);

                    // "Calibri Bold (TrueType)", "Microsoft JhengHei & Microsoft JhengHei UI (TrueType)"
                    string names = valueName;
                    int paren = names.LastIndexOf(" (", StringComparison.Ordinal);
                    if (paren > 0)
                    {
                        names = names.Substring(0, paren);
                    }
                    foreach (string name in names.Split(new[] { " & " }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        string n = name.Trim();
                        if (!fonts.ContainsKey(n))
                        {
                            fonts[n] = path;
                        }
                        // "Segoe UI Regular" style entries also answer to the bare family name.
                        if (n.EndsWith(" Regular", StringComparison.OrdinalIgnoreCase))
                        {
                            string bare = n.Substring(0, n.Length - " Regular".Length);
                            if (!fonts.ContainsKey(bare))
                            {
                                fonts[bare] = path;
                            }
                        }
                    }
                }
            }
        }
    }
}
