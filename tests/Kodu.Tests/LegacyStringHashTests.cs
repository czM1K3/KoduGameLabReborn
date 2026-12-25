using Boku.Common;
using Xunit;

namespace Kodu.Tests
{
    public class LegacyStringHashTests
    {
        // Reference values: String.GetHashCode() in 32-bit Windows PowerShell 5.1 (.NET Framework, CLR 4.0.30319).
        // The hash is part of the user's file names (OptionsData<id>.Xml, AutoSave<id>), so it must not change.
        [Theory]
        [InlineData("", 757602046)]
        [InlineData("a", -842352705)]
        [InlineData("ab", -840386625)]
        [InlineData("abc", 536991770)]
        [InlineData("abcd", 1594742810)]
        [InlineData("abcde", 398757997)]
        [InlineData("Kodu", 748899547)]
        [InlineData("00:1A:2B:3C:4D:5E", 1900574326)]
        [InlineData("001A2B3C4D5E", 1173010224)]
        [InlineData("6f9619ff-8b86-d011-b42d-00c04fc964ff", -1672683402)]
        [InlineData("\u017Elu\u0165oucky", -1961250005)]
        public void MatchesDotNetFramework4x86(string input, int expected)
        {
            Assert.Equal(expected, Storage4.LegacyStringHash(input));
        }
    }
}
