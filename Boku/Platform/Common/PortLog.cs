// Copyright (c) Microsoft Corporation.
// Licensed under the MIT license.

using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace Boku.Platform
{
    /// <summary>
    /// PORT: simple file logger (Log.txt in the user folder). Startup, content loads, shader errors,
    /// unhandled exceptions. Never throws.
    /// </summary>
    public static class PortLog
    {
        static readonly object sync = new object();
        static string path;

        public static string FilePath
        {
            get
            {
                if (path == null)
                {
                    string dir = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.Personal),
                        "SavedGames", "Boku", "Player1");
                    path = Path.Combine(dir, "Log.txt");
                }
                return path;
            }
        }

        /// <summary>Truncate the log at the start of a run.</summary>
        public static void NewRun()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllText(FilePath, "Kodu Game Lab Reborn - " + DateTime.Now.ToString("u") + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }

        public static void Write(string message)
        {
            Debug.WriteLine(message);
            try
            {
                lock (sync)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                    File.AppendAllText(FilePath, DateTime.Now.ToString("HH:mm:ss.fff") + " " + message + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch { }
        }

        public static void Write(string context, Exception e)
        {
            Write(context + ": " + e);
        }
    }
}
