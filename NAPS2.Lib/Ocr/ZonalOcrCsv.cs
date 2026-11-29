using System.Collections.Concurrent;
using System.Text;

namespace NAPS2.Ocr;

/// <summary>
/// Helpers for exporting zonal OCR results to CSV.
/// </summary>
public static class ZonalOcrCsv
{
    // One lock per CSV file (case-insensitive, as on Windows) so the desktop auto-save and the hot
    // folder can't append to the same file at the same moment within this process.
    private static readonly ConcurrentDictionary<string, object> FileLocks = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Appends one row per result to a CSV log file. A new file gets a header from the fields in
    /// these results. An existing file keeps its header, and each value goes under the column with
    /// the same field name; fields the file has no column for are left out.
    /// </summary>
    public static void AppendRows(string csvPath, IEnumerable<ZonalOcrResult> results, string savedFilePath = "")
    {
        var resultList = results.ToList();
        if (resultList.Count == 0)
        {
            return;
        }
        var fileLock = FileLocks.GetOrAdd(Path.GetFullPath(csvPath), _ => new object());
        lock (fileLock)
        {
            var existingFields = ReadExistingFieldNames(csvPath);
            var fieldNames = existingFields ?? resultList
                .SelectMany(r => r.Fields.Select(f => f.Name))
                .Distinct()
                .ToList();
            using var writer = new StreamWriter(csvPath, append: true, Encoding.UTF8);
            if (existingFields == null)
            {
                writer.WriteLine(ToCsvLine(FixedColumns.Concat(fieldNames)));
            }
            foreach (var result in resultList)
            {
                var cells = new List<string>
                {
                    result.Timestamp.ToString("yyyy-MM-dd HH:mm:ss"),
                    savedFilePath,
                    result.PageNumber.ToString(),
                    result.TemplateName
                };
                cells.AddRange(fieldNames.Select(name =>
                    result.Fields.FirstOrDefault(f => f.Name == name)?.Value ?? ""));
                writer.WriteLine(ToCsvLine(cells));
            }
        }
    }

    private static readonly string[] FixedColumns = { "Timestamp", "File", "Page", "Template" };

    /// <summary>
    /// Returns the field columns from an existing file's header, or null if the file is missing,
    /// empty, or wasn't written by this class.
    /// </summary>
    private static List<string>? ReadExistingFieldNames(string csvPath)
    {
        if (!File.Exists(csvPath) || new FileInfo(csvPath).Length == 0)
        {
            return null;
        }
        string? header;
        using (var reader = new StreamReader(csvPath, Encoding.UTF8))
        {
            header = reader.ReadLine();
        }
        if (header == null)
        {
            return null;
        }
        var columns = ParseCsvLine(header);
        if (columns.Count < FixedColumns.Length || !columns.Take(FixedColumns.Length).SequenceEqual(FixedColumns))
        {
            return null;
        }
        return columns.Skip(FixedColumns.Length).ToList();
    }

    // Reads one line written by ToCsvLine (quoted cells, "" for a quote). Headers never contain
    // line breaks, so a single line is enough.
    private static List<string> ParseCsvLine(string line)
    {
        var cells = new List<string>();
        var sb = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else sb.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { cells.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(c);
        }
        cells.Add(sb.ToString());
        return cells;
    }

    public static string ToCsvLine(IEnumerable<string> cells)
    {
        return string.Join(",", cells.Select(EscapeCsvCell));
    }

    private static string EscapeCsvCell(string cell)
    {
        // A cell starting with one of these can run as a formula when the file is opened in Excel
        // or another spreadsheet (CSV injection). A leading ' makes the spreadsheet show it as text.
        if (cell.Length > 0 && "=+-@\t\r".Contains(cell[0]))
        {
            cell = "'" + cell;
        }
        if (cell.Contains('"') || cell.Contains(',') || cell.Contains('\n') || cell.Contains('\r'))
        {
            return "\"" + cell.Replace("\"", "\"\"") + "\"";
        }
        return cell;
    }
}
