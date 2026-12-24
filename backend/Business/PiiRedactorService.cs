using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace backend.Business;

public record PiiRedactionContext(
    string? StudentName = null,
    string? UniversityNumber = null,
    string? PhoneNumber = null,
    string? Email = null);

public record PiiRedactionResult(
    string SanitizedText,
    int TokensStripped,
    bool RedactionApplied);

public record AiOutboundAuditEntry(
    DateTime Timestamp,
    string Operation,
    int PiiTokensStripped,
    string SanitizedPayloadPreview);

public interface IPiiRedactorService
{
    PiiRedactionResult Redact(string input, string operation, PiiRedactionContext? context = null, bool recordAudit = true);
    IReadOnlyList<AiOutboundAuditEntry> GetRecentAuditEntries(int maxCount = 20);
}

/// <summary>
/// S4 Mandatory Gatekeeper: strips student names, university numbers, phone numbers,
/// emails, and HU report URLs containing student numbers BEFORE any AI/OCR call or audit log.
/// Preserves 9-to-10-digit course codes (e.g. 1910011100, ٧٧٠١٠١١١٠١).
/// </summary>
public partial class PiiRedactorService : IPiiRedactorService
{
    private const int MaxAuditEntries = 20;
    private readonly ConcurrentQueue<AiOutboundAuditEntry> _auditLog = new();

    public PiiRedactionResult Redact(
        string input,
        string operation,
        PiiRedactionContext? context = null,
        bool recordAudit = true)
    {
        if (string.IsNullOrEmpty(input))
            return new PiiRedactionResult(string.Empty, 0, false);

        var sanitized = input;
        var stripped = 0;

        // 1. Redact structured URLs & PDF identity headers FIRST (before partial name replacement alters line structure)
        sanitized = ReplacePattern(sanitized, HuReportUrlRegex(), "[REPORT_URL_REDACTED]", ref stripped);
        sanitized = ReplacePattern(sanitized, ReportSampleStudentLineRegex(), "[STUDENT_ID_REDACTED] [STUDENT_NAME_REDACTED]", ref stripped);
        sanitized = ReplacePattern(sanitized, StandaloneSevenDigitStudentLineRegex(), "[STUDENT_ID_REDACTED] [STUDENT_NAME_REDACTED]", ref stripped);
        sanitized = ReplacePattern(sanitized, LabeledStudentIdRegex(), "$1 [STUDENT_ID_REDACTED]", ref stripped);
        sanitized = ReplacePattern(sanitized, LabeledStudentNameRegex(), "$1 [STUDENT_NAME_REDACTED]", ref stripped);
        sanitized = ReplacePattern(sanitized, HyphenatedStudentIdRegex(), "[STUDENT_ID_REDACTED]", ref stripped);
        sanitized = ReplacePattern(sanitized, ReversedArabicStudentNameRegex(), "[STUDENT_NAME_REDACTED] $1", ref stripped);
        sanitized = ReplacePattern(sanitized, PostRedactedIdArabicNameRegex(), "[STUDENT_ID_REDACTED] [STUDENT_NAME_REDACTED]", ref stripped);

        // 2. Redact explicit known PII from authenticated student context (ASCII + Arabic-Indic digit variants)
        if (context is not null)
        {
            if (!string.IsNullOrWhiteSpace(context.UniversityNumber))
            {
                var rawNum = context.UniversityNumber.Trim();
                var asciiNum = ArabicTextNormalizer.NormalizeDigits(rawNum);
                var arabicNum = ToArabicIndicDigits(asciiNum);

                foreach (var variant in new[] { rawNum, asciiNum, arabicNum }.Distinct())
                {
                    (sanitized, var c) = ReplaceLiteral(sanitized, variant, "[STUDENT_ID_REDACTED]");
                    stripped += c;
                }
            }

            if (!string.IsNullOrWhiteSpace(context.PhoneNumber))
            {
                (sanitized, var c) = ReplaceLiteral(sanitized, context.PhoneNumber.Trim(), "[PHONE_REDACTED]");
                stripped += c;
            }

            if (!string.IsNullOrWhiteSpace(context.Email))
            {
                (sanitized, var c) = ReplaceLiteral(sanitized, context.Email.Trim(), "[EMAIL_REDACTED]");
                stripped += c;
            }

            if (!string.IsNullOrWhiteSpace(context.StudentName))
            {
                (sanitized, var cFull) = ReplaceLiteral(sanitized, context.StudentName.Trim(), "[STUDENT_NAME_REDACTED]");
                stripped += cFull;

                var parts = context.StudentName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                foreach (var part in parts.Where(p => p.Length >= 3))
                {
                    (sanitized, var cPart) = ReplaceLiteral(sanitized, part, "[STUDENT_NAME_REDACTED]");
                    stripped += cPart;
                }
            }
        }

        // 3. Redact emails and Jordanian/international phone numbers
        sanitized = ReplacePattern(sanitized, EmailRegex(), "[EMAIL_REDACTED]", ref stripped);
        sanitized = ReplacePattern(sanitized, PhoneRegex(), "[PHONE_REDACTED]", ref stripped);

        if (recordAudit)
        {
            var preview = sanitized.Length > 240 ? sanitized[..240] + "..." : sanitized;
            _auditLog.Enqueue(new AiOutboundAuditEntry(
                Timestamp: DateTime.UtcNow,
                Operation: operation,
                PiiTokensStripped: stripped,
                SanitizedPayloadPreview: preview));

            while (_auditLog.Count > MaxAuditEntries)
            {
                _auditLog.TryDequeue(out _);
            }
        }

        return new PiiRedactionResult(sanitized, stripped, stripped > 0);
    }

