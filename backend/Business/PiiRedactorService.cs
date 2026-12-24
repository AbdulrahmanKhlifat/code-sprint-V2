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

        // 1. Redact explicit known PII from authenticated student context
        if (context is not null)
        {
            if (!string.IsNullOrWhiteSpace(context.UniversityNumber))
            {
                (sanitized, var c) = ReplaceLiteral(sanitized, context.UniversityNumber.Trim(), "[STUDENT_ID_REDACTED]");
                stripped += c;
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
                // Replace full name first, then individual name parts (>= 3 chars)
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

        // 2. Redact HU report URLs containing student/report numbers
        sanitized = ReplacePattern(sanitized, HuReportUrlRegex(), "[REPORT_URL_REDACTED]", ref stripped);

        // 3. Redact labeled identity header lines in PDFs (Arabic & English)
        sanitized = ReplacePattern(sanitized, LabeledStudentNameRegex(), "$1 [STUDENT_NAME_REDACTED]", ref stripped);
        sanitized = ReplacePattern(sanitized, LabeledStudentIdRegex(), "$1 [STUDENT_ID_REDACTED]", ref stripped);

        // 4. Redact emails and Jordanian/international phone numbers
        sanitized = ReplacePattern(sanitized, EmailRegex(), "[EMAIL_REDACTED]", ref stripped);
        sanitized = ReplacePattern(sanitized, PhoneRegex(), "[PHONE_REDACTED]", ref stripped);

        // 5. Redact standalone 7-to-10-digit student/national IDs (avoiding 4-digit course numbers or years)
        sanitized = ReplacePattern(sanitized, StudentIdTokenRegex(), "[STUDENT_ID_REDACTED]", ref stripped);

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

    [GeneratedRegex(@"(?im)((?:student\s*name|name|اسم\s*الطالب(?:\s*الرباعي)?|الطالب)\s*[:：\-]\s*)([^\r\n|]+)", RegexOptions.IgnoreCase)]
    private static partial Regex LabeledStudentNameRegex();

    [GeneratedRegex(@"(?im)((?:student\s*(?:id|no|number)|university\s*(?:id|no|number)|الرقم\s*الجامعي|رقم\s*الطالب|الرقم\s*الوطني)\s*[:：\-]\s*)([\d\u0660-\u0669]{5,12})", RegexOptions.IgnoreCase)]
    private static partial Regex LabeledStudentIdRegex();

    [GeneratedRegex(@"\b[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}\b")]
    private static partial Regex EmailRegex();

    [GeneratedRegex(@"(?<!\d)(?:\+?962|00962|0)7[789]\d{7}(?!\d)")]
    private static partial Regex PhoneRegex();

    [GeneratedRegex(@"(?<![\dA-Za-z\-/])(?:20\d{5,8}|2[1-9]\d{5,8}|19\d{5,8}|[\u0660-\u0669]{7,10})(?![\dA-Za-z])")]
    private static partial Regex StudentIdTokenRegex();
}
