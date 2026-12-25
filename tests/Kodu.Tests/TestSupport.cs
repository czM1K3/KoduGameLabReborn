using System;
using System.IO;
using Xunit;

namespace Kodu.Tests
{
    sealed class WindowsFactAttribute : FactAttribute
    {
        public WindowsFactAttribute() { if (!OperatingSystem.IsWindows()) Skip = "Windows only"; }
    }

    sealed class UnixFactAttribute : FactAttribute
    {
        public UnixFactAttribute() { if (OperatingSystem.IsWindows()) Skip = "Linux/macOS only"; }
    }

    /// <summary>A fresh directory under the system temp folder, deleted afterwards.</summary>
    sealed class TempDir : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("kodu-tests-").FullName;

        public string Write(string name, byte[] data)
        {
            string file = System.IO.Path.Combine(Path, name);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file));
            File.WriteAllBytes(file, data);
            return file;
        }

        public string Write(string name, string text) { return Write(name, System.Text.Encoding.UTF8.GetBytes(text)); }

        public void Dispose() { Directory.Delete(Path, true); }
    }

    static class Repo
    {
        public static string Root
        {
            get
            {
                for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
                    if (File.Exists(Path.Combine(d.FullName, "KoduGameLabReborn.slnx")))
                        return d.FullName;
                throw new InvalidOperationException("Repository root not found above " + AppContext.BaseDirectory);
            }
        }
    }
}
