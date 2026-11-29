using NAPS2.ImportExport;
using Xunit;

namespace NAPS2.Lib.Tests.ImportExport;

public class GroupFileNamesTests
{
    [Fact]
    public void OrdinaryNamesGetPdfExtension()
    {
        var names = ExportController.GetGroupFileNames(new[] { "Invoice 1", "Letter" }, out var error);

        Assert.Null(error);
        Assert.Equal(new[] { "Invoice 1.pdf", "Letter.pdf" }, names);
    }

    [Fact]
    public void UnsafeNamesStayInsideTheChosenFolder()
    {
        var names = ExportController.GetGroupFileNames(new[] { @"..\..\Windows\evil", @"C:\Temp\x", "CON" },
            out var error);

        Assert.Null(error);
        Assert.Equal(new[] { "_.._Windows_evil.pdf", "C__Temp_x.pdf", "_CON.pdf" }, names);
        var folder = Path.Combine(Path.GetTempPath(), "chosen");
        Assert.All(names, name => Assert.Equal(folder, Path.GetDirectoryName(Path.Combine(folder, name))));
    }

    [Fact]
    public void PlaceholderSyntaxInNameIsNotExpanded()
    {
        var names = ExportController.GetGroupFileNames(new[] { "Bill $(n) $(YYYY)" }, out _);

        Assert.Equal(new[] { "Bill _(n) _(YYYY).pdf" }, names);
    }

    [Fact]
    public void BlankNameUsesDocument()
    {
        var names = ExportController.GetGroupFileNames(new[] { "  " }, out var error);

        Assert.Null(error);
        Assert.Equal(new[] { "Document.pdf" }, names);
    }

    [Fact]
    public void DuplicateNamesReturnAnErrorThatNamesTheFile()
    {
        var names = ExportController.GetGroupFileNames(new[] { "Invoice", "invoice" }, out var error);

        Assert.Null(names);
        Assert.NotNull(error);
        Assert.Contains("Invoice.pdf", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void NamesThatOnlyCollideAfterCleanupAreDuplicatesToo()
    {
        var names = ExportController.GetGroupFileNames(new[] { "a/b", "a:b" }, out var error);

        Assert.Null(names);
        Assert.Contains("a_b.pdf", error);
    }
}
