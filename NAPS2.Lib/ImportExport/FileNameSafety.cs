using System.Text;
using System.Text.RegularExpressions;

namespace NAPS2.ImportExport;

/// <summary>
/// One set of rules for whether a single file name (no folders) is safe to save on Windows.
/// Use Validate for names a person typed, so they can be told what to fix. Use MakeSafe for names
/// that come from OCR or other automatic sources, where nobody is there to answer a question.
/// </summary>
public static class FileNameSafety
{
    /// <summary>
    /// Longest name allowed, before any extension is added. Leaves room for a folder path and
    /// ".pdf" within the usual Windows path limit.
    /// </summary>
    public const int MaxLength = 120;

    // Fixed (Windows) set so behavior is the same on every platform the code is tested on
    private static readonly char[] InvalidChars = { '\\', '/', ':', '*', '?', '"', '<', '>', '|' };

    private static readonly Regex ReservedName =
        new(@"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\..*)?$", RegexOptions.IgnoreCase);

    /// <summary>
    /// Checks a name typed by a person. Returns false with a plain-English reason if Windows can't
    /// save a file with this name, or if the name would point outside the chosen folder.
    /// </summary>
    public static bool Validate(string? name, out string? error)
    {
        error = null;
        var trimmed = name?.Trim() ?? "";
        if (trimmed.Length == 0)
        {
            error = "Enter a document name.";
            return false;
        }
        if (trimmed.Trim('.').Length == 0)
        {
            error = "A document name can't be only dots.";
            return false;
        }
        var bad = trimmed.Where(c => InvalidChars.Contains(c) || char.IsControl(c)).Distinct().ToList();
        if (bad.Count > 0)
        {
            var shown = string.Join(" ", bad.Select(c => char.IsControl(c) ? "(control character)" : c.ToString()));
            error = $"A document name can't contain these characters: {shown}";
            return false;
        }
        if (ReservedName.IsMatch(trimmed))
        {
            error = $"\"{trimmed}\" is a name Windows has reserved for devices. Choose a different name.";
            return false;
        }
        if (trimmed.Length > MaxLength)
        {
            error = $"A document name can be at most {MaxLength} characters.";
            return false;
        }
        return true;
    }

    /// <summary>
    /// Turns any text into a name that passes Validate, without asking anyone. Bad characters
    /// become "_", whitespace is collapsed, leading/trailing dots are removed, reserved device
    /// names get a "_" prefix, and the result is capped at MaxLength. Returns the fallback if
    /// nothing usable is left.
    /// </summary>
    public static string MakeSafe(string? value, string fallback = "Unknown")
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }
        var sb = new StringBuilder(value.Length);
        foreach (char c in value)
        {
            sb.Append(InvalidChars.Contains(c) || char.IsControl(c) ? '_' : c);
        }
        var result = Regex.Replace(sb.ToString(), @"\s+", " ").Trim().Trim('.').Trim();
        if (result.Length > MaxLength)
        {
            result = result.Substring(0, MaxLength).TrimEnd().TrimEnd('.');
        }
        if (result.Length == 0)
        {
            return fallback;
        }
        if (ReservedName.IsMatch(result))
        {
            result = "_" + result;
            if (result.Length > MaxLength)
            {
                result = result.Substring(0, MaxLength);
            }
        }
        return result;
    }
}
