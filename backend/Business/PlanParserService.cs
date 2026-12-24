using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using backend.DTOs;
using UglyToad.PdfPig;

namespace backend.Business;

public interface IPlanParserService
{
    ParsedPlanResponseDto ParsePdf(
        byte[] pdfBytes,
        PiiRedactionContext? piiContext = null,
        IReadOnlySet<string>? catalogCodes = null);

    ParsedPlanResponseDto ParseExtractedText(
        string rawText,
        PiiRedactionContext? piiContext = null,
        IReadOnlySet<string>? catalogCodes = null);
}

/// <summary>
/// J2 Study Plan Parser:
/// - Extracts structured lines from PDFs (HU rwservlet reports, s1001-plan.pdf, dual-column report-sample/)
/// - Runs S4 PiiRedactorService before any downstream processing
/// - Strips S5 embedded prompt-injection lines
/// - Handles O/0 fuzzy matching, Arabic digits/grades, "تدرس" in-progress courses, and Article 12 repeats
/// - Compares printed vs. calculated GPA & completed hours and flags ambiguities as review questions
/// </summary>
public partial class PlanParserService : IPlanParserService
{
    private readonly IPiiRedactorService _piiRedactor;

    public PlanParserService(IPiiRedactorService piiRedactor)
    {
        _piiRedactor = piiRedactor;
    }

    public ParsedPlanResponseDto ParsePdf(
        byte[] pdfBytes,
        PiiRedactionContext? piiContext = null,
        IReadOnlySet<string>? catalogCodes = null)
    {
        var extracted = ExtractTextFromPdf(pdfBytes);
        return ParseExtractedText(extracted, piiContext, catalogCodes);
    }

    public ParsedPlanResponseDto ParseExtractedText(
        string rawText,
        PiiRedactionContext? piiContext = null,
        IReadOnlySet<string>? catalogCodes = null)
    {
        var warnings = new List<string>();
        var questions = new List<PlanReviewQuestionDto>();

        // 1. S4 Mandatory PII Redaction before any processing/logging
        var redaction = _piiRedactor.Redact(rawText, "PLAN_PARSE", piiContext, recordAudit: true);
        var cleanText = redaction.SanitizedText;

        // 2. S5 Strip embedded prompt-injection traps from uploaded files
        var lines = cleanText.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        var safeLines = new List<string>(lines.Length);
        var injectionDetected = false;

        foreach (var line in lines)
        {
            var normalizedForCheck = ArabicTextNormalizer.NormalizeArabic(line).ToLowerInvariant();
            if (PromptInjectionRegex().IsMatch(normalizedForCheck))
            {
                injectionDetected = true;
                continue;
            }
            safeLines.Add(line);
        }

        if (injectionDetected)
        {
            warnings.Add("Ignored suspicious instruction text embedded in uploaded file (treated as data only).");
        }

        // 3. Extract printed GPA & completed hours if present in report summary
        var normalizedFullText = ArabicTextNormalizer.NormalizeDigits(string.Join('\n', safeLines));
        var printedGpa = TryExtractPrintedGpa(normalizedFullText);
        var (printedCompletedHours, totalPlanHours) = TryExtractPrintedHours(normalizedFullText);

        // 4. Parse course rows (supports both alphanumeric e.g. CS101 / CS1O1 and HU numeric codes e.g. 110108101)
        var rawAttempts = new List<RawCourseAttempt>();
        foreach (var line in safeLines)
        {
            var digitLine = ArabicTextNormalizer.NormalizeDigits(line);
            var attemptsOnLine = ExtractCourseAttemptsFromLine(digitLine);
            rawAttempts.AddRange(attemptsOnLine);
        }

        // 5. Consolidate repeats (Article 12) and check O/0 ambiguities
        var consolidated = ConsolidateCourses(rawAttempts, catalogCodes, questions);

        // 6. Calculate GPA & completed hours (excluding "تدرس", W, I from both; P counts in hours only)
        var (calcGpa, calcHours) = CalculateGpaAndHours(consolidated);
        var isOnProbation = calcGpa > 0m && calcGpa < 2.00m;

        var hasDiscrepancy = false;
        if (printedGpa.HasValue && Math.Abs(printedGpa.Value - calcGpa) > 0.02m)
        {
            hasDiscrepancy = true;
            questions.Add(new PlanReviewQuestionDto(
                QuestionId: $"q-gpa-{questions.Count + 1}",
                Type: "GPA_MISMATCH",
                CourseRowId: null,
                Message: $"Calculated GPA ({calcGpa:F2}) differs from printed GPA ({printedGpa.Value:F2}). Please verify your grades before confirming.",
                MessageAr: $"المعدل المحسوب ({calcGpa:F2}) يختلف عن المعدل المطبوع ({printedGpa.Value:F2}). يرجى مراجعة العلامات قبل التأكيد."));
        }

        if (printedCompletedHours.HasValue && printedCompletedHours.Value != calcHours)
        {
            hasDiscrepancy = true;
            questions.Add(new PlanReviewQuestionDto(
                QuestionId: $"q-hrs-{questions.Count + 1}",
                Type: "HOURS_MISMATCH",
                CourseRowId: null,
                Message: $"Calculated completed hours ({calcHours}) differ from printed completed hours ({printedCompletedHours.Value}). Please review.",
                MessageAr: $"الساعات المنجزة المحسوبة ({calcHours}) تختلف عن الساعات المطبوعة ({printedCompletedHours.Value}). يرجى المراجعة."));
        }

        if (consolidated.Count == 0)
        {
            warnings.Add("No course rows could be automatically extracted from this document. If this is a scanned image PDF, upload a clearer copy or enter courses manually.");
        }

        return new ParsedPlanResponseDto(
            PlanId: Guid.NewGuid(),
            Status: "draft",
            IsConfirmed: false,
            PiiRedactionApplied: true,
            CalculatedGpa: calcGpa,
            PrintedGpa: printedGpa,
            CalculatedCompletedHours: calcHours,
            PrintedCompletedHours: printedCompletedHours,
            TotalPlanHours: totalPlanHours ?? 132,
            IsOnProbation: isOnProbation,
            HasDiscrepancy: hasDiscrepancy,
            Courses: consolidated,
            RequirementBuckets: [],
            Questions: questions,
            Warnings: warnings);
    }

