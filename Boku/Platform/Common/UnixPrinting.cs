// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

// PORT: printing of the program listing off Windows, through CUPS (lpstat/lp, on both Linux and macOS). The
// printer is picked with the same desktop dialog programs as the file pickers.

using System;
using System.Collections.Generic;
using System.Linq;

namespace Boku.Platform
{
    static class UnixPrinting
    {
        public static PrintResult PrintTextFile(string path, out string error)
        {
            error = null;

            string list = UnixFileDialogs.Run("lpstat", new[] { "-e" });
            List<string> printers = (list ?? string.Empty).Split('\n').Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
            if (printers.Count == 0)
            {
                error = "no printer found (CUPS must be installed and have a printer set up)";
                return PrintResult.Failed;
            }

            // "system default destination: <name>", translated on localized systems.
            string status = UnixFileDialogs.Run("lpstat", new[] { "-d" }) ?? string.Empty;
            string defaultPrinter = status.Split(':').Last().Trim();
            if (printers.Remove(defaultPrinter))
            {
                printers.Insert(0, defaultPrinter);
            }

            if (!OperatingSystem.IsMacOS() && UnixFileDialogs.LinuxTool() == null)
            {
                error = "zenity or kdialog is needed to choose a printer";
                return PrintResult.Failed;
            }

            string printer = UnixFileDialogs.ChooseFromList("Print", "Printer", printers);
            if (printer == null)
            {
                return PrintResult.Cancelled;
            }

            if (UnixFileDialogs.Run("lp", new[] { "-d", printer, "--", path }) == null)
            {
                error = "the \"lp\" command failed for printer " + printer;
                return PrintResult.Failed;
            }
            return PrintResult.Sent;
        }
    }
}