    public IReadOnlyList<AiOutboundAuditEntry> GetRecentAuditEntries(int maxCount = 20)
    {
        return _auditLog
            .Reverse()
            .Take(Math.Clamp(maxCount, 1, MaxAuditEntries))
            .ToList();
    }

    private static string ToArabicIndicDigits(string ascii)
    {
        var chars = new char[ascii.Length];
        for (var i = 0; i < ascii.Length; i++)
        {
            var ch = ascii[i];
            chars[i] = ch is >= '0' and <= '9' ? (char)('\u0660' + (ch - '0')) : ch;
        }
        return new string(chars);
    }

    private static (string Result, int Count) ReplaceLiteral(string source, string literal, string replacement)
    {
        var pattern = Regex.Escape(literal);
        var count = 0;
        var result = Regex.Replace(source, pattern, _ =>
        {
            count++;
            return replacement;
        }, RegexOptions.IgnoreCase);
        return (result, count);
    }

    private static string ReplacePattern(string source, Regex regex, string replacement, ref int counter)
    {
        var localCount = 0;
        var result = regex.Replace(source, match =>
        {
            localCount++;
            return match.Result(replacement);
        });
        counter += localCount;
        return result;
    }

    [GeneratedRegex(@"https?://[^\s]*rwservlet[^\s]*", RegexOptions.IgnoreCase)]
    private static partial Regex HuReportUrlRegex();

    [GeneratedRegex(@"(رقم\s*الطالب\s*[:：]\s*|[\d\u0660-\u0669]{5,10}\s*[:：]\s*الطالب\s*رقم)[^\r\n]+?(?=\s*(?:التخصص|حالة|$))")]
    private static partial Regex ReportSampleStudentLineRegex();

    [GeneratedRegex(@"(?m)^[\d\u0660-\u0669]{7}\s+[\u0621-\u064A]+(?:\s+[\u0621-\u064A]+){1,4}")]
    private static partial Regex StandaloneSevenDigitStudentLineRegex();

    [GeneratedRegex(@"\[STUDENT_ID_REDACTED\]\s+(?!حالة|التخصص|المعدل|عدد|سنة|الدرجة|الصفحة|التاريخ)[\u0621-\u064A]+(?:\s+(?!حالة|التخصص|المعدل|عدد|سنة|الدرجة|الصفحة|التاريخ)[\u0621-\u064A]+){1,4}")]
    private static partial Regex PostRedactedIdArabicNameRegex();

    [GeneratedRegex(@"(?im)((?:student\s*(?:id|no|number)|university\s*(?:id|no|number)|الرقم\s*الجامعي|رقم\s*الطالب|مقرلا\s*يعماجلا|الرقم\s*الوطني)\s*[:：\-]\s*)([\d\u0660-\u0669]{4,12}(?:-[\d\u0660-\u0669]{3,6})?)", RegexOptions.IgnoreCase)]
    private static partial Regex LabeledStudentIdRegex();

    [GeneratedRegex(@"(?im)((?:student\s*name|اسم\s*الطالب(?:\s*الرباعي)?|مسا\s*بلاطلا)\s*[:：\-]\s*)([^\r\n|:]+?)(?=\s+(?:مقرلا|الرقم|رقم|التخصص|student|id|$))", RegexOptions.IgnoreCase)]
    private static partial Regex LabeledStudentNameRegex();

    [GeneratedRegex(@"(?<!\d)(?:19|20)\d{2}-\d{3,6}(?!\d)")]
    private static partial Regex HyphenatedStudentIdRegex();

    [GeneratedRegex(@"[^\r\n:]{2,40}(?=\s*[:：]\s*الطالب\s+اسم)")]
    private static partial Regex ReversedArabicStudentNameRegex();

    [GeneratedRegex(@"\b[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}\b")]
    private static partial Regex EmailRegex();

    [GeneratedRegex(@"(?<!\d)(?:\+?962|00962|0)7[789]\d{7}(?!\d)")]
    private static partial Regex PhoneRegex();
}