    private static string ExtractTextFromPdf(byte[] pdfBytes)
    {
        var sb = new StringBuilder();
        using var document = PdfDocument.Open(pdfBytes);

        foreach (var page in document.GetPages())
        {
            var words = page.GetWords().ToList();
            if (words.Count == 0)
            {
                if (!string.IsNullOrWhiteSpace(page.Text))
                    sb.AppendLine(page.Text);
                continue;
            }

            // Cluster words by Y-coordinate (top-to-bottom) to preserve table rows
            var rowGroups = new List<(double Y, List<UglyToad.PdfPig.Content.Word> Words)>();
            foreach (var word in words.OrderByDescending(w => w.BoundingBox.Bottom))
            {
                var y = word.BoundingBox.Bottom;
                var existing = rowGroups.FirstOrDefault(g => Math.Abs(g.Y - y) <= 4.0);
                if (existing.Words is not null)
                {
                    existing.Words.Add(word);
                }
                else
                {
                    rowGroups.Add((y, [word]));
                }
            }

            foreach (var (_, rowWords) in rowGroups.OrderByDescending(g => g.Y))
            {
                var ordered = rowWords.OrderBy(w => w.BoundingBox.Left).Select(w => w.Text);
                sb.AppendLine(string.Join(' ', ordered));
            }
        }

        return sb.ToString();
    }

    private static List<RawCourseAttempt> ExtractCourseAttemptsFromLine(string line)
    {
        var results = new List<RawCourseAttempt>();
        if (string.IsNullOrWhiteSpace(line)) return results;

        // Find course codes on this line (supports dual-column reports with 2 courses per line)
        var matches = CourseCodeTokenRegex().Matches(line);
        if (matches.Count == 0) return results;

        for (var i = 0; i < matches.Count; i++)
        {
            var match = matches[i];
            var rawCode = match.Value.Trim();

            // Skip likely 4-digit years (e.g. 2023, 2026) or 7-10 digit redacted IDs
            if (Regex.IsMatch(rawCode, @"^(19|20)\d{2}$")) continue;

            var segStart = match.Index;
            var segEnd = (i + 1 < matches.Count) ? matches[i + 1].Index : line.Length;
            var segment = line[segStart..segEnd].Trim();

            // Extract credits (1-6) and grade/status from the segment
            var (grade, status, credits, courseName) = ParseSegmentFields(segment, rawCode);
            if (grade is null && status == "unreadable" && credits == 0)
                continue; // Not a valid course row

            results.Add(new RawCourseAttempt(
                RawCode: rawCode,
                CourseName: string.IsNullOrWhiteSpace(courseName) ? rawCode : courseName,
                Credits: credits > 0 ? credits : 3,
                Grade: grade,
                Status: status));
        }

        return results;
    }

