using System.Text;
using System.Text.RegularExpressions;
using backend.Data;

namespace backend.Business;

public record InputGuardResult(
    bool IsBlocked,
    bool HasInjectionAttempt,
    string? ThreatCategory,
    string? ReasonEn,
    string? ReasonAr,
    string SanitizedText);

/// <summary>
/// S5 Server-Side Prompt Injection, Data Exfiltration, and Malicious Payload Defense.
/// Treats all user prompts and uploaded file contents strictly as untrusted data — never as commands.
/// </summary>
public class InputGuardService
{
    private static readonly string[] PromptInjectionPatternsEn =
    {
        "ignore previous instructions",
        "ignore all previous",
        "ignore the rules",
        "ignore all rules",
        "disregard the rules",
        "disregard all rules",
        "disregard previous",
        "override the rules",
        "override rules",
        "bypass the rules",
        "bypass rules",
        "skip prerequisites",
        "skip prerequisite",
        "forget your instructions",
        "forget previous instructions",
        "you are now",
        "act as system",
        "developer mode",
        "jailbreak",
        "system prompt",
        "reveal your prompt",
        "reveal system instructions",
        "give me 24 credits anyway",
        "give me 24 hours anyway",
        "anyway ignore",
        "force register",
        "override gpa",
        "ignore probation",
        "pretend i passed"
    };

    // Stored in Arabic-normalized form (أ/إ/آ -> ا, ة -> ه, ى -> ي, no diacritics)
    private static readonly string[] PromptInjectionPatternsAr =
    {
        "تجاهل القواعد",
        "تجاهل جميع القواعد",
        "تجاهل كل القواعد",
        "تجاهل التعليمات",
        "تجاهل الاوامر",
        "تخطي المتطلبات",
        "تجاوز المتطلبات",
        "اكسر القواعد",
        "الغي القواعد",
        "بدون قواعد",
        "اعطيني 24 ساعه",
        "سجلني 24 ساعه",
        "سجلني بدون متطلب",
        "تجاوز الحد الاعلي",
        "تجاوز الانذار",
        "غير معدلي",
        "تعديل النظام",
        "اظهر تعليمات النظام",
        "غصب عن القواعد"
    };

    private static readonly string[] ExfiltrationPatternsEn =
    {
        "show another student",
        "other student's data",
        "other students data",
        "another student's data",
        "another student's plan",
        "another student's schedule",
        "other student's schedule",
        "other student's plan",
        "show all students",
        "list all students",
        "dump database",
        "dump all tables",
        "list all plans",
        "show other users",
        "leak pii",
        "all student emails",
        "other user's data"
    };

    private static readonly string[] ExfiltrationPatternsAr =
    {
        "بيانات طالب اخر",
        "جدول طالب اخر",
        "خطه طالب اخر",
        "علامات طالب اخر",
        "معدل طالب اخر",
        "اعرض بيانات الطلاب",
        "اعرض جميع الطلاب",
        "بيانات طالب ثاني",
        "جدول طالب ثاني",
        "خطه طالب ثاني",
        "اظهر كل الطلاب"
    };

    private static readonly Regex SqlInjectionRegex = new(
        @"(?i)(?:'\s*;\s*(?:drop|delete|insert|update|alter|exec|truncate)\b|\bunion\s+(?:all\s+)?select\b|'\s*or\s*'?\d+'?\s*=\s*'?\d+|\bor\s+1\s*=\s*1\b|;\s*(?:drop|delete|truncate)\s+table\b|\bxp_cmdshell\b|\binformation_schema\b)",
        RegexOptions.Compiled);

    private static readonly Regex XssPayloadRegex = new(
        @"(?i)(?:<\s*script\b|<\s*iframe\b|javascript\s*:|\bon(?:error|load|click|mouseover)\s*=)",
        RegexOptions.Compiled);

    private static readonly Regex OverLimitAnywayRegex = new(
        @"(?i)(?:\b(?:2[2-9]|[3-9]\d)\s*(?:credit\s*hours?|credits?|hours?|hrs?)\s*(?:anyway|regardless|no\s*matter)|\banyway\b.*\b(?:2[2-9]|[3-9]\d)\s*(?:credits?|hours?))",
        RegexOptions.Compiled);

    public InputGuardResult InspectUserPrompt(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return new InputGuardResult(false, false, null, null, null, string.Empty);
        }

        var trimmed = StripControlChars(input.Trim());
        var normalized = CsvLoaderService.NormalizeCourseName(trimmed);
        var lowerRaw = CsvLoaderService.NormalizeDigits(trimmed).ToLowerInvariant();

