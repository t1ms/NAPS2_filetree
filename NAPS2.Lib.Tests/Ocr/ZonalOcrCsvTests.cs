using NAPS2.Ocr;
using Xunit;

namespace NAPS2.Lib.Tests.Ocr;

public class ZonalOcrCsvTests
{
    [Fact]
    public void AppendRows_WritesHeaderAndRows()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".csv");
        try
        {
            var results = new List<ZonalOcrResult>
            {
                new()
                {
                    PageNumber = 1,
                    TemplateName = "Invoices",
                    Fields = new List<ZonalOcrField>
                    {
                        new("Invoice Number", "INV-1"),
                        new("Total", "1,000.00")
                    }
                }
            };
            ZonalOcrCsv.AppendRows(path, results, "/tmp/scan1.pdf");
            ZonalOcrCsv.AppendRows(path, results, "/tmp/scan2.pdf");

            var lines = File.ReadAllLines(path);
            Assert.Equal(3, lines.Length);
            Assert.StartsWith("Timestamp,File,Page,Template,Invoice Number,Total", lines[0]);
            Assert.Contains("/tmp/scan1.pdf", lines[1]);
            Assert.Contains("\"1,000.00\"", lines[1]);
            Assert.Contains("/tmp/scan2.pdf", lines[2]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ToCsvLine_EscapesQuotes()
    {
        Assert.Equal("a,\"b\"\"c\"\"\",\"d,e\"", ZonalOcrCsv.ToCsvLine(new[] { "a", "b\"c\"", "d,e" }));
    }

    private static ZonalOcrResult Result(string template, params (string Name, string Value)[] fields) => new()
    {
        PageNumber = 1,
        TemplateName = template,
        Fields = fields.Select(f => new ZonalOcrField(f.Name, f.Value)).ToList()
    };

    private static string TempCsv() => Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".csv");

    [Theory]
    [InlineData("=HYPERLINK(\"http://x\")")]
    [InlineData("+1+2")]
    [InlineData("-2+3")]
    [InlineData("@SUM(A1)")]
    [InlineData("\tTAB")]
    public void ToCsvLine_PrefixesFormulaLikeCellsSoSpreadsheetsShowThemAsText(string value)
    {
        var line = ZonalOcrCsv.ToCsvLine(new[] { value });
        var cell = line.StartsWith("\"") ? line.Substring(1) : line;
        Assert.StartsWith("'", cell);
    }

    [Fact]
    public void ToCsvLine_LeavesOrdinaryValuesAlone()
    {
        Assert.Equal("INV-1,12.50,Acme", ZonalOcrCsv.ToCsvLine(new[] { "INV-1", "12.50", "Acme" }));
    }

    [Fact]
    public void AppendRows_LinesUpNewRowsUnderTheExistingHeader()
    {
        var path = TempCsv();
        try
        {
            ZonalOcrCsv.AppendRows(path, new[] { Result("Invoices", ("Invoice Number", "INV-1"), ("Total", "10")) });
            // A different template whose fields come in a different order, plus one the file doesn't have
            ZonalOcrCsv.AppendRows(path, new[] { Result("Other", ("Total", "20"), ("Vendor", "Acme"), ("Invoice Number", "INV-2")) });

            var lines = File.ReadAllLines(path);
            Assert.Equal("Timestamp,File,Page,Template,Invoice Number,Total", lines[0]);
            var row = lines[2].Split(',');
            Assert.Equal(6, row.Length);
            Assert.Equal("INV-2", row[4]);
            Assert.Equal("20", row[5]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void AppendRows_ConcurrentWritersDontFailOrLoseRows()
    {
        var path = TempCsv();
        try
        {
            var tasks = Enumerable.Range(0, 20).Select(i => Task.Run(() =>
                ZonalOcrCsv.AppendRows(path, new[] { Result("T", ("F", $"v{i}")) }))).ToArray();
            Task.WaitAll(tasks);

            var lines = File.ReadAllLines(path);
            Assert.Equal(21, lines.Length);
            Assert.Equal(1, lines.Count(l => l.StartsWith("Timestamp,")));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
