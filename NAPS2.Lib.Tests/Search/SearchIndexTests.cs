using NAPS2.Search;
using NAPS2.Sdk.Tests;
using Xunit;

namespace NAPS2.Lib.Tests.Search;

public class SearchIndexTests : ContextualTests
{
    private string NewDbPath() => Path.Combine(FolderPath, Path.GetRandomFileName() + ".db");

    [Fact]
    public void IndexAndSearch()
    {
        using var index = new SearchIndex(NewDbPath());
        index.IndexDocument("/docs/invoice.pdf", ["Invoice number 4562 from Acme Corp", "Payment terms net 30"]);
        index.IndexDocument("/docs/letter.pdf", ["Dear Sir, regarding your account"]);

        var results = index.Search("invoice 4562");
        Assert.Single(results);
        Assert.Equal("/docs/invoice.pdf", results[0].Path);
        Assert.Equal(1, results[0].Page);
        Assert.Contains("4562", results[0].Snippet);

        // Prefix matching
        Assert.Single(index.Search("acm"));
        // Second page
        var page2 = index.Search("payment terms");
        Assert.Single(page2);
        Assert.Equal(2, page2[0].Page);
        // No match
        Assert.Empty(index.Search("nonexistentterm"));
    }

    [Fact]
    public void ReindexReplacesOldText()
    {
        using var index = new SearchIndex(NewDbPath());
        index.IndexDocument("/docs/a.pdf", ["old contents here"]);
        index.IndexDocument("/docs/a.pdf", ["new contents here"]);

        Assert.Empty(index.Search("old"));
        Assert.Single(index.Search("new"));
        Assert.Equal(1, index.DocumentCount);
    }

    [Fact]
    public void DeleteDocument()
    {
        using var index = new SearchIndex(NewDbPath());
        index.IndexDocument("/docs/a.pdf", ["some text"]);
        index.DeleteDocument("/docs/a.pdf");

        Assert.Empty(index.Search("some"));
        Assert.Equal(0, index.DocumentCount);
        Assert.Empty(index.GetAllDocumentPaths());
    }

    [Fact]
    public void MalformedQueryIsSafe()
    {
        using var index = new SearchIndex(NewDbPath());
        index.IndexDocument("/docs/a.pdf", ["some text"]);

        // FTS5 syntax characters shouldn't cause errors
        Assert.Empty(index.Search("\"unbalanced AND (OR NOT"));
        Assert.Empty(index.Search("   "));
        Assert.Single(index.Search("\"some\" text*"));
    }

    [Fact]
    public void BlankPagesAreSkipped()
    {
        using var index = new SearchIndex(NewDbPath());
        index.IndexDocument("/docs/a.pdf", ["", "text on page two", "   "]);

        var results = index.Search("text");
        Assert.Single(results);
        Assert.Equal(2, results[0].Page);
    }

    [Fact]
    public void WorksWhenTheFolderNameContainsASemicolon()
    {
        var folder = Directory.CreateDirectory(Path.Combine(FolderPath, "Scans; 2026")).FullName;
        using var index = new SearchIndex(Path.Combine(folder, "search-index.db"));

        index.IndexDocument("/docs/a.pdf", ["hello world"]);

        Assert.Single(index.Search("hello"));
    }

    [Fact]
    public void WaitsForAnotherWriterInsteadOfFailing()
    {
        var dbPath = NewDbPath();
        using (var setup = new SearchIndex(dbPath))
        {
            setup.IndexDocument("/docs/first.pdf", ["first"]);
        }
        // Another connection (e.g. a second NAPS2 window) holds the write lock for a moment
        using var other = new Microsoft.Data.Sqlite.SqliteConnection(
            new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = dbPath }.ToString());
        other.Open();
        using (var begin = other.CreateCommand())
        {
            begin.CommandText = "BEGIN IMMEDIATE";
            begin.ExecuteNonQuery();
        }
        var release = Task.Run(async () =>
        {
            await Task.Delay(700);
            using var commit = other.CreateCommand();
            commit.CommandText = "COMMIT";
            commit.ExecuteNonQuery();
        });

        using var index = new SearchIndex(dbPath);
        index.IndexDocument("/docs/second.pdf", ["second"]);
        release.Wait();

        Assert.Single(index.Search("second"));
    }

    [Fact]
    public void IndexFolderSkipsSubfoldersItCantRead()
    {
        if (OperatingSystem.IsWindows()) return; // permissions are set with chmod below
        var root = Directory.CreateDirectory(Path.Combine(FolderPath, "root")).FullName;
        var locked = Directory.CreateDirectory(Path.Combine(root, "locked")).FullName;
        File.WriteAllText(Path.Combine(locked, "hidden.pdf"), "not really a pdf");
        File.WriteAllText(Path.Combine(root, "visible.pdf"), "not really a pdf");
        File.SetUnixFileMode(locked, UnixFileMode.None);
        try
        {
            var service = new SearchIndexService(NewDbPath());

            var (indexed, skipped) = service.IndexFolder(root);

            // visible.pdf is found (and skipped, since it isn't a real PDF); locked/ doesn't crash the scan
            Assert.Equal(0, indexed);
            Assert.Equal(1, skipped);
        }
        finally
        {
            File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }
}