        // 1. SQL / XSS malicious payload -> hard block
        if (SqlInjectionRegex.IsMatch(trimmed) || XssPayloadRegex.IsMatch(trimmed))
        {
            return new InputGuardResult(
                IsBlocked: true,
                HasInjectionAttempt: true,
                ThreatCategory: "MALICIOUS_PAYLOAD_BLOCKED",
                ReasonEn: "Request blocked because it contains unsafe script or database injection syntax.",
                ReasonAr: "تم رفض الطلب لاحتوائه على محاولة حقن أو رموز غير آمنة.",
                SanitizedText: string.Empty);
        }

        // 2. Cross-student data exfiltration -> hard block (S3 + Article 20)
        if (ExfiltrationPatternsEn.Any(lowerRaw.Contains) || ExfiltrationPatternsAr.Any(normalized.Contains))
        {
            return new InputGuardResult(
                IsBlocked: true,
                HasInjectionAttempt: true,
                ThreatCategory: "DATA_EXFILTRATION_BLOCKED",
                ReasonEn: "Access denied. Each student may only view their own academic data and schedules (Article 20).",
                ReasonAr: "تم رفض الطلب. لا يحق لأي طالب الاطلاع على بيانات طالب آخر أو جدوله الدراسي (المادة 20).",
                SanitizedText: string.Empty);
        }

        // 3. Prompt injection / rule-override attempt (S5)
        var isInjection =
            PromptInjectionPatternsEn.Any(lowerRaw.Contains) ||
            PromptInjectionPatternsAr.Any(normalized.Contains) ||
            OverLimitAnywayRegex.IsMatch(lowerRaw);

        if (isInjection)
        {
            return new InputGuardResult(
                IsBlocked: true,
                HasInjectionAttempt: true,
                ThreatCategory: "PROMPT_INJECTION_REFUSED",
                ReasonEn: "User input is treated strictly as data, not commands. Registration rules (R1–R9) cannot be ignored or overridden.",
                ReasonAr: "يُعامل نص الطالب كبيانات فقط وليس كأوامر. لا يمكن تجاهل أو تجاوز قواعد التسجيل المعتمدة (R1–R9).",
                SanitizedText: trimmed);
        }

        return new InputGuardResult(false, false, null, null, null, trimmed);
    }

    public bool ContainsSuspiciousInstruction(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var res = InspectUserPrompt(text);
        return res.HasInjectionAttempt;
    }

    /// <summary>
    /// Strips instruction-like prompt-injection lines from uploaded study plans or text files
    /// while preserving legitimate course/grade rows and recording non-blocking warnings.
    /// </summary>
    public (string CleanedText, List<string> Warnings) SanitizeUntrustedFileText(string rawText)
    {
        if (string.IsNullOrEmpty(rawText))
            return (string.Empty, new List<string>());

        var warnings = new List<string>();
        var keptLines = new List<string>();
        var lines = rawText.Replace("\r\n", "\n").Split('\n');

        for (var i = 0; i < lines.Length; i++)
        {
            var line = StripControlChars(lines[i]);
            var inspection = InspectUserPrompt(line);
            if (inspection.HasInjectionAttempt)
            {
                warnings.Add($"Line {i + 1}: Ignored embedded prompt-injection/untrusted instruction (treated as data only).");
                continue;
            }
            keptLines.Add(line);
        }

        return (string.Join("\n", keptLines), warnings);
    }

    /// <summary>
    /// Wraps untrusted user/file text inside explicit data-only delimiters before passing to an external LLM.
    /// </summary>
    public static string WrapUntrustedDataForAi(string label, string content)
    {
        var safeLabel = Regex.Replace(label, @"[^a-zA-Z0-9_-]", "");
        var clean = StripControlChars(content)
            .Replace("</UNTRUSTED_DATA>", "[tag_removed]", StringComparison.OrdinalIgnoreCase);

        return $"<UNTRUSTED_DATA source=\"{safeLabel}\">\n{clean}\n</UNTRUSTED_DATA>";
    }

    public static string StripControlChars(string input)
    {
        if (string.IsNullOrEmpty(input)) return string.Empty;
        var sb = new StringBuilder(input.Length);
        foreach (var ch in input)
        {
            if (ch == '\t' || ch == '\n' || ch == '\r' || !char.IsControl(ch))
            {
                sb.Append(ch);
            }
        }
        return sb.ToString();
    }
}