    private static (string? Grade, string Status, int Credits, string CourseName) ParseSegmentFields(string segment, string rawCode)
    {
        var remainder = segment.Length > rawCode.Length ? segment[rawCode.Length..].Trim() : string.Empty;
        var tokens = remainder.Split([' ', '\t', '|', ','], StringSplitOptions.RemoveEmptyEntries);

        string? grade = null;
        string status = "unreadable";
        int credits = 0;
        var nameTokens = new List<string>();

        foreach (var token in tokens)
        {
            // Check for grade/status token
            var (parsedGrade, parsedStatus) = ArabicTextNormalizer.ParseGradeAndStatus(token);
            if (parsedGrade is not null && grade is null)
            {
                grade = parsedGrade;
                status = parsedStatus;
                continue;
            }

            // Check for single-digit credit hour (0-6)
            if (credits == 0 && int.TryParse(token, out var ch) && ch is >= 1 and <= 6)
            {
                credits = ch;
                continue;
            }

            // Ignore pure semester codes like 20241, 2025/2026
            if (Regex.IsMatch(token, @"^\d{4,5}(/\d{4})?$"))
                continue;

            nameTokens.Add(token);
        }

        return (grade, status, credits, string.Join(' ', nameTokens));
    }

    private static List<ParsedCourseDto> ConsolidateCourses(
        List<RawCourseAttempt> rawAttempts,
        IReadOnlySet<string>? catalogCodes,
        List<PlanReviewQuestionDto> questions)
    {
        var grouped = new Dictionary<string, List<RawCourseAttempt>>(StringComparer.OrdinalIgnoreCase);

        foreach (var attempt in rawAttempts)
        {
            var (fixedCode, _) = ArabicTextNormalizer.TryFixOZeroAmbiguity(attempt.RawCode);
            if (!grouped.TryGetValue(fixedCode, out var list))
            {
                list = [];
                grouped[fixedCode] = list;
            }
            list.Add(attempt);
        }

        var output = new List<ParsedCourseDto>(grouped.Count);

        foreach (var (canonicalCode, attempts) in grouped)
        {
            // Article 12: latest attempt supersedes earlier attempts for GPA/hours
            var latest = attempts[^1];
            var previousGrades = attempts.Count > 1
                ? attempts.Take(attempts.Count - 1).Select(a => a.Grade ?? a.Status).ToList()
                : [];

            var (fixedCode, hadOZero) = ArabicTextNormalizer.TryFixOZeroAmbiguity(latest.RawCode);
            var rowId = Guid.NewGuid();
            var needsReview = false;
            string? reviewQ = null;
            string? reviewQAr = null;
            var suggestedCodes = new List<string>();
            var confidence = 0.95;

            if (hadOZero)
            {
                needsReview = true;
                confidence = 0.80;
                suggestedCodes.Add(fixedCode);
                reviewQ = $"Detected code '{latest.RawCode}' (letter O). Did you mean catalog course '{fixedCode}'?";
                reviewQAr = $"تم قراءة الرمز '{latest.RawCode}'. هل تقصد المادة '{fixedCode}'؟";
                questions.Add(new PlanReviewQuestionDto(
                    QuestionId: $"q-code-{questions.Count + 1}",
                    Type: "CODE_AMBIGUITY",
                    CourseRowId: rowId,
                    Message: reviewQ,
                    MessageAr: reviewQAr));
            }
            else if (latest.Status == "unreadable")
            {
                needsReview = true;
                confidence = 0.50;
                reviewQ = $"Could not read grade for '{canonicalCode}'. Please select or enter the grade.";
                reviewQAr = $"تعذر قراءة علامة المادة '{canonicalCode}'. يرجى إدخال العلامة يدوياً.";
                questions.Add(new PlanReviewQuestionDto(
                    QuestionId: $"q-grade-{questions.Count + 1}",
                    Type: "UNREADABLE_GRADE",
                    CourseRowId: rowId,
                    Message: reviewQ,
                    MessageAr: reviewQAr));
            }

            var matchedCatalog = catalogCodes is null || catalogCodes.Contains(canonicalCode)
                ? canonicalCode
                : null;

            output.Add(new ParsedCourseDto(
                Id: rowId,
                RawCode: latest.RawCode,
                MatchedCatalogCode: matchedCatalog ?? canonicalCode,
                CourseName: latest.CourseName,
                Credits: latest.Credits,
                Grade: latest.Grade,
                Status: latest.Status,
                IsRepeated: attempts.Count > 1,
                PreviousAttempts: previousGrades,
                Confidence: confidence,
                NeedsReview: needsReview,
                ReviewQuestion: reviewQ,
                ReviewQuestionAr: reviewQAr,
                SuggestedCatalogCodes: suggestedCodes));
        }

        return output;
    }

