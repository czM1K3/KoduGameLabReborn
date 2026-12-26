using System;
using System.IO;
using Boku.Platform;
using Boku.Platform.Windows;
using Xunit;

namespace Kodu.Tests
{
    public class PlatformPathTests
    {
        [WindowsFact]
        public void LeavesPathsUnchangedOnWindows()
        {
            const string path = @"Content\Xml/MiXed.Xml";

            Assert.False(PlatformPath.NeedsFixup);
            Assert.Equal(path, PlatformPath.Native(path));
            Assert.Equal(path, PlatformPath.Resolve(path));
        }

        [UnixFact]
        public void ResolvesBackslashesAndCasing()
        {
            using var dir = new TempDir();
            string file = dir.Write("Content/Xml/Settings.xml", "x");

            Assert.Equal(file, PlatformPath.Resolve(dir.Path + @"\content\XML\settings.XML"));
        }

        [UnixFact]
        public void KeepsMissingComponentsAsGiven()
        {
            using var dir = new TempDir();
            dir.Write("Saves/a.txt", "x");

            Assert.Equal(dir.Path + "/Saves/New/File.Xml", PlatformPath.Resolve(dir.Path + @"\saves\New\File.Xml"));
        }

        [UnixFact]
        public void SplitsFileNamesOnBackslash()
        {
            Assert.Equal("b.xml", PlatformPath.GetFileName(@"a\b.xml"));
            Assert.Equal("b", PlatformPath.GetFileNameWithoutExtension(@"a\b.xml"));
        }

        [Fact]
        public void GetFilesMatchesPatternIgnoringCase()
        {
            using var dir = new TempDir();
            dir.Write("World.KODU2", "x");
            dir.Write("notes.txt", "x");

            string found = Assert.Single(PlatformPath.GetFiles(dir.Path, "*.kodu2"));
            Assert.Equal("World.KODU2", Path.GetFileName(found));
        }
    }

    public class UserFoldersTests
    {
        // Existing players' worlds live here.
        [WindowsFact]
        public void WindowsFolderMatchesTheOriginal()
        {
            string documents = Environment.GetFolderPath(Environment.SpecialFolder.Personal);

            Assert.Equal(Path.Combine(documents, @"SavedGames\Boku\Player1"), UserFolders.Default);
        }
    }

    public class WindowsFileDialogTests
    {
        [Fact]
        public void ConvertsWinFormsFilter()
        {
            Assert.Equal("Kodu\0*.Kodu2\0All\0*.*\0\0", WindowsFileDialogs.ToNativeFilter("Kodu|*.Kodu2|All|*.*"));
            Assert.Equal("*.txt\0*.txt\0\0", WindowsFileDialogs.ToNativeFilter("*.txt"));
            Assert.Equal("All files (*.*)\0*.*\0\0", WindowsFileDialogs.ToNativeFilter(null));
        }

        [Fact]
        public void ParsesSingleSelection()
        {
            Assert.Equal(new[] { "a.Kodu2" }, WindowsFileDialogs.ParseResult("a.Kodu2\0\0junk"));
            Assert.Empty(WindowsFileDialogs.ParseResult("\0\0"));
        }

        [Fact]
        public void ParsesMultiSelection()
        {
            string[] files = WindowsFileDialogs.ParseResult("dir\0one.Kodu2\0two.Kodu2\0\0");

            Assert.Equal(new[] { Path.Combine("dir", "one.Kodu2"), Path.Combine("dir", "two.Kodu2") }, files);
        }
    }

    public class UnixFileDialogTests
    {
        [Fact]
        public void ParsesFilterWithAndWithoutDescription()
        {
            var filters = UnixFileDialogs.ParseFilter("Worlds | *.Kodu2; *.zip|*.txt");

            Assert.Equal(2, filters.Count);
            Assert.Equal("Worlds", filters[0].Name);
            Assert.Equal(new[] { "*.Kodu2", "*.zip" }, filters[0].Patterns);
            Assert.Equal(new[] { "*.txt" }, filters[1].Patterns);
            Assert.Empty(UnixFileDialogs.ParseFilter(""));
        }

        [Fact]
        public void BuildsCaseInsensitiveGlob()
        {
            Assert.Equal("*.[kK][oO][dD][uU]2", UnixFileDialogs.CaseInsensitiveGlob("*.Kodu2"));
        }

        [Theory]
        [InlineData("*.Kodu2", "Kodu2")]
        [InlineData("*.*", null)]
        [InlineData("*", null)]
        [InlineData("name.txt", null)]
        public void ExtractsPlainExtensions(string pattern, string expected)
        {
            Assert.Equal(expected, UnixFileDialogs.Extension(pattern));
        }
    }

    public class XdgPortalTests
    {
        [Theory]
        [InlineData("file:///home/a/My%20World%2C%20by%20%C4%8C%23%25.Kodu2", "/home/a/My World, by \u010c#%.Kodu2")]
        [InlineData("file://host/tmp/a.Kodu2", "/tmp/a.Kodu2")]
        [InlineData("https://example.com/a", null)]
        [InlineData(null, null)]
        public void ReadsPathFromUri(string uri, string expected)
        {
            Assert.Equal(expected, XdgPortal.PathFromUri(uri));
        }

        [Theory]
        [InlineData("/run/user/1000/doc/1a2b3c/World.Kodu2", "1a2b3c")]
        [InlineData("/run/flatpak/doc/1a2b3c/World.Kodu2", "1a2b3c")]
        [InlineData("/run/user/1000/doc/1a2b3c/folder/World.Kodu2", null)]
        [InlineData("/run/user/1000/World.Kodu2", null)]
        [InlineData("/home/a/doc/b/World.Kodu2", null)]
        [InlineData(null, null)]
        public void FindsDocumentId(string path, string expected)
        {
            Assert.Equal(expected, XdgPortal.DocumentId(path));
        }

        [Fact]
        public void BuildsRequestPath()
        {
            Assert.Equal("/org/freedesktop/portal/desktop/request/1_42/tok", XdgPortal.RequestPath(":1.42", "tok"));
        }
    }
}
