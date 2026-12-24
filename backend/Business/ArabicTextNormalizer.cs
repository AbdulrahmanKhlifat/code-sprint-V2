using System.Text;
using System.Text.RegularExpressions;

namespace backend.Business;

/// <summary>
/// S6 Bilingual Arabic/English normalization utilities:
/// - Arabic letter normalization (أ/إ/آ -> ا, ة -> ه, ى -> ي, diacritics & tatweel removed)
/// - Arabic-Indic digits (٠-٩, ۰-۹) -> ASCII 0-9, Arabic decimal separator (٫) -> '.'
/// - Course code normalization & O/0 fuzzy matching
/// - Arabic & English grade normalization using Article 15's exact GPA scale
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
            else if (ch == '\u066B') // Arabic decimal separator ٫
                sb.Append('.');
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
    /// </summary>
    public static (string Normalized, bool HadOZeroSubstitution) TryFixOZeroAmbiguity(string rawCode)
    {
        var clean = NormalizeCourseCode(rawCode);
        if (string.IsNullOrEmpty(clean)) return (clean, false);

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
    /// Maps English (including RTL-reversed like -A, +B) or Arabic grade tokens into canonical grade & status.
    /// </summary>
    public static (string? CanonicalGrade, string Status) ParseGradeAndStatus(string rawToken)
    {
        if (string.IsNullOrWhiteSpace(rawToken))
            return (null, "unreadable");

        var trimmed = NormalizeDigits(rawToken).Trim();
        var arNorm = NormalizeArabic(trimmed);

        // In-progress ("تدرس", including "تدرس/هـ")
        if (arNorm.Contains("تدرس") || arNorm.Equals("مسجل", StringComparison.Ordinal) ||
            trimmed.Equals("IP", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("IN_PROGRESS", StringComparison.OrdinalIgnoreCase))
        {
            return ("تدرس", "in_progress");
        }

        // Exempt / Pass (e.g. "معفى***", "/معفى", "هـ/معفى", "ناجح", "P")
        if (arNorm.Contains("معفي") || arNorm.Contains("ناجح") ||
            trimmed.Equals("P", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("PASS", StringComparison.OrdinalIgnoreCase))
        {
            return ("P", "passed");
        }

        // Withdrawn
        if (arNorm.Contains("منسحب") || arNorm.Contains("سحب") ||
            trimmed.Equals("W", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("WF", StringComparison.OrdinalIgnoreCase))
        {
            return (trimmed.Equals("WF", StringComparison.OrdinalIgnoreCase) ? "WF" : "W", "withdrawn");
        }

        // Failed / Denied / No Credit symbols (Z, U, NC, NP, محروم)
        if (arNorm.Contains("محروم") || arNorm.Contains("حرمان") ||
            trimmed.Equals("Z", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("U", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("NC", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("NP", StringComparison.OrdinalIgnoreCase))
        {
            return (arNorm.Contains("محروم") || arNorm.Contains("حرمان") ? "Z" : trimmed.ToUpperInvariant(), "failed");
        }

        // Incomplete
        if (arNorm.Contains("غير مكتمل") || trimmed.Equals("I", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("INC", StringComparison.OrdinalIgnoreCase))
        {
            return ("I", "incomplete");
        }

        // English letter grades (also handle RTL PDF sign reversal: -A -> A-, +B -> B+, etc.)
        var upper = trimmed.ToUpperInvariant().Replace(" ", "");
        if (upper.Length == 2 && (upper[0] == '+' || upper[0] == '-') && char.IsLetter(upper[1]))
        {
            upper = $"{upper[1]}{upper[0]}";
        }

        if (EnglishGradePoints.ContainsKey(upper))
        {
            var status = upper is "F" or "E" ? "failed" : "passed";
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
    /// Exact Article 15 GPA scale from registration-guide.md:
    /// A = 4.0, A- = 3.7, B+ = 3.3, B = 3.0, B- = 2.7, C+ = 2.3, C = 2.0, C- = 1.7, D+ = 1.3, D = 1.0, F = 0.
    /// (A+ maps to 4.0 for report-sample Arabic أ+ grades.)
    /// </summary>
    private static readonly Dictionary<string, decimal> EnglishGradePoints = new(StringComparer.OrdinalIgnoreCase)
    {
        ["A+"] = 4.0m,
        ["A"]  = 4.0m,
        ["A-"] = 3.7m,
        ["B+"] = 3.3m,
        ["B"]  = 3.0m,
        ["B-"] = 2.7m,
        ["C+"] = 2.3m,
        ["C"]  = 2.0m,
        ["C-"] = 1.7m,
        ["D+"] = 1.3m,
        ["D"]  = 1.0m,
        ["D-"] = 0.7m,
        ["F"]  = 0.0m,
        ["E"]  = 0.0m,
        ["Z"]  = 0.0m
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
