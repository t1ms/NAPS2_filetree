using NAPS2.ImportExport;
using Xunit;

namespace NAPS2.Lib.Tests.ImportExport;

public class FileNameSafetyTests
{
    [Theory]
    [InlineData("Invoice 42")]
    [InlineData("ACME Ltd - 2026-08-03")]
    [InlineData("Document 1")]
    public void Validate_AcceptsOrdinaryNames(string name)
    {
        Assert.True(FileNameSafety.Validate(name, out var error));
        Assert.Null(error);
    }

    [Theory]
    [InlineData(@"..\..\Windows\evil")]
    [InlineData("../escape")]
    [InlineData(@"C:\Users\x\doc")]
    [InlineData("a/b")]
    [InlineData("time 10:30")]
    [InlineData("what?")]
    [InlineData("star*")]
    [InlineData("quote\"")]
    [InlineData("<angle>")]
    [InlineData("pipe|")]
    public void Validate_RejectsPathAndInvalidCharacters(string name)
    {
        Assert.False(FileNameSafety.Validate(name, out var error));
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Theory]
    [InlineData("CON")]
    [InlineData("con")]
    [InlineData("NUL")]
    [InlineData("PRN")]
    [InlineData("AUX")]
    [InlineData("COM1")]
    [InlineData("LPT9")]
    [InlineData("nul.txt")]
    [InlineData("CON ")]
    public void Validate_RejectsWindowsReservedNames(string name)
    {
        Assert.False(FileNameSafety.Validate(name, out var error));
        Assert.Contains("reserved", error, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("...")]
    [InlineData("   ")]
    [InlineData("")]
    public void Validate_RejectsEmptyOrDotOnlyNames(string name)
    {
        Assert.False(FileNameSafety.Validate(name, out var error));
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void Validate_RejectsOverlongNames()
    {
        Assert.False(FileNameSafety.Validate(new string('a', FileNameSafety.MaxLength + 1), out var error));
        Assert.Contains(FileNameSafety.MaxLength.ToString(), error);
        Assert.True(FileNameSafety.Validate(new string('a', FileNameSafety.MaxLength), out _));
    }

    [Theory]
    [InlineData(@"..\..\Windows\evil", "_.._Windows_evil")]
    [InlineData("12/34: 56", "12_34_ 56")]
    [InlineData("CON", "_CON")]
    [InlineData("nul.txt", "_nul.txt")]
    [InlineData("COM3", "_COM3")]
    [InlineData("COM10", "COM10")]
    [InlineData("  spaced   out  ", "spaced out")]
    [InlineData("trailing dots...", "trailing dots")]
    public void MakeSafe_ProducesSafeName(string input, string expected)
    {
        Assert.Equal(expected, FileNameSafety.MakeSafe(input));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("..")]
    [InlineData("\t\n")]
    public void MakeSafe_UsesFallbackWhenNothingUsableRemains(string input)
    {
        Assert.Equal("Unknown", FileNameSafety.MakeSafe(input));
        Assert.Equal("Document", FileNameSafety.MakeSafe(input, "Document"));
    }

    [Fact]
    public void MakeSafe_CapsLength()
    {
        var result = FileNameSafety.MakeSafe(new string('a', 500));
        Assert.Equal(FileNameSafety.MaxLength, result.Length);
    }

    [Fact]
    public void MakeSafe_OutputAlwaysPassesValidate()
    {
        foreach (var input in new[] { @"..\x", "CON", "a:b", "...", "LPT1.pdf", new string('z', 400), "ok" })
        {
            Assert.True(FileNameSafety.Validate(FileNameSafety.MakeSafe(input), out var error), $"{input}: {error}");
        }
    }
}
