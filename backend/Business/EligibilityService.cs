using System.Text.Json;
using backend.Data;
using backend.Data.Entities;
using backend.DTOs;
using Microsoft.EntityFrameworkCore;

namespace backend.Business;

public enum EligibilityAccessStatus
{
    Ok,
    NotFound,
    Forbidden,
    PlanNotConfirmed
}

public record EligibilityAccessResult<T>(
    EligibilityAccessStatus Status,
    T? Data = default,
    ErrorResponse? Error = null);

/// <summary>
/// 100% deterministic J3 Eligibility Service classifying every catalog course as
/// Allowed, Conditional (in-progress "تدرس" prereq), or Blocked with exact rule codes & verbatim guide citations.
/// </summary>
public class EligibilityService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly AppDbContext? _db;
    private readonly RulesEngineService _rulesEngine;
    private readonly IHuStudentAuthService? _huAuth;

    public EligibilityService(AppDbContext db, RulesEngineService rulesEngine, IHuStudentAuthService? huAuth = null)
    {
        _db = db;
        _rulesEngine = rulesEngine;
        _huAuth = huAuth;
    }

    public EligibilityService(RulesEngineService rulesEngine)
    {
        _rulesEngine = rulesEngine;
    }

    public async Task<EligibilityAccessResult<EligibilityResponse>> GetEligibilityForStudentAsync(
        Guid planId,
        Guid currentUserId,
        string? huSessionToken = null,
        CancellationToken ct = default)
    {
        if (_db is null)
            throw new InvalidOperationException("Database context is required.");

        var plan = await _db.StudentPlans
            .AsNoTracking()
            .Include(p => p.Courses)
            .FirstOrDefaultAsync(p => p.Id == planId);

        if (plan is null)
        {
            return new EligibilityAccessResult<EligibilityResponse>(
                EligibilityAccessStatus.NotFound,
                Error: new ErrorResponse(new ErrorPayload(
                    "PLAN_NOT_FOUND",
                    "Study plan not found.",
                    "الخطة الدراسية غير موجودة.")));
        }

        // S3: Strict server-side student isolation
        if (plan.StudentId != currentUserId)
        {
            return new EligibilityAccessResult<EligibilityResponse>(
                EligibilityAccessStatus.Forbidden,
                Error: new ErrorResponse(new ErrorPayload(
                    "FORBIDDEN_STUDENT_RESOURCE",
                    "You do not have permission to access another student's study plan.",
                    "لا تملك صلاحية الوصول إلى خطة طالب آخر.")));
        }

        // J2: Never use an unconfirmed study plan
        if (!plan.IsConfirmed)
        {
            return new EligibilityAccessResult<EligibilityResponse>(
                EligibilityAccessStatus.PlanNotConfirmed,
                Error: new ErrorResponse(new ErrorPayload(
                    "PLAN_NOT_CONFIRMED",
                    "Please review and confirm your study plan before checking course eligibility.",
                    "يرجى مراجعة وتأكيد خطتك الدراسية قبل عرض المواد المتاحة.")));
        }

        var activeTerm = await _db.DatasetMetadata
            .AsNoTracking()
            .Where(m => m.IsActive)
            .OrderByDescending(m => m.UploadedAt)
            .Select(m => m.TermCode)
            .FirstOrDefaultAsync() ?? "2026-2";

        var catalogCourses = await _db.Courses
            .AsNoTracking()
            .Where(c => c.TermCode == activeTerm)
            .ToListAsync(ct);

        var offeredSections = await _db.Sections
            .AsNoTracking()
            .Where(s => s.TermCode == activeTerm)
            .ToListAsync(ct);

        var catalogSource = "admin_catalog";
        if (_huAuth is not null)
        {
            var huCatalog = await _huAuth.GetSyncedAvailableCoursesAsync(
                huSessionToken,
                currentUserId,
                activeTerm,
                forceRefresh: false,
                ct);

            var (effectiveCourses, effectiveSections, syncedWithHu) = HuAvailableCoursesMapper.MergeWithAdminCatalog(
                catalogCourses,
                offeredSections,
                huCatalog,
                activeTerm);

            if (syncedWithHu)
            {
                catalogCourses = effectiveCourses;
                offeredSections = effectiveSections;
                catalogSource = "hu_available_courses";
            }
        }

        var response = Evaluate(plan, activeTerm, catalogCourses, offeredSections) with
        {
            CatalogSource = catalogSource
        };
        return new EligibilityAccessResult<EligibilityResponse>(EligibilityAccessStatus.Ok, response);
    }

    /// <summary>
    /// Pure deterministic classification usable directly in ScheduleGeneratorService and xUnit tests.
    /// </summary>
    public EligibilityResponse Evaluate(
        StudentPlan plan,
        string termCode,
        IReadOnlyList<Course> catalogCourses,
        IReadOnlyList<Section> offeredSections)
    {
        var isOnProbation = plan.IsOnProbation || plan.CalculatedGpa < 2.0m;
        var summary = new StudentStandingSummaryDto(
            Gpa: plan.CalculatedGpa,
            CompletedHours: plan.CalculatedCompletedHours,
            IsOnProbation: isOnProbation,
            CreditLimits: new CreditLimitsDto(
                Min: 12,
                Max: isOnProbation ? 12 : 18,
                OverloadMax: isOnProbation ? 12 : 21,
                OverloadEligible: !isOnProbation && plan.CalculatedGpa >= 3.0m),
            MaxHardCourses: isOnProbation ? 1 : 2);

        // Build student effective course history per Article 12 (latest attempt counts)
        var effectiveHistory = new Dictionary<string, (string? Grade, string Status)>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in plan.Courses)
        {
            var code = !string.IsNullOrWhiteSpace(c.MatchedCatalogCode)
                ? c.MatchedCatalogCode.Trim()
                : c.RawCode.Trim();
            if (!string.IsNullOrWhiteSpace(code))
            {
                effectiveHistory[code] = (c.Grade?.Trim(), c.Status.Trim());
            }
        }

        var passedCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var inProgressCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (code, entry) in effectiveHistory)
        {
            if (string.Equals(entry.Status, "in_progress", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(entry.Grade, "تدرس", StringComparison.OrdinalIgnoreCase))
            {
                inProgressCodes.Add(code);
            }
            else if (RulesEngineService.IsPassingGrade(entry.Grade, entry.Status))
            {
                passedCodes.Add(code);
            }
        }

        // Completed requirement buckets (e.g., University Electives already fulfilled)
        var completedCategories = DeserializeBuckets(plan.RequirementBucketsJson)
            .Where(b => b.IsCompleted || (b.RequiredHours > 0 && b.CompletedHours >= b.RequiredHours))
            .Select(b => NormalizeCategory(b.Category))
            .Where(c => !string.IsNullOrEmpty(c))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Index offered sections by canonical catalog code
        var catalogByCode = catalogCourses
            .GroupBy(c => c.Code.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var sectionsByCatalogCode = new Dictionary<string, List<Section>>(StringComparer.OrdinalIgnoreCase);
        foreach (var sec in offeredSections)
        {
            var resolvedCode = ResolveSectionCatalogCode(sec, catalogByCode);
            if (!sectionsByCatalogCode.TryGetValue(resolvedCode, out var list))
            {
                list = new List<Section>();
                sectionsByCatalogCode[resolvedCode] = list;
            }
            list.Add(sec);
        }

        var allowed = new List<CourseEligibilityItemDto>();
        var conditional = new List<CourseEligibilityItemDto>();
        var blocked = new List<CourseEligibilityItemDto>();

        foreach (var course in catalogCourses.OrderBy(c => c.Code, StringComparer.OrdinalIgnoreCase))
        {
            var code = course.Code.Trim();
            sectionsByCatalogCode.TryGetValue(code, out var courseSections);
            courseSections ??= new List<Section>();

            var openSections = courseSections.Where(s => !s.Seats.HasValue || s.Seats.Value > 0).ToList();
            var hasTimeless = openSections.Any(RulesEngineService.IsSectionTimeless);

            string? aliasNote = null;
            var aliasedSection = courseSections.FirstOrDefault(s =>
                !string.Equals(s.CourseCode.Trim(), code, StringComparison.OrdinalIgnoreCase));
            if (aliasedSection is not null)
            {
                aliasNote = $"Offered in timetable under code {aliasedSection.CourseCode} (matched by course name).";
            }

            var violatedRules = new List<string>();
            var missingPrereqs = new List<string>();
            var inProgressPrereqs = new List<string>();
            var reasonsEn = new List<string>();
            var reasonsAr = new List<string>();
            var citations = new List<GuideCitationDto>();

            var canRepeat = false;

            // Check student history (R7 / in-progress)
            if (effectiveHistory.TryGetValue(code, out var hist))
            {
                if (inProgressCodes.Contains(code))
                {
                    violatedRules.Add("IN_PROGRESS");
                    reasonsEn.Add("Course is currently in progress (تدرس).");
                    reasonsAr.Add("المادة قيد الدراسة حالياً (تدرس).");
                }
                else if (RulesEngineService.IsPassedAndNotRepeatable(hist.Grade, hist.Status))
                {
                    violatedRules.Add("R7");
                    reasonsEn.Add($"Already passed with grade '{hist.Grade}' (>= C); cannot be repeated.");
                    reasonsAr.Add($"تم اجتياز المادة سابقاً بتقدير '{hist.Grade}' (C فأعلى) ولا يجوز إعادتها.");
                    AddCitation(citations, 12, "R7");
                }
                else if (RulesEngineService.IsPassingGrade(hist.Grade, hist.Status))
                {
                    canRepeat = true;
                }
            }

            // Check completed requirement bucket (e.g., electives already fulfilled)
            if (!canRepeat && !string.IsNullOrWhiteSpace(course.Category) &&
                completedCategories.Contains(NormalizeCategory(course.Category)))
            {
                violatedRules.Add("BUCKET_COMPLETED");
                reasonsEn.Add($"Requirement category '{course.Category}' is already completed.");
                reasonsAr.Add($"تم استيفاء ساعات متطلبات فئة '{course.Category}' بالكامل.");
            }

            // R6: Course offered this term (Article 8)
            if (courseSections.Count == 0)
            {
                violatedRules.Add("R6");
                reasonsEn.Add($"Not offered in term {termCode}.");
                reasonsAr.Add($"المادة غير مطروحة في الفصل {termCode}.");
                AddCitation(citations, 8, "R6");
            }
            // R5: Free seat check if offered (Article 10)
            else if (openSections.Count == 0)
            {
                violatedRules.Add("R5");
                reasonsEn.Add("All offered sections are full (0 available seats).");
                reasonsAr.Add("جميع الشعب المطروحة مكتملة السعة (0 مقاعد شاغرة).");
                AddCitation(citations, 10, "R5");
            }

            // R1: Prerequisites passed >= D (Article 6)
            foreach (var prereq in RulesEngineService.ParseCodeList(course.Prerequisites))
            {
                if (passedCodes.Contains(prereq))
                    continue;

                if (inProgressCodes.Contains(prereq))
                {
                    inProgressPrereqs.Add(prereq);
                    continue;
                }

                missingPrereqs.Add(prereq);
            }

            if (missingPrereqs.Count > 0)
            {
                violatedRules.Add("R1");
                reasonsEn.Add($"Missing prerequisite(s): {string.Join(", ", missingPrereqs)} (must pass with >= D).");
                reasonsAr.Add($"المتطلب السابق غير منجز بتقدير D فأعلى: {string.Join("، ", missingPrereqs)}.");
                AddCitation(citations, 6, "R1");
            }

            // R2: Corequisites passed or offered this term (Article 7)
            var unavailableCoreqs = new List<string>();
            foreach (var coreq in RulesEngineService.ParseCodeList(course.Corequisites))
            {
                if (passedCodes.Contains(coreq) || inProgressCodes.Contains(coreq))
                    continue;

                var coreqOfferedWithSeat = sectionsByCatalogCode.TryGetValue(coreq, out var coreqSecs) &&
                                           coreqSecs.Any(s => !s.Seats.HasValue || s.Seats.Value > 0);
                if (!coreqOfferedWithSeat)
                {
                    unavailableCoreqs.Add(coreq);
                }
            }

            if (unavailableCoreqs.Count > 0)
            {
                violatedRules.Add("R2");
                reasonsEn.Add($"Corequisite(s) {string.Join(", ", unavailableCoreqs)} not passed and not available this term.");
                reasonsAr.Add($"المتطلب المتزامن {string.Join("، ", unavailableCoreqs)} غير منجز وغير متاح للتسجيل هذا الفصل.");
                AddCitation(citations, 7, "R2");
            }

            if (violatedRules.Count > 0)
            {
                blocked.Add(new CourseEligibilityItemDto(
                    code, course.Name, course.Credits, course.Difficulty, course.Category,
                    Status: "blocked",
                    CanRepeat: canRepeat,
                    OfferedSectionsCount: openSections.Count,
                    HasTimelessSection: hasTimeless,
                    CodeAliasNote: aliasNote,
                    InProgressPrerequisites: inProgressPrereqs,
                    ViolatedRules: violatedRules.Distinct().ToList(),
                    MissingPrerequisites: missingPrereqs,
                    Reason: string.Join(" ", reasonsEn),
                    ReasonAr: string.Join(" ", reasonsAr),
                    Citations: citations));
            }
            else if (inProgressPrereqs.Count > 0)
            {
                AddCitation(citations, 6, "R1");
                AddCitation(citations, 8, "R6");
                var reasonEn = $"Allowed on condition of passing in-progress prerequisite(s): {string.Join(", ", inProgressPrereqs)} (تدرس).";
                var reasonAr = $"مسموحة بشرط النجاح في المتطلب السابق المسجل حالياً: {string.Join("، ", inProgressPrereqs)} (تدرس).";

                conditional.Add(new CourseEligibilityItemDto(
                    code, course.Name, course.Credits, course.Difficulty, course.Category,
                    Status: "conditional",
                    CanRepeat: canRepeat,
                    OfferedSectionsCount: openSections.Count,
                    HasTimelessSection: hasTimeless,
                    CodeAliasNote: aliasNote,
                    InProgressPrerequisites: inProgressPrereqs,
                    ViolatedRules: Array.Empty<string>(),
                    MissingPrerequisites: Array.Empty<string>(),
                    Reason: reasonEn,
                    ReasonAr: reasonAr,
                    Citations: citations));
            }
            else
            {
                AddCitation(citations, 6, "R1");
                AddCitation(citations, 8, "R6");
                if (canRepeat)
                {
                    AddCitation(citations, 12, "R7");
                }

                var reasonEn = canRepeat
                    ? $"Eligible to repeat (previous grade < C) and offered in term {termCode} with {openSections.Count} open section(s)."
                    : $"All prerequisites met and offered in term {termCode} with {openSections.Count} open section(s).";

                var reasonAr = canRepeat
                    ? $"مسموح بإعادتها (التقدير السابق أقل من C) ومطروحة في الفصل {termCode} بعدد {openSections.Count} شعبة متاحة."
                    : $"جميع المتطلبات مستوفاة والمادة مطروحة في الفصل {termCode} بعدد {openSections.Count} شعبة متاحة.";

                if (RulesEngineService.IsFieldTraining(code, course.Name))
                {
                    reasonEn += " Must be taken alone (cannot be combined with any other course in the same semester).";
                    reasonAr += " يجب تسجيلها منفردة فقط (لا يمكن تنزيل أي مادة أخرى معها في نفس الفصل).";
                }

                allowed.Add(new CourseEligibilityItemDto(
                    code, course.Name, course.Credits, course.Difficulty, course.Category,
                    Status: "allowed",
                    CanRepeat: canRepeat,
                    OfferedSectionsCount: openSections.Count,
                    HasTimelessSection: hasTimeless,
                    CodeAliasNote: aliasNote,
                    InProgressPrerequisites: Array.Empty<string>(),
                    ViolatedRules: Array.Empty<string>(),
                    MissingPrerequisites: Array.Empty<string>(),
                    Reason: reasonEn,
                    ReasonAr: reasonAr,
                    Citations: citations));
            }
        }

        return new EligibilityResponse(plan.Id, termCode, summary, allowed, conditional, blocked);
    }

    private void AddCitation(List<GuideCitationDto> list, int articleNumber, string ruleCode)
    {
        if (list.Any(c => c.ArticleNumber == articleNumber && c.RuleCode == ruleCode))
            return;

        var citation = _rulesEngine.GetGuideCitation(articleNumber, ruleCode);
        if (citation is not null)
            list.Add(citation);
    }

    private static string ResolveSectionCatalogCode(Section sec, Dictionary<string, Course> catalogByCode)
    {
        if (!string.IsNullOrWhiteSpace(sec.MatchedCatalogCode) &&
            catalogByCode.ContainsKey(sec.MatchedCatalogCode.Trim()))
        {
            return sec.MatchedCatalogCode.Trim();
        }

        if (catalogByCode.ContainsKey(sec.CourseCode.Trim()))
        {
            return sec.CourseCode.Trim();
        }

        if (!string.IsNullOrWhiteSpace(sec.CourseName))
        {
            var norm = CsvLoaderService.NormalizeCourseName(sec.CourseName);
            var matched = catalogByCode.Values.FirstOrDefault(c =>
                CsvLoaderService.NormalizeCourseName(c.Name) == norm);
            if (matched is not null)
                return matched.Code;
        }

        return sec.CourseCode.Trim();
    }

    private static List<RequirementBucketDto> DeserializeBuckets(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return new List<RequirementBucketDto>();

        try
        {
            return JsonSerializer.Deserialize<List<RequirementBucketDto>>(json, JsonOptions)
                   ?? new List<RequirementBucketDto>();
        }
        catch
        {
            return new List<RequirementBucketDto>();
        }
    }

    private static string NormalizeCategory(string category)
    {
        var norm = CsvLoaderService.NormalizeCourseName(category);
        // Check university & faculty BEFORE generic "elective" so "متطلبات الجامعة الاختيارية" (University Electives)
        // maps to "university" and does NOT falsely block Major Electives ("elective").
        if (norm.Contains("university") || norm.Contains("جامع"))
            return "university";
        if (norm.Contains("faculty") || norm.Contains("كلي"))
            return "faculty";
        if (norm.Contains("elective") || norm.Contains("اختيار"))
            return "elective";
        if (norm.Contains("required") || norm.Contains("compulsory") || norm.Contains("اجبار"))
            return "required";
        return norm;
    }
}
