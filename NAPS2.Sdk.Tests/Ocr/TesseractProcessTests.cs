using System.Threading;
using NAPS2.Ocr;
using Xunit;
using Xunit.Abstractions;

namespace NAPS2.Sdk.Tests.Ocr;

/// <summary>
/// Runs TesseractOcrEngine against a small shell script standing in for tesseract, so the way the
/// process is started and read can be checked without the real OCR program.
/// </summary>
public class TesseractProcessTests : ContextualTests
{
    private const string MinimalHocr =
        "<html><body><div class='ocr_page' title='bbox 0 0 100 100'></div></body></html>";

    public TesseractProcessTests(ITestOutputHelper testOutputHelper) : base(testOutputHelper)
    {
    }

    private string WriteFakeTesseract(string body)
    {
        var path = Path.Combine(FolderPath, "fake-tesseract.sh");
        File.WriteAllText(path, "#!/bin/sh\n" + body + "\n");
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return path;
    }

    [PlatformFact(exclude: PlatformFlags.Windows)]
    public async Task LanguageCodeIsPassedAsASingleArgument()
    {
        var argsFile = Path.Combine(FolderPath, "args.txt");
        var exe = WriteFakeTesseract(
            $"for a in \"$@\"; do printf '%s\\n' \"$a\" >> '{argsFile}'; done\n" +
            $"printf \"%s\" \"{MinimalHocr}\" > \"$2.hocr\"");
        var engine = TesseractOcrEngine.Custom(exe);
        var image = Path.Combine(FolderPath, "in.png");
        File.WriteAllBytes(image, ImageResources.dog);

        var result = await engine.ProcessImage(ScanningContext, image,
            new OcrParams("eng -c foo=1", OcrMode.Fast, 10), CancellationToken.None);

        Assert.NotNull(result);
        var args = File.ReadAllLines(argsFile);
        var langIndex = Array.IndexOf(args, "-l");
        Assert.True(langIndex >= 0, string.Join(" | ", args));
        Assert.Equal("eng -c foo=1", args[langIndex + 1]);
        Assert.DoesNotContain("foo=1", args.Where((_, i) => i != langIndex + 1));
    }

    [Theory]
    [InlineData("eng", "eng")]
    [InlineData("eng -c foo=1", "\"eng -c foo=1\"")]
    [InlineData(@"C:\My Scans\in.png", "\"C:\\My Scans\\in.png\"")]
    [InlineData(@"C:\dir\", @"C:\dir\")]
    [InlineData(@"C:\my dir\", "\"C:\\my dir\\\\\"")]
    [InlineData("a\"b", "\"a\\\"b\"")]
    [InlineData("", "\"\"")]
    public void QuoteWindowsArgument_MakesExactlyOneArgument(string arg, string expected)
    {
        Assert.Equal(expected, TesseractOcrEngine.QuoteWindowsArgument(arg));
    }

    [PlatformFact(exclude: PlatformFlags.Windows)]
    public async Task LotsOfOutputDoesNotHangTheProcess()
    {
        // Writes about 1 MB to stderr and stdout before producing its result. If nobody reads the
        // pipes, the script blocks once the OS pipe buffer (usually 64 KB) fills and never exits.
        var exe = WriteFakeTesseract(
            "i=0; while [ $i -lt 2000 ]; do " +
            "echo 'warning: aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa' >&2; " +
            "echo 'info: bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb'; " +
            "i=$((i+1)); done\n" +
            $"printf \"%s\" \"{MinimalHocr}\" > \"$2.hocr\"");
        var engine = TesseractOcrEngine.Custom(exe);
        var image = Path.Combine(FolderPath, "in.png");
        File.WriteAllBytes(image, ImageResources.dog);

        var result = await engine.ProcessImage(ScanningContext, image,
            new OcrParams("eng", OcrMode.Fast, 10), CancellationToken.None);

        Assert.NotNull(result);
    }
}
