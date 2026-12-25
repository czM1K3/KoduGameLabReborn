using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using BokuShared;
using Xunit;

namespace Kodu.Tests
{
    public class CompressionTests
    {
        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(100_000)]   // larger than the 4096 byte read buffer
        public void RoundTrips(int length)
        {
            byte[] data = new byte[length];
            new Random(1).NextBytes(data);

            Assert.Equal(data, Compression.Decompress(Compression.Compress(data)));
        }

        [Fact]
        public void DetectsGZipHeader()
        {
            Assert.True(Compression.IsCompressedData(Compression.Compress(new byte[] { 1, 2, 3 })));
            Assert.False(Compression.IsCompressedData(Encoding.ASCII.GetBytes("<?xml")));
            Assert.False(Compression.IsCompressedData(new byte[] { 31 }));
        }
    }

    public class CmdLineTests
    {
        [Fact]
        public void ParsesFlagsAndValuesIgnoringCase()
        {
            var cmd = new CmdLine(new[] { "/Width", "1024", "-Effects", "/NoCrash", "/Height", "768" });

            Assert.Equal(1024, cmd.GetInt("width", 0));
            Assert.Equal(768, cmd.GetInt("HEIGHT", 0));
            Assert.True(cmd.GetBool("effects", false));
            Assert.True(cmd.Exists("nocrash"));
            Assert.False(cmd.Exists("missing"));
        }

        [Fact]
        public void FallsBackToDefaults()
        {
            var cmd = new CmdLine(new[] { "/Width", "wide" });

            Assert.Equal(5, cmd.GetInt("Width", 5));
            Assert.Equal("x", cmd.GetString("Missing", "x"));
            Assert.False(cmd.GetBool("Missing", false));
        }

        [Theory]
        [InlineData("0", false)]
        [InlineData("1", true)]
        [InlineData("FALSE", false)]
        [InlineData("True", true)]
        public void ReadsBooleans(string value, bool expected)
        {
            Assert.Equal(expected, new CmdLine(new[] { "/f", value }).GetBool("f", !expected));
        }
    }

    public class AuthTests
    {
        [Theory]
        [InlineData(null, false)]
        [InlineData("123", false)]
        [InlineData("12a4", false)]
        [InlineData("0000", false)]
        [InlineData("1234", false)]
        [InlineData("9753", false)]
        [InlineData("1243", true)]
        public void RejectsTrivialPins(string pin, bool valid)
        {
            Assert.Equal(valid, Auth.IsPinValid(pin));
        }

        // Saved worlds carry this hash: MD5 of the lower-cased name + PIN as UTF-16LE, in hex.
        [Fact]
        public void IdHashIsMd5OfLowerCasedUtf16()
        {
            string expected = Convert.ToHexString(MD5.HashData(Encoding.Unicode.GetBytes("alice1243"))).ToLowerInvariant();

            Assert.Equal(expected, Auth.CreateIdHash("Alice", "1243"));
        }

        [Fact]
        public void RecoversPinFromIdHashAndChecksum()
        {
            Assert.Equal("1243", Auth.ExtractPin(Auth.CreateIdHash("Alice", "1243"), "Alice"));
            string checksum = Auth.CreateChecksumHash("Alice", "1243", "2026-12-25");
            Assert.Equal("1243", Auth.ExtractPin(checksum, "Alice", "2026-12-25"));
        }
    }
}
