using System.Text.RegularExpressions;
using NAPS2.ImportExport;

namespace NAPS2.Ocr;

/// <summary>
/// Substitutes content-based tokens in file name patterns. Supports both "$(FieldName)" and legacy
/// "{FieldName}" syntax. Field names come from zonal OCR zone templates.
/// </summary>
public static class ContentPlaceholders
{
    /// <summary>
    /// Names reserved by NAPS2's original date/time and auto-number placeholders. Zone field
    /// names may match these names, but must never override the built-in behavior.
    /// </summary>
    public static readonly HashSet<string> ReservedTokenNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "YYYY", "YY", "MM", "DD", "hh", "mm", "ss", "n", "nn", "nnn", "nnnn"
    };

    /// <summary>
    /// The value used when a referenced content field has no usable value.
    /// </summary>
    public const string FallbackValue = "Unknown";

    // Cap individual substituted values so filenames stay a reasonable length
    private const int MaxValueLength = 60;

    /// <summary>
    /// Replaces "$(FieldName)" and "{FieldName}" tokens with sanitized field values. Fields with
    /// empty values are substituted with the fallback value.
    /// </summary>
    public static string SubstituteFieldTokens(string pattern, IEnumerable<ZonalOcrField> fields)
    {
        foreach (var field in fields)
        {
            if (string.IsNullOrWhiteSpace(field.Name) || ReservedTokenNames.Contains(field.Name))
            {
                continue;
            }
            string value = SanitizeValue(field.Value);
            pattern = ReplaceToken(pattern, field.Name, value);
        }
        return pattern;
    }

    /// <summary>
    /// Replaces any remaining tokens with the given names by the fallback value, so unresolved
    /// content tokens never leak into saved file names.
    /// </summary>
    public static string SubstituteFallbacks(string pattern, IEnumerable<string> tokenNames)
    {
        foreach (var name in tokenNames)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }
            pattern = ReplaceToken(pattern, name, FallbackValue);
        }
        return pattern;
    }

    /// <summary>
    /// Whether the pattern references any of the given token names (in either syntax).
    /// </summary>
    public static bool ContainsAnyToken(string pattern, IEnumerable<string> tokenNames)
    {
        return tokenNames.Any(name => TokenRegex(name).IsMatch(pattern));
    }

    private static string ReplaceToken(string pattern, string name, string value)
    {
        return TokenRegex(name).Replace(pattern, value.Replace("$", "$$"));
    }

    private static Regex TokenRegex(string name)
    {
        string escaped = Regex.Escape(name);
        return new Regex($@"\$\({escaped}\)|\{{{escaped}\}}", RegexOptions.IgnoreCase);
    }

    /// <summary>
    /// Makes a raw extracted value safe for use in a file name, using the shared FileNameSafety
    /// rules (no path separators, no reserved device names), then caps the length so several
    /// tokens still fit in one filename.
    /// </summary>
    public static string SanitizeValue(string? value)
    {
        // '$' is legal in a Windows filename, but NAPS2's regular filename placeholder expansion
        // runs after content tokens. Replace it first so an OCR value such as "$(n)" cannot become
        // an auto-numbering placeholder.
        var result = FileNameSafety.MakeSafe(value?.Replace('$', '_'), FallbackValue);
        if (result.Length > MaxValueLength)
        {
            result = FileNameSafety.MakeSafe(result.Substring(0, MaxValueLength), FallbackValue);
        }
        return result;
    }
}
