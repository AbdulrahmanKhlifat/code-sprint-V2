using System.Text.Json;
using backend.Data;
using backend.Data.Entities;
using backend.DTOs;
using Microsoft.EntityFrameworkCore;

namespace backend.Business;

public interface IPlanWorkflowService
{
    Task<(int StatusCode, StudyPlanResponse? Data, ErrorResponse? Error)> UploadAndParsePlanAsync(
        Guid studentId,
        string? studentName,
        string fileName,
        string contentType,
        byte[] fileBytes,
        CancellationToken ct = default);

    Task<(int StatusCode, ConfirmPlanResponse? Data, ErrorResponse? Error)> ConfirmPlanAsync(
        Guid planId,
        Guid currentUserId,
        ConfirmPlanRequest request,
        CancellationToken ct = default);
}

/// <summary>
/// J2 Plan Upload & Confirmation Workflow Service:
/// - Connects Person 2's PlanParserService (PDF + S4-cropped Image OCR) to Person 1's EF Core StudentPlan entities
/// - Enforces S3 server-side ownership (403 Forbidden for cross-student/admin access)
/// - Locks plans as draft until explicit student confirmation (PUT /api/plans/{planId}/confirm)
/// </summary>
public class PlanWorkflowService : IPlanWorkflowService
{
    private const long MaxFileSizeBytes = 10 * 1024 * 1024; // 10 MB

    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".png", ".jpg", ".jpeg"
    };

    private readonly AppDbContext _db;
    private readonly IPlanParserService _planParser;

    public PlanWorkflowService(AppDbContext db, IPlanParserService planParser)
    {
        _db = db;
        _planParser = planParser;
    }

    public async Task<(int StatusCode, StudyPlanResponse? Data, ErrorResponse? Error)> UploadAndParsePlanAsync(
        Guid studentId,
        string? studentName,
        string fileName,
        string contentType,
        byte[] fileBytes,
        CancellationToken ct = default)
    {
        if (fileBytes.Length == 0 || fileBytes.Length > MaxFileSizeBytes)
        {
            return (400, null, new ErrorResponse(new ErrorPayload(
                "INVALID_FILE_SIZE",
                "Uploaded study plan must be non-empty and at most 10 MB.",
                "يجب أن يكون حجم ملف الخطة الدراسية أكبر من صفر وأقل من 10 ميجابايت.")));
        }

        var ext = Path.GetExtension(fileName ?? string.Empty);
        if (!AllowedExtensions.Contains(ext))
        {
            return (400, null, new ErrorResponse(new ErrorPayload(
                "UNSUPPORTED_FILE_TYPE",
                "Only PDF, PNG, and JPG/JPEG study plan files are supported.",
                "يُسمح فقط برفع ملفات الخطة الدراسية بصيغة PDF أو PNG أو JPG.")));
        }

        // Load active catalog codes so the parser can validate matches
        var catalogCodes = (await _db.Courses
            .AsNoTracking()
            .Select(c => c.Code)
            .ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var owner = await _db.Students.AsNoTracking().FirstOrDefaultAsync(s => s.Id == studentId, ct);
        var piiContext = new PiiRedactionContext(
            StudentName: owner?.DisplayName ?? studentName,
            UniversityNumber: owner?.UniversityNumber,
            Email: owner?.Email);
        var activeCatalog = catalogCodes.Count > 0 ? catalogCodes : null;

        ParsedPlanResponseDto parsed;
        try
        {
            parsed = ext.Equals(".pdf", StringComparison.OrdinalIgnoreCase)
                ? _planParser.ParsePdf(fileBytes, piiContext, activeCatalog)
                : await _planParser.ParseImageAsync(fileBytes, contentType, piiContext, activeCatalog, ct);
        }
        catch (Exception)
        {
            return (400, null, new ErrorResponse(new ErrorPayload(
                "CORRUPT_OR_UNREADABLE_FILE",
                "Could not read the uploaded study plan file. Please ensure it is a valid PDF or image.",
                "تعذر قراءة ملف الخطة الدراسية المرفوع. يرجى التأكد من سلامة الملف.")));
        }

        var planEntity = new StudentPlan
        {
            Id = parsed.PlanId,
            StudentId = studentId,
            FileName = Path.GetFileName(fileName ?? "study-plan" + ext),
            Status = "draft",
            IsConfirmed = false,
            ConfirmedAt = null,
            PiiRedactionApplied = parsed.PiiRedactionApplied,
            CalculatedGpa = parsed.CalculatedGpa,
            PrintedGpa = parsed.PrintedGpa,
            CalculatedCompletedHours = parsed.CalculatedCompletedHours,
            PrintedCompletedHours = parsed.PrintedCompletedHours,
            TotalPlanHours = parsed.TotalPlanHours,
            IsOnProbation = parsed.IsOnProbation,
            HasDiscrepancy = parsed.HasDiscrepancy,
            QuestionsJson = JsonSerializer.Serialize(parsed.Questions.Select(q =>
                new PlanQuestionDto(q.QuestionId, q.Type, q.CourseRowId, q.Message, q.MessageAr))),
            RequirementBucketsJson = JsonSerializer.Serialize(parsed.RequirementBuckets),
            WarningsJson = JsonSerializer.Serialize(parsed.Warnings),
            CreatedAt = DateTime.UtcNow,
            Courses = parsed.Courses.Select(c => new StudentPlanCourse
            {
                Id = c.Id,
                StudentPlanId = parsed.PlanId,
                RawCode = c.RawCode,
                MatchedCatalogCode = c.MatchedCatalogCode,
                CourseName = c.CourseName,
                Credits = c.Credits,
                Grade = c.Grade,
                Status = c.Status,
                IsRepeated = c.IsRepeated,
                PreviousAttemptsJson = JsonSerializer.Serialize(c.PreviousAttempts),
                Confidence = c.Confidence,
                NeedsReview = c.NeedsReview,
                ReviewQuestion = c.ReviewQuestion,
                ReviewQuestionAr = c.ReviewQuestionAr,
                SuggestedCatalogCodesJson = JsonSerializer.Serialize(c.SuggestedCatalogCodes)
            }).ToList()
        };

        _db.StudentPlans.Add(planEntity);
        await _db.SaveChangesAsync(ct);

        return (201, StudentResourceService.MapPlan(planEntity), null);
    }

    public async Task<(int StatusCode, ConfirmPlanResponse? Data, ErrorResponse? Error)> ConfirmPlanAsync(
        Guid planId,
        Guid currentUserId,
        ConfirmPlanRequest request,
        CancellationToken ct = default)
    {
        var plan = await _db.StudentPlans
            .Include(p => p.Courses)
            .FirstOrDefaultAsync(p => p.Id == planId, ct);

        if (plan is null)
        {
            return (404, null, new ErrorResponse(new ErrorPayload(
                "PLAN_NOT_FOUND",
                "Study plan not found.",
                "الخطة الدراسية غير موجودة.")));
        }

        // S3: Strict server-side ownership check
        if (plan.StudentId != currentUserId)
        {
            return (403, null, new ErrorResponse(new ErrorPayload(
                "FORBIDDEN_STUDENT_RESOURCE",
                "You do not have permission to confirm another student's study plan.",
                "لا تملك صلاحية تأكيد خطة طالب آخر.")));
        }

        // Apply student resolutions for course rows
        if (request.Courses is not null)
        {
            var updatesById = request.Courses.ToDictionary(u => u.Id);
            foreach (var course in plan.Courses)
            {
                if (updatesById.TryGetValue(course.Id, out var upd))
                {
                    course.MatchedCatalogCode = upd.MatchedCatalogCode?.Trim();
                    course.Grade = upd.Grade?.Trim();
                    course.Status = string.IsNullOrWhiteSpace(upd.Status) ? course.Status : upd.Status.Trim().ToLowerInvariant();
                    course.NeedsReview = false;
                    course.ReviewQuestion = null;
                    course.ReviewQuestionAr = null;
                }
            }
        }

        // J2 Gate: reject confirmation if any course is still unreadable or unmatched
        var unresolved = plan.Courses
            .Where(c => string.Equals(c.Status, "unreadable", StringComparison.OrdinalIgnoreCase) ||
                        string.IsNullOrWhiteSpace(c.MatchedCatalogCode))
            .Select(c => $"Course '{c.RawCode}' still has status '{c.Status}' or no matched catalog code.")
            .ToList();

        if (unresolved.Count > 0)
        {
            return (400, null, new ErrorResponse(new ErrorPayload(
                "UNRESOLVED_AMBIGUITIES",
                "Please resolve all unreadable grades and unmatched course codes before confirming your plan.",
                "يرجى حل جميع العلامات غير المقروءة أو رموز المواد غير المطابقة قبل تأكيد الخطة.",
                unresolved)));
        }

        // Recompute GPA & completed hours (or apply student-confirmed values)
        var (recalcGpa, recalcHours) = RecalculateFromEntities(plan.Courses);
        plan.CalculatedGpa = request.ConfirmedGpa ?? recalcGpa;
        plan.CalculatedCompletedHours = request.ConfirmedCompletedHours ?? recalcHours;
        plan.IsOnProbation = plan.CalculatedGpa > 0m && plan.CalculatedGpa < 2.00m;
        plan.HasDiscrepancy = false;
        plan.QuestionsJson = "[]";
        plan.Status = "confirmed";
        plan.IsConfirmed = true;
        plan.ConfirmedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);

        var maxCredits = plan.IsOnProbation ? 12 : 18;
        var maxHard = plan.IsOnProbation ? 1 : 2;

        return (200, new ConfirmPlanResponse(
            PlanId: plan.Id,
            Status: plan.Status,
            IsConfirmed: plan.IsConfirmed,
            ConfirmedAt: plan.ConfirmedAt.Value,
            CalculatedGpa: plan.CalculatedGpa,
            CalculatedCompletedHours: plan.CalculatedCompletedHours,
            IsOnProbation: plan.IsOnProbation,
            MaxAllowedCredits: maxCredits,
            MaxHardCourses: maxHard), null);
    }

    private static (decimal Gpa, int CompletedHours) RecalculateFromEntities(List<StudentPlanCourse> courses)
    {
        decimal totalPoints = 0m;
        int gpaHours = 0;
        int completedHours = 0;

        foreach (var c in courses)
        {
            if (c.Status == "in_progress")
            {
                if (c.IsRepeated && c.PreviousAttemptsJson.Contains("\"F\""))
                {
                    gpaHours += c.Credits;
                }
                continue;
            }

            if (c.Status is "withdrawn" or "incomplete" or "unreadable")
                continue;

            if (c.Status == "passed")
                completedHours += c.Credits;

            if (string.Equals(c.Grade, "P", StringComparison.OrdinalIgnoreCase))
                continue;

            var pts = ArabicTextNormalizer.GetGradePoints(c.Grade);
            if (pts.HasValue)
            {
                totalPoints += pts.Value * c.Credits;
                gpaHours += c.Credits;
            }
        }

        var gpa = gpaHours > 0 ? Math.Round(totalPoints / gpaHours, 2, MidpointRounding.AwayFromZero) : 0m;
        return (gpa, completedHours);
    }
}
