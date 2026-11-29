using NAPS2.Ocr;
using Xunit;

namespace NAPS2.Lib.Tests.Ocr;

public class ContentPlaceholdersTests
{
    [Fact]
    public void SubstitutesDollarParenTokens()
    {
        var fields = new List<ZonalOcrField>
        {
            new("VENDOR", "AcmeCorp"),
            new("INVOICE_NUM", "4562")
        };
        var result = ContentPlaceholders.SubstituteFieldTokens(
            @"C:\Scans\$(VENDOR)_Invoice-$(INVOICE_NUM).pdf", fields);
        Assert.Equal(@"C:\Scans\AcmeCorp_Invoice-4562.pdf", result);
    }

    [Fact]
    public void SubstitutesLegacyBraceTokens()
    {
        var fields = new List<ZonalOcrField> { new("Vendor", "Acme") };
        var result = ContentPlaceholders.SubstituteFieldTokens("{Vendor}.pdf", fields);
        Assert.Equal("Acme.pdf", result);
    }

    [Fact]
    public void TokenMatchingIsCaseInsensitive()
    {
        var fields = new List<ZonalOcrField> { new("vendor", "Acme") };
        var result = ContentPlaceholders.SubstituteFieldTokens("$(VENDOR).pdf", fields);
        Assert.Equal("Acme.pdf", result);
    }

    [Fact]
    public void SanitizesIllegalCharacters()
    {
        var fields = new List<ZonalOcrField> { new("F", "a/b\\c:d*e?f\"g<h>i|j") };
        var result = ContentPlaceholders.SubstituteFieldTokens("$(F).pdf", fields);
        Assert.Equal("a_b_c_d_e_f_g_h_i_j.pdf", result);
    }

    [Fact]
    public void EmptyValueUsesFallback()
    {
        var fields = new List<ZonalOcrField> { new("F", "   ") };
        var result = ContentPlaceholders.SubstituteFieldTokens("$(F).pdf", fields);
        Assert.Equal("Unknown.pdf", result);
    }

    [Fact]
    public void LongValueIsCapped()
    {
        var fields = new List<ZonalOcrField> { new("F", new string('x', 200)) };
        var result = ContentPlaceholders.SubstituteFieldTokens("$(F).pdf", fields);
        Assert.Equal(60 + ".pdf".Length, result.Length);
    }

    [Fact]
    public void ValueWithPlaceholderSyntaxCannotBeExpandedAgain()
    {
        var fields = new List<ZonalOcrField> { new("F", "$100 $(n)") };
        var result = ContentPlaceholders.SubstituteFieldTokens("$(F).pdf", fields);
        Assert.Equal("_100 _(n).pdf", result);
    }

    [Fact]
    public void FallbacksReplaceUnresolvedTokens()
    {
        var result = ContentPlaceholders.SubstituteFallbacks(
            "$(Vendor)_$(InvoiceNumber).pdf", new[] { "Vendor", "InvoiceNumber" });
        Assert.Equal("Unknown_Unknown.pdf", result);
    }

    [Fact]
    public void FallbacksLeaveDatePlaceholdersAlone()
    {
        var result = ContentPlaceholders.SubstituteFallbacks(
            "$(YYYY)-$(MM)-$(DD)_$(Vendor).pdf", new[] { "Vendor" });
        Assert.Equal("$(YYYY)-$(MM)-$(DD)_Unknown.pdf", result);
    }

    [Fact]
    public void ReservedZoneNameDoesNotOverrideBuiltInPlaceholder()
    {
        var fields = new List<ZonalOcrField> { new("YYYY", "not-a-year"), new("n", "not-a-number") };
        var result = ContentPlaceholders.SubstituteFieldTokens("$(YYYY)_$(n).pdf", fields);
        Assert.Equal("$(YYYY)_$(n).pdf", result);
    }

    [Fact]
    public void ContainsAnyTokenDetectsBothSyntaxes()
    {
        Assert.True(ContentPlaceholders.ContainsAnyToken("$(Vendor).pdf", new[] { "Vendor" }));
        Assert.True(ContentPlaceholders.ContainsAnyToken("{vendor}.pdf", new[] { "Vendor" }));
        Assert.False(ContentPlaceholders.ContainsAnyToken("$(YYYY).pdf", new[] { "Vendor" }));
    }

    [Theory]
    [InlineData("CON", "_CON.pdf")]
    [InlineData("nul", "_nul.pdf")]
    [InlineData("COM1", "_COM1.pdf")]
    public void ReservedWindowsNameFromOcrIsMadeSafe(string ocrText, string expected)
    {
        var fields = new List<ZonalOcrField> { new("F", ocrText) };
        var result = ContentPlaceholders.SubstituteFieldTokens("$(F).pdf", fields);
        Assert.Equal(expected, result);
    }

    [Fact]
    public void PathTraversalFromOcrStaysInsideTheFolder()
    {
        var fields = new List<ZonalOcrField> { new("F", @"..\..\Windows\System32\x") };
        var result = ContentPlaceholders.SubstituteFieldTokens(@"C:\Scans\$(F).pdf", fields);
        Assert.Equal(@"C:\Scans\_.._Windows_System32_x.pdf", result);
    }
}