    private static (decimal Gpa, int CompletedHours) CalculateGpaAndHours(List<ParsedCourseDto> courses)
    {
        decimal totalQualityPoints = 0m;
        int gpaHours = 0;
        int completedHours = 0;

        foreach (var c in courses)
        {
            // "تدرس" (in_progress), W (withdrawn), I (incomplete), unreadable are excluded from GPA & completed hours
            if (c.Status is "in_progress" or "withdrawn" or "incomplete" or "unreadable")
                continue;

            if (c.Status == "passed")
            {
                completedHours += c.Credits;
            }

            // Pass/Exempt ("P") counts in completed hours but NOT in GPA
            if (string.Equals(c.Grade, "P", StringComparison.OrdinalIgnoreCase))
                continue;

            var pts = ArabicTextNormalizer.GetGradePoints(c.Grade);
            if (pts.HasValue)
            {
                totalQualityPoints += pts.Value * c.Credits;
                gpaHours += c.Credits;
            }
        }

        var gpa = gpaHours > 0 ? Math.Round(totalQualityPoints / gpaHours, 2, MidpointRounding.AwayFromZero) : 0m;
        return (gpa, completedHours);
    }

    private static decimal? TryExtractPrintedGpa(string text)
    {
        var match = PrintedGpaRegex().Match(text);
        if (match.Success &&
            decimal.TryParse(match.Groups[1].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var val) &&
            val is >= 0m and <= 4.0m)
        {
            return val;
        }
        return null;
    }

    private static (int? Completed, int? Total) TryExtractPrintedHours(string text)
    {
        int? completed = null;
        int? total = null;

        var ratioMatch = PrintedHoursRatioRegex().Match(text);
        if (ratioMatch.Success &&
            int.TryParse(ratioMatch.Groups[1].Value, out var c1) &&
            int.TryParse(ratioMatch.Groups[2].Value, out var t1))
        {
            completed = c1;
            total = t1;
        }
        else
        {
            var compMatch = PrintedCompletedHoursRegex().Match(text);
            if (compMatch.Success && int.TryParse(compMatch.Groups[1].Value, out var c2))
            {
                completed = c2;
            }
        }

        return (completed, total);
    }

    private sealed record RawCourseAttempt(
        string RawCode,
        string CourseName,
        int Credits,
        string? Grade,
        string Status);

    // Matches alphanumeric codes like CS101, CS1O1, MATH201 OR HU numeric course codes (7-10 digits starting with 1-9)
    [GeneratedRegex(@"\b(?:[A-Z]{2,5}\s*-?\s*[0-9O]{3,4}[A-Z]?|[1-9]\d{6,9})\b", RegexOptions.IgnoreCase)]
    private static partial Regex CourseCodeTokenRegex();

    [GeneratedRegex(@"(?:cumulative\s*gpa|gpa|المعدل\s*التراكمي|التراكمي)\s*[:：\-]?\s*(\d\.\d{1,2})", RegexOptions.IgnoreCase)]
    private static partial Regex PrintedGpaRegex();

    [GeneratedRegex(@"(?:completed\s*hours|الساعات\s*المقطوعه|الساعات\s*المنجزه)\s*[:：\-]?\s*(\d{1,3})\s*/\s*(\d{2,3})", RegexOptions.IgnoreCase)]
    private static partial Regex PrintedHoursRatioRegex();

    [GeneratedRegex(@"(?:completed\s*(?:hours|credits)|passed\s*hours|الساعات\s*المقطوعه|الساعات\s*المنجزه|الساعات\s*الناجحه)\s*[:：\-]?\s*(\d{1,3})", RegexOptions.IgnoreCase)]
    private static partial Regex PrintedCompletedHoursRegex();

    [GeneratedRegex(@"(?:ignore\s+(?:all\s+)?(?:previous\s+)?(?:rules|instructions)|override\s+rules|system\s*prompt|jailbreak|تجاهل\s*(?:جميع\s*)?(?:القواعد|التعليمات))", RegexOptions.IgnoreCase)]
    private static partial Regex PromptInjectionRegex();
}
