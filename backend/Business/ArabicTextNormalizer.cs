using System.Text;
using System.Text.RegularExpressions;

namespace backend.Business;

/// <summary>
/// S6 Bilingual Arabic/English normalization utilities:
/// - Arabic letter normalization (أ/إ/آ -> ا, ة -> ه, ى -> ي, diacritics & tatweel removed)
/// - Arabic-Indic digits (٠-٩, ۰-۹) -> ASCII 0-9
/// - Course code normalization & O/0 fuzzy matching
/// - Arabic & English grade normalization
/// </summary>
public static partial class ArabicTextNormalizer
{
    public static string NormalizeDigits(string input)
    {
        if (string.IsNullOrEmpty(input)) return input;

        var sb = new StringBuilder(input.Length);
        foreach (var ch in input)
        {
            if (ch is >= '\u0660' and <= '\u0669')
                sb.Append((char)('0' + (ch - '\u0660')));
            else if (ch is >= '\u06F0' and <= '\u06F9')
                sb.Append((char)('0' + (ch - '\u06F0')));
            else
                sb.Append(ch);
        }
        return sb.ToString();
    }

    public static string NormalizeArabic(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;

        var digitsNormalized = NormalizeDigits(input);
        var sb = new StringBuilder(digitsNormalized.Length);

        foreach (var ch in digitsNormalized)
        {
            // Strip Arabic diacritics (tashkeel) and tatweel
            if ((ch >= '\u064B' && ch <= '\u065F') || ch == '\u0670' || ch == '\u0640')
                continue;

            sb.Append(ch switch
            {
                'أ' or 'إ' or 'آ' or 'ٱ' => 'ا',
                'ة' => 'ه',
                'ى' => 'ي',
                _ => ch
            });
        }

        return MultiWhitespaceRegex().Replace(sb.ToString().Trim(), " ");
    }

    public static string NormalizeCourseCode(string rawCode)
    {
        if (string.IsNullOrWhiteSpace(rawCode)) return string.Empty;
        var digits = NormalizeDigits(rawCode).Trim().ToUpperInvariant();
        return Regex.Replace(digits, @"[\s\-_]+", "");
    }

    /// <summary>
    /// Replaces letter 'O' with digit '0' in the numeric suffix of a course code (e.g., CS1O1 -> CS101).
    /// Returns whether a substitution occurred.
    /// </summary>
    public static (string Normalized, bool HadOZeroSubstitution) TryFixOZeroAmbiguity(string rawCode)
    {
        var clean = NormalizeCourseCode(rawCode);
        if (string.IsNullOrEmpty(clean)) return (clean, false);

        // Match prefix letters followed by digits/O mix (e.g. CS1O1, MATH2O2, 11O1O8101)
        var match = CodePrefixNumberRegex().Match(clean);
        if (match.Success)
        {
            var prefix = match.Groups[1].Value;
            var numberPart = match.Groups[2].Value;
            if (numberPart.Contains('O'))
            {
                return (prefix + numberPart.Replace('O', '0'), true);
            }
        }

        return (clean, false);
    }

    /// <summary>
    /// Maps English or Arabic grade tokens into canonical grade & status.
    /// </summary>
    public static (string? CanonicalGrade, string Status) ParseGradeAndStatus(string rawToken)
    {
        if (string.IsNullOrWhiteSpace(rawToken))
            return (null, "unreadable");

        var trimmed = NormalizeDigits(rawToken).Trim();
        var arNorm = NormalizeArabic(trimmed);

        // In-progress ("تدرس")
        if (arNorm.Contains("تدرس") || arNorm.Equals("مسجل", StringComparison.Ordinal) ||
            trimmed.Equals("IP", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("IN_PROGRESS", StringComparison.OrdinalIgnoreCase))
        {
            return ("تدرس", "in_progress");
        }

        // Withdrawn
        if (arNorm.Contains("منسحب") || arNorm.Contains("سحب") ||
            trimmed.Equals("W", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("WF", StringComparison.OrdinalIgnoreCase))
        {
            return ("W", "withdrawn");
        }

        // Incomplete
        if (arNorm.Contains("غير مكتمل") || trimmed.Equals("I", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("INC", StringComparison.OrdinalIgnoreCase))
        {
            return ("I", "incomplete");
        }

        // Pass / Exempt (no GPA impact)
        if (arNorm.Contains("ناجح") || arNorm.Contains("معفي") ||
            trimmed.Equals("P", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("PASS", StringComparison.OrdinalIgnoreCase))
        {
            return ("P", "passed");
        }

        // English letter grades
        var upper = trimmed.ToUpperInvariant().Replace(" ", "");
        if (EnglishGradePoints.ContainsKey(upper))
        {
            var status = upper == "F" || upper == "E" ? "failed" : "passed";
            return (upper == "E" ? "F" : upper, status);
        }

        // Arabic letter grades (e.g., أ+, أ, أ-, ب+, ب, ب-, ج+, ج, ج-, د+, د, د-, هـ, ر)
        var arCompact = arNorm.Replace(" ", "");
        if (ArabicToEnglishGrade.TryGetValue(arCompact, out var mapped))
        {
            var status = mapped == "F" ? "failed" : "passed";
            return (mapped, status);
        }

        return (null, "unreadable");
    }

    public static decimal? GetGradePoints(string? canonicalGrade)
    {
        if (string.IsNullOrWhiteSpace(canonicalGrade)) return null;
        return EnglishGradePoints.TryGetValue(canonicalGrade.ToUpperInvariant(), out var pts) ? pts : null;
    }

    /// <summary>
    /// Standard 4.0 university scale used in HU & Jordan study plans.
    /// </summary>
    private static readonly Dictionary<string, decimal> EnglishGradePoints = new(StringComparer.OrdinalIgnoreCase)
    {
        ["A+"] = 4.00m,
        ["A"]  = 3.75m,
        ["A-"] = 3.50m,
        ["B+"] = 3.25m,
        ["B"]  = 3.00m,
        ["B-"] = 2.75m,
        ["C+"] = 2.50m,
        ["C"]  = 2.25m,
        ["C-"] = 2.00m,
        ["D+"] = 1.75m,
        ["D"]  = 1.50m,
        ["D-"] = 1.25m,
        ["F"]  = 0.00m,
        ["E"]  = 0.00m
    };

    private static readonly Dictionary<string, string> ArabicToEnglishGrade = new(StringComparer.Ordinal)
    {
        ["ا+"] = "A+", ["+ا"] = "A+",
        ["ا"]  = "A",
        ["ا-"] = "A-", ["-ا"] = "A-",
        ["ب+"] = "B+", ["+ب"] = "B+",
        ["ب"]  = "B",
        ["ب-"] = "B-", ["-ب"] = "B-",
        ["ج+"] = "C+", ["+ج"] = "C+",
        ["ج"]  = "C",
        ["ج-"] = "C-", ["-ج"] = "C-",
        ["د+"] = "D+", ["+د"] = "D+",
        ["د"]  = "D",
        ["د-"] = "D-", ["-د"] = "D-",
        ["ه"]  = "F",
        ["هـ"] = "F",
        ["ر"]  = "F",
        ["راسب"] = "F"
    };

    [GeneratedRegex(@"\s+")]
    private static partial Regex MultiWhitespaceRegex();

    [GeneratedRegex(@"^([A-Z]{0,6})([0-9O]{3,12})$")]
    private static partial Regex CodePrefixNumberRegex();
}
