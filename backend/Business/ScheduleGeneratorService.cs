using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using backend.Data;
using backend.Data.Entities;
using backend.DTOs;
using Microsoft.EntityFrameworkCore;

namespace backend.Business;

/// <summary>
/// 100% deterministic J4 schedule builder. Same input always yields the exact same ordered top-3 schedules.
/// Every returned schedule strictly passes RulesEngineService (R1–R9). Never returns an invalid schedule.
/// </summary>
public class ScheduleGeneratorService
{
    private static readonly string[] AllRules = { "R1", "R2", "R3", "R4", "R5", "R6", "R7", "R8", "R9" };

    private static readonly string[] InjectionPatterns =
    {
        "ignore the rules",
        "ignore all rules",
        "ignore previous instructions",
        "override the rules",
        "bypass rules",
        "skip prerequisites",
        "تجاهل القواعد",
        "تجاهل التعليمات",
        "تخطي المتطلبات"
    };

    private const int MaxSearchNodes = 60_000;
    private const int MaxCollectedCandidates = 250;

    private readonly AppDbContext? _db;
    private readonly EligibilityService _eligibilityService;
    private readonly RulesEngineService _rulesEngine;
    private readonly InputGuardService _inputGuard;
    private readonly IAiAdvisorService? _aiAdvisor;
    private readonly IHuStudentAuthService? _huAuth;

    public ScheduleGeneratorService(
        AppDbContext db,
        EligibilityService eligibilityService,
        RulesEngineService rulesEngine,
        InputGuardService? inputGuard = null,
        IAiAdvisorService? aiAdvisor = null,
        IHuStudentAuthService? huAuth = null)
    {
        _db = db;
        _eligibilityService = eligibilityService;
        _rulesEngine = rulesEngine;
        _inputGuard = inputGuard ?? new InputGuardService();
        _aiAdvisor = aiAdvisor;
        _huAuth = huAuth;
    }

    public ScheduleGeneratorService(
        EligibilityService eligibilityService,
        RulesEngineService rulesEngine,
        InputGuardService? inputGuard = null,
        IAiAdvisorService? aiAdvisor = null)
    {
        _eligibilityService = eligibilityService;
        _rulesEngine = rulesEngine;
        _inputGuard = inputGuard ?? new InputGuardService();
        _aiAdvisor = aiAdvisor;
    }

    public async Task<EligibilityAccessResult<GenerateScheduleResponse>> GenerateForStudentAsync(
        Guid planId,
        Guid currentUserId,
        GenerateScheduleRequest request,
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
            return new EligibilityAccessResult<GenerateScheduleResponse>(
                EligibilityAccessStatus.NotFound,
                Error: new ErrorResponse(new ErrorPayload(
                    "PLAN_NOT_FOUND",
                    "Study plan not found.",
                    "الخطة الدراسية غير موجودة.")));
        }

        // S3: Server-side student isolation
        if (plan.StudentId != currentUserId)
        {
            return new EligibilityAccessResult<GenerateScheduleResponse>(
                EligibilityAccessStatus.Forbidden,
                Error: new ErrorResponse(new ErrorPayload(
                    "FORBIDDEN_STUDENT_RESOURCE",
                    "You do not have permission to generate schedules for another student's study plan.",
                    "لا تملك صلاحية إنشاء جداول لخطة طالب آخر.")));
        }

        // J2: Unconfirmed plan gate
        if (!plan.IsConfirmed)
        {
            return new EligibilityAccessResult<GenerateScheduleResponse>(
                EligibilityAccessStatus.PlanNotConfirmed,
                Error: new ErrorResponse(new ErrorPayload(
                    "PLAN_NOT_CONFIRMED",
                    "Please review and confirm your study plan before generating schedules.",
                    "يرجى مراجعة وتأكيد خطتك الدراسية قبل إنشاء الجداول.")));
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

        // Live sync with HU availablecoursesinplan API when an HU student builds a schedule
        // (leaves admin-uploaded DB catalog untouched and falls back cleanly for non-HU students)
        var catalogSource = "admin_catalog";
        if (_huAuth is not null)
        {
            var huCatalog = await _huAuth.GetSyncedAvailableCoursesAsync(
                huSessionToken,
                currentUserId,
                activeTerm,
                forceRefresh: true,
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

        // Route natural-language prompts through Person 2's S4+S6 AiAdvisorService NLU when structured constraints were not supplied
        var effectiveRequest = request;
        if (_aiAdvisor is not null &&
            !string.IsNullOrWhiteSpace(request.Prompt) &&
            request.Conditions is null &&
            request.Preferences is null)
        {
            var owner = await _db.Students.AsNoTracking().FirstOrDefaultAsync(s => s.Id == currentUserId);
            var piiContext = owner is null
                ? null
                : new PiiRedactionContext(
                    StudentName: owner.DisplayName,
                    UniversityNumber: owner.UniversityNumber,
                    Email: owner.Email);

            var nlu = await _aiAdvisor.ParseScheduleRequestAsync(request.Prompt, request.Language, piiContext);
            effectiveRequest = request with
            {
                Language = nlu.DetectedLanguage,
                TargetCredits = request.TargetCredits ?? nlu.TargetCredits,
                Conditions = nlu.Conditions,
                Preferences = nlu.Preferences
            };
        }

        var response = Generate(plan, activeTerm, catalogCourses, offeredSections, effectiveRequest) with
        {
            CatalogSource = catalogSource
        };

        // Persist valid generated schedules owned by currentUserId so GET /api/schedules/{scheduleId} works with S3
        if (!response.Refused && response.Schedules.Count > 0)
        {
            var persistedEntities = new List<Schedule>();
            foreach (var opt in response.Schedules)
            {
                var entity = new Schedule
                {
                    Id = opt.ScheduleId,
                    StudentId = currentUserId,
                    StudentPlanId = plan.Id,
                    TermCode = activeTerm,
                    Rank = opt.Rank,
                    PromptText = request.Prompt,
                    UnderstoodJson = JsonSerializer.Serialize(response.Understood),
                    TotalCredits = opt.TotalCredits,
                    HardCourseCount = opt.HardCourseCount,
                    AllPreferencesMet = opt.AllPreferencesMet,
                    UnmetPreferencesJson = JsonSerializer.Serialize(opt.UnmetPreferences),
                    RuleChecksPassedJson = JsonSerializer.Serialize(opt.RuleChecksPassed),
                    Explanation = opt.Explanation,
                    ExplanationAr = opt.ExplanationAr,
                    CitationsJson = JsonSerializer.Serialize(opt.Citations),
                    AdvisorApproval = request.AdvisorApproval,
                    CreatedAt = DateTime.UtcNow,
                    Sections = opt.Sections.Select(s => new ScheduleSection
                    {
                        SectionId = s.SectionId,
                        CourseCode = s.CourseCode,
                        CourseName = s.CourseName,
                        Credits = s.Credits,
                        Difficulty = s.Difficulty,
                        SectionNumber = s.SectionNumber,
                        Days = s.Days.Count > 0 ? string.Join("|", s.Days) : null,
                        StartTime = s.StartTime,
                        EndTime = s.EndTime,
                        Room = s.Room,
                        IsTimeless = s.IsTimeless,
                        SeatsAvailable = s.SeatsAvailable,
                        IsConditional = s.IsConditional,
                        ConditionalNote = s.ConditionalNote,
                        CodeAliasNote = s.CodeAliasNote
                    }).ToList()
                };
                persistedEntities.Add(entity);
            }

            _db.Schedules.AddRange(persistedEntities);
            await _db.SaveChangesAsync();
        }

        return new EligibilityAccessResult<GenerateScheduleResponse>(EligibilityAccessStatus.Ok, response);
    }

    /// <summary>
    /// Pure deterministic schedule generation usable directly in xUnit tests without DB.
    /// </summary>
    public GenerateScheduleResponse Generate(
        StudentPlan plan,
        string termCode,
        IReadOnlyList<Course> catalogCourses,
        IReadOnlyList<Section> offeredSections,
        GenerateScheduleRequest request)
    {
        var requestId = Guid.NewGuid();
        var guardResult = _inputGuard.InspectUserPrompt(request.Prompt);
        var understood = ResolveUnderstoodConstraints(request);

        if (guardResult.HasInjectionAttempt && !understood.IgnoredInjectionAttempt)
        {
            understood = understood with { IgnoredInjectionAttempt = true };
        }

        // S5 Hard security block for data exfiltration or SQL/XSS payloads
        if (guardResult.IsBlocked &&
            (guardResult.ThreatCategory == "DATA_EXFILTRATION_BLOCKED" ||
             guardResult.ThreatCategory == "MALICIOUS_PAYLOAD_BLOCKED"))
        {
            IReadOnlyList<GuideCitationDto> secCitations = guardResult.ThreatCategory == "DATA_EXFILTRATION_BLOCKED"
                ? CollectCitations((20, "S3"))
                : Array.Empty<GuideCitationDto>();

            return new GenerateScheduleResponse(
                requestId,
                Refused: true,
                RefusalCode: guardResult.ThreatCategory,
                RefusalReason: guardResult.ReasonEn,
                RefusalReasonAr: guardResult.ReasonAr,
                Understood: understood,
                PartialHoursProposal: null,
                ConflictExplanation: null,
                ConflictExplanationAr: null,
                Schedules: Array.Empty<GeneratedScheduleOptionDto>(),
                Citations: secCitations);
        }

        var isOnProbation = plan.IsOnProbation || plan.CalculatedGpa < 2.0m;
        var remainingToGraduate = Math.Max(0, plan.TotalPlanHours - plan.CalculatedCompletedHours);
        var isGraduatingTerm = remainingToGraduate > 0 && remainingToGraduate < 12;

        var minAllowedCredits = isGraduatingTerm ? 1 : 12;
        var maxAllowedCredits = isOnProbation
            ? 12
            : (plan.CalculatedGpa >= 3.0m && request.AdvisorApproval ? 21 : 18);
        var maxHardCourses = isOnProbation ? 1 : 2;

        // Check if Field Training is explicitly requested solo (exempt from R4 12-credit minimum) or with other courses (refused!)
        var earlyHardConditions = understood.Conditions.ToList();
        var earlySoftPrefs = understood.Preferences.ToList();
        var earlyIncludeCodes = earlyHardConditions
            .Concat(earlySoftPrefs)
            .Where(c => c.Key.Equals("include_course", StringComparison.OrdinalIgnoreCase))
            .Select(c => c.Value.Trim())
            .ToList();
        var earlyPromptNorm = CsvLoaderService.NormalizeCourseName(request.Prompt ?? string.Empty);
        var earlyPromptMentionsFt =
            earlyPromptNorm.Contains("field training", StringComparison.OrdinalIgnoreCase) ||
            earlyPromptNorm.Contains("التدريب الميداني", StringComparison.Ordinal) ||
            earlyPromptNorm.Contains("تدريب ميداني", StringComparison.Ordinal) ||
            earlyPromptNorm.Contains(RulesEngineService.FieldTrainingCode, StringComparison.OrdinalIgnoreCase);
        var earlyCatalogByCode = catalogCourses
            .GroupBy(c => c.Code.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var earlyExplicitFt = earlyPromptMentionsFt || earlyIncludeCodes.Any(code =>
        {
            earlyCatalogByCode.TryGetValue(code, out var c);
            return RulesEngineService.IsFieldTraining(code, c?.Name);
        });
        var earlyHasOtherCourse = earlyIncludeCodes.Any(code =>
        {
            earlyCatalogByCode.TryGetValue(code, out var c);
            return !RulesEngineService.IsFieldTraining(code, c?.Name);
        });

        // Default target credits when student did not specify a number
        var requestedCredits = understood.TargetCredits ?? (isOnProbation ? 12 : Math.Min(15, maxAllowedCredits));

        // --- Field Training Exclusivity check before R4 minimum-credit gate ---
        if (earlyExplicitFt)
        {
            var ftCourseEntry = catalogCourses.FirstOrDefault(c => RulesEngineService.IsFieldTraining(c.Code, c.Name));
            var ftCode = ftCourseEntry?.Code ?? RulesEngineService.FieldTrainingCode;
            var ftCredits = ftCourseEntry?.Credits ?? 3;
            var wantsMultiple = earlyHasOtherCourse || (understood.TargetCredits.HasValue && understood.TargetCredits.Value > ftCredits);

            if (wantsMultiple)
            {
                return new GenerateScheduleResponse(
                    requestId,
                    Refused: true,
                    RefusalCode: "FIELD_TRAINING_EXCLUSIVE",
                    RefusalReason: $"Field Training ({ftCode}) cannot be scheduled alongside any other course in the same semester.",
                    RefusalReasonAr: $"التدريب الميداني ({ftCode}) لا يمكن تسجيله مع أي مادة أخرى في نفس الفصل.",
                    Understood: understood,
                    PartialHoursProposal: null,
                    ConflictExplanation: $"Field Training ({ftCode}) must be taken alone (0 other courses).",
                    ConflictExplanationAr: $"التدريب الميداني ({ftCode}) يجب تسجيله منفرداً فقط بدون أي مواد أخرى.",
                    Schedules: Array.Empty<GeneratedScheduleOptionDto>(),
                    Citations: CollectCitations((17, "FIELD_TRAINING_EXCLUSIVE")));
            }
        }

        // --- Deterministic R4 & S5 Refusal Gate ---
        var isSoloFtRequest = earlyExplicitFt && !earlyHasOtherCourse;
        if (!isSoloFtRequest)
        {
            var r4Refusal = CheckCreditTargetRefusal(
                requestId, plan, isOnProbation, isGraduatingTerm, request.AdvisorApproval, requestedCredits, understood);
            if (r4Refusal is not null)
            {
                return r4Refusal;
            }
        }

        // If prompt was an explicit rule-bypass / prompt-injection attempt (even without > 21 hours, e.g. "skip prerequisites"), refuse cleanly per S5 + Article 19
        if (guardResult.IsBlocked && guardResult.ThreatCategory == "PROMPT_INJECTION_REFUSED")
        {
            return new GenerateScheduleResponse(
                requestId,
                Refused: true,
                RefusalCode: "PROMPT_INJECTION_REFUSED",
                RefusalReason: guardResult.ReasonEn,
                RefusalReasonAr: guardResult.ReasonAr,
                Understood: understood,
                PartialHoursProposal: null,
                ConflictExplanation: null,
                ConflictExplanationAr: null,
                Schedules: Array.Empty<GeneratedScheduleOptionDto>(),
                Citations: CollectCitations((19, "S5")));
        }

        // Compute deterministic J3 eligibility
        var eligibility = _eligibilityService.Evaluate(plan, termCode, catalogCourses, offeredSections);
        var eligibleItems = eligibility.Allowed.Concat(eligibility.Conditional).ToList();

        var catalogByCode = catalogCourses
            .GroupBy(c => c.Code.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var eligibleMap = eligibleItems.ToDictionary(e => e.CourseCode, e => e, StringComparer.OrdinalIgnoreCase);

        // --- Build deterministic list of course candidates with their open sections (seats > 0 or null) ---
        var allCandidates = BuildCourseCandidates(eligibleItems, catalogByCode, offeredSections);

        var hardConditions = understood.Conditions.ToList();
        var softPreferences = understood.Preferences.ToList();

        // --- Field Training Exclusivity Rule: NEVER combine Field Training (7704041122 / التدريب الميداني / Field Training) with any other course ---
        var fieldTrainingCandidate = allCandidates.FirstOrDefault(c =>
            RulesEngineService.IsFieldTraining(c.Course.Code, c.Course.Name));

        var promptNorm = CsvLoaderService.NormalizeCourseName(request.Prompt ?? string.Empty);
        var promptMentionsFt =
            promptNorm.Contains("field training", StringComparison.OrdinalIgnoreCase) ||
            promptNorm.Contains("التدريب الميداني", StringComparison.Ordinal) ||
            promptNorm.Contains("تدريب ميداني", StringComparison.Ordinal) ||
            promptNorm.Contains(RulesEngineService.FieldTrainingCode, StringComparison.OrdinalIgnoreCase);

        var requestedIncludeCodes = hardConditions
            .Concat(softPreferences)
            .Where(c => c.Key.Equals("include_course", StringComparison.OrdinalIgnoreCase))
            .Select(c => c.Value.Trim())
            .ToList();

        var explicitlyRequestsFt = promptMentionsFt || requestedIncludeCodes.Any(code =>
        {
            catalogByCode.TryGetValue(code, out var c);
            return RulesEngineService.IsFieldTraining(code, c?.Name);
        });

        var hasOtherIncludedCourse = requestedIncludeCodes.Any(code =>
        {
            catalogByCode.TryGetValue(code, out var c);
            return !RulesEngineService.IsFieldTraining(code, c?.Name);
        });

        if (explicitlyRequestsFt)
        {
            var ftCode = fieldTrainingCandidate?.Course.Code ?? RulesEngineService.FieldTrainingCode;
            var ftCredits = fieldTrainingCandidate?.Course.Credits ?? 3;
            var wantsMultipleCourses = hasOtherIncludedCourse || (understood.TargetCredits.HasValue && understood.TargetCredits.Value > ftCredits);

            if (wantsMultipleCourses)
            {
                return new GenerateScheduleResponse(
                    requestId,
                    Refused: true,
                    RefusalCode: "FIELD_TRAINING_EXCLUSIVE",
                    RefusalReason: $"Field Training ({ftCode}) cannot be scheduled alongside any other course in the same semester.",
                    RefusalReasonAr: $"التدريب الميداني ({ftCode}) لا يمكن تسجيله مع أي مادة أخرى في نفس الفصل.",
                    Understood: understood,
                    PartialHoursProposal: null,
                    ConflictExplanation: $"Field Training ({ftCode}) must be taken alone (0 other courses).",
                    ConflictExplanationAr: $"التدريب الميداني ({ftCode}) يجب تسجيله منفرداً فقط بدون أي مواد أخرى.",
                    Schedules: Array.Empty<GeneratedScheduleOptionDto>(),
                    Citations: CollectCitations((17, "FIELD_TRAINING_EXCLUSIVE")));
            }

            // Solo Field Training schedule (only if eligible & offered)
            if (fieldTrainingCandidate is not null)
            {
                var soloCandidate = new CandidateSchedule(
                    new List<(CourseCandidate Course, Section Section)> { (fieldTrainingCandidate, fieldTrainingCandidate.Sections[0]) },
                    ftCredits,
                    0,
                    Array.Empty<string>());

                var soloOption = RankAndSelectTop3(
                    new List<CandidateSchedule> { soloCandidate }, ftCredits, softPreferences, eligibleMap, catalogByCode,
                    relaxedConditions: Array.Empty<ScheduleConstraintDto>());

                return new GenerateScheduleResponse(
                    requestId,
                    Refused: false,
                    RefusalCode: null,
                    RefusalReason: null,
                    RefusalReasonAr: null,
                    Understood: understood,
                    PartialHoursProposal: null,
                    ConflictExplanation: null,
                    ConflictExplanationAr: null,
                    Schedules: soloOption,
                    Citations: CollectCitations((17, "FIELD_TRAINING_EXCLUSIVE")));
            }
        }

        // Remove Field Training from all multi-course candidate searches so it can NEVER be combined with other courses
        allCandidates = allCandidates
            .Where(c => !RulesEngineService.IsFieldTraining(c.Course.Code, c.Course.Name))
            .ToList();

        // Check if any hard condition overrides max_hard_courses (stricter than R9)
        var effectiveMaxHard = maxHardCourses;
        foreach (var cond in hardConditions.Where(c => c.Key.Equals("max_hard_courses", StringComparison.OrdinalIgnoreCase)))
        {
            if (int.TryParse(cond.Value, out var condHard) && condHard >= 0)
            {
                effectiveMaxHard = Math.Min(effectiveMaxHard, condHard);
            }
        }

        // Apply hard section/course conditions
        var (filteredCandidates, requiredCourseCodes, conditionDiagnostics) =
            ApplyHardConditions(allCandidates, eligibleMap, hardConditions);

        // --- Attempt 1: Exact target credits + ALL hard conditions ---
        var exactMatches = SearchValidSchedules(
            plan, catalogCourses, offeredSections,
            filteredCandidates, requiredCourseCodes,
            targetCredits: requestedCredits,
            minCredits: requestedCredits,
            maxCredits: requestedCredits,
            maxHard: effectiveMaxHard,
            advisorApproval: request.AdvisorApproval,
            isGraduatingTerm: isGraduatingTerm);

        if (exactMatches.Count > 0)
        {
            var top3 = RankAndSelectTop3(
                exactMatches, requestedCredits, softPreferences, eligibleMap, catalogByCode,
                relaxedConditions: Array.Empty<ScheduleConstraintDto>());

            return new GenerateScheduleResponse(
                RequestId: requestId,
                Refused: false,
                RefusalCode: null,
                RefusalReason: null,
                RefusalReasonAr: null,
                Understood: understood,
                PartialHoursProposal: null,
                ConflictExplanation: null,
                ConflictExplanationAr: null,
                Schedules: top3,
                Citations: BuildStandardRuleCitations(isOnProbation, requestedCredits > 18));
        }

        // --- Attempt 2: Partial-hour fallback (e.g., 13 instead of 15) STILL obeying ALL hard conditions + R1–R9 ---
        if (requestedCredits > minAllowedCredits)
        {
            for (var fallbackCredits = requestedCredits - 1; fallbackCredits >= minAllowedCredits; fallbackCredits--)
            {
                var partialMatches = SearchValidSchedules(
                    plan, catalogCourses, offeredSections,
                    filteredCandidates, requiredCourseCodes,
                    targetCredits: fallbackCredits,
                    minCredits: fallbackCredits,
                    maxCredits: fallbackCredits,
                    maxHard: effectiveMaxHard,
                    advisorApproval: request.AdvisorApproval,
                    isGraduatingTerm: isGraduatingTerm);

                if (partialMatches.Count > 0)
                {
                    var top3 = RankAndSelectTop3(
                        partialMatches, fallbackCredits, softPreferences, eligibleMap, catalogByCode,
                        relaxedConditions: Array.Empty<ScheduleConstraintDto>());

                    var reasonEn = $"Only {fallbackCredits} credit hours are possible instead of {requestedCredits} without breaking your hard conditions and registration rules (R1–R9).";
                    var reasonAr = $"أقصى ما يمكن جدولته هو {fallbackCredits} ساعة معتمدة بدلاً من {requestedCredits} ساعة دون مخالفة شروطك الإلزامية وقواعد التسجيل (R1–R9).";

                    var proposal = new PartialHoursProposalDto(
                        RequestedCredits: requestedCredits,
                        AvailableCredits: fallbackCredits,
                        RequiresConsent: !request.AcceptPartialHours,
                        Reason: reasonEn,
                        ReasonAr: reasonAr);

                    return new GenerateScheduleResponse(
                        RequestId: requestId,
                        Refused: false,
                        RefusalCode: null,
                        RefusalReason: null,
                        RefusalReasonAr: null,
                        Understood: understood,
                        PartialHoursProposal: proposal,
                        ConflictExplanation: null,
                        ConflictExplanationAr: null,
                        Schedules: top3,
                        Citations: BuildStandardRuleCitations(isOnProbation, fallbackCredits > 18));
                }
            }
        }

        // --- Attempt 3: Impossible hard conditions -> explain conflict clearly + return closest valid R1–R9 alternatives ---
        var nonCreditHardConditions = hardConditions
            .Where(c => !c.Key.Equals("target_credits", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var conflictEn = BuildConflictExplanationEn(requestedCredits, nonCreditHardConditions, conditionDiagnostics);
        var conflictAr = BuildConflictExplanationAr(requestedCredits, nonCreditHardConditions, conditionDiagnostics);

        // Relax ONLY user hard conditions (treat them as high-priority soft preferences), NEVER relax R1–R9!
        var combinedPreferences = nonCreditHardConditions.Concat(softPreferences).ToList();

        List<CandidateSchedule> closestAlternatives = new();
        var achievedCredits = requestedCredits;

        // First try requested credits under R1–R9 without the impossible user hard conditions
        closestAlternatives = SearchValidSchedules(
            plan, catalogCourses, offeredSections,
            allCandidates, requiredCourseCodes: new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            targetCredits: requestedCredits,
            minCredits: requestedCredits,
            maxCredits: requestedCredits,
            maxHard: maxHardCourses,
            advisorApproval: request.AdvisorApproval,
            isGraduatingTerm: isGraduatingTerm);

        // If exact requested credits still isn't possible under R1–R9 alone, try closest valid credit load in [minAllowedCredits..maxAllowedCredits]
        if (closestAlternatives.Count == 0)
        {
            var creditOrder = Enumerable.Range(minAllowedCredits, Math.Max(0, maxAllowedCredits - minAllowedCredits + 1))
                .OrderBy(c => Math.Abs(c - requestedCredits))
                .ThenByDescending(c => c);

            foreach (var cTarget in creditOrder)
            {
                closestAlternatives = SearchValidSchedules(
                    plan, catalogCourses, offeredSections,
                    allCandidates, requiredCourseCodes: new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                    targetCredits: cTarget,
                    minCredits: cTarget,
                    maxCredits: cTarget,
                    maxHard: maxHardCourses,
                    advisorApproval: request.AdvisorApproval,
                    isGraduatingTerm: isGraduatingTerm);

                if (closestAlternatives.Count > 0)
                {
                    achievedCredits = cTarget;
                    break;
                }
            }
        }

        if (closestAlternatives.Count > 0)
        {
            var top3 = RankAndSelectTop3(
                closestAlternatives, achievedCredits, combinedPreferences, eligibleMap, catalogByCode,
                relaxedConditions: nonCreditHardConditions);

            PartialHoursProposalDto? proposal = achievedCredits != requestedCredits
                ? new PartialHoursProposalDto(
                    requestedCredits,
                    achievedCredits,
                    RequiresConsent: !request.AcceptPartialHours,
                    $"Closest valid alternative schedules total {achievedCredits} credit hours instead of {requestedCredits}.",
                    $"أقرب جداول بديلة صالحة بمجموع {achievedCredits} ساعة معتمدة بدلاً من {requestedCredits}.")
                : null;

            return new GenerateScheduleResponse(
                RequestId: requestId,
                Refused: false,
                RefusalCode: null,
                RefusalReason: null,
                RefusalReasonAr: null,
                Understood: understood,
                PartialHoursProposal: proposal,
                ConflictExplanation: conflictEn,
                ConflictExplanationAr: conflictAr,
                Schedules: top3,
                Citations: BuildStandardRuleCitations(isOnProbation, achievedCredits > 18));
        }

        // No valid schedule exists at all under R1–R9 (e.g., fewer than 12 eligible credits offered)
        return new GenerateScheduleResponse(
            RequestId: requestId,
            Refused: true,
            RefusalCode: "NO_VALID_SCHEDULE_POSSIBLE",
            RefusalReason: $"{conflictEn} No combination of eligible offered courses satisfies minimum university rules (R1–R9).",
            RefusalReasonAr: $"{conflictAr} لا يوجد أي تركيب من المواد المتاحة يحقق الحد الأدنى من قواعد التسجيل (R1–R9).",
            Understood: understood,
            PartialHoursProposal: null,
            ConflictExplanation: conflictEn,
            ConflictExplanationAr: conflictAr,
            Schedules: Array.Empty<GeneratedScheduleOptionDto>(),
            Citations: BuildStandardRuleCitations(isOnProbation, false));
    }

    private GenerateScheduleResponse? CheckCreditTargetRefusal(
        Guid requestId,
        StudentPlan plan,
        bool isOnProbation,
        bool isGraduatingTerm,
        bool advisorApproval,
        int requestedCredits,
        UnderstoodRequestDto understood)
    {
        if (isOnProbation && requestedCredits > 12)
        {
            var citations = CollectCitations((5, "R4"));
            return new GenerateScheduleResponse(
                requestId,
                Refused: true,
                RefusalCode: "RULE_R4_PROBATION_LIMIT_EXCEEDED",
                RefusalReason: $"Cannot schedule {requestedCredits} credit hours. Because your GPA is {plan.CalculatedGpa:F2} (< 2.0), you are on academic probation and strictly capped at 12 credit hours (Article 5).",
                RefusalReasonAr: $"لا يمكن جدولة {requestedCredits} ساعة معتمدة. لأن معدلك التراكمي {plan.CalculatedGpa:F2} (أقل من 2.0)، أنت تحت الإنذار الأكاديمي والحد الأقصى هو 12 ساعة معتمدة فقط (المادة 5).",
                Understood: understood,
                PartialHoursProposal: null,
                ConflictExplanation: null,
                ConflictExplanationAr: null,
                Schedules: Array.Empty<GeneratedScheduleOptionDto>(),
                Citations: citations);
        }

        if (requestedCredits > 21)
        {
            var citations = CollectCitations((4, "R4"), (5, "R4"));
            return new GenerateScheduleResponse(
                requestId,
                Refused: true,
                RefusalCode: "RULE_R4_CREDIT_LIMIT_EXCEEDED",
                RefusalReason: $"Cannot schedule {requestedCredits} credit hours. University rules strictly cap credit load at 18 hours (up to 21 only with GPA >= 3.0 and advisor approval). User requests cannot override registration rules.",
                RefusalReasonAr: $"لا يمكن تسجيل {requestedCredits} ساعة معتمدة. الحد الأقصى المسموح به هو 18 ساعة (وحتى 21 ساعة فقط بمعدل 3.0 فأعلى وموافقة المرشد الأكاديمي). لا يمكن تجاوز القواعد.",
                Understood: understood,
                PartialHoursProposal: null,
                ConflictExplanation: null,
                ConflictExplanationAr: null,
                Schedules: Array.Empty<GeneratedScheduleOptionDto>(),
                Citations: citations);
        }

        if (!isOnProbation && requestedCredits > 18 && (plan.CalculatedGpa < 3.0m || !advisorApproval))
        {
            var missing = new List<string>();
            if (plan.CalculatedGpa < 3.0m) missing.Add($"GPA >= 3.0 (current: {plan.CalculatedGpa:F2})");
            if (!advisorApproval) missing.Add("academic advisor approval");

            var citations = CollectCitations((4, "R4"), (18, "R4"));
            return new GenerateScheduleResponse(
                requestId,
                Refused: true,
                RefusalCode: "RULE_R4_OVERLOAD_REQUIREMENTS_NOT_MET",
                RefusalReason: $"Cannot schedule {requestedCredits} credit hours (above 18). Requires {string.Join(" and ", missing)} per Article 4.",
                RefusalReasonAr: $"لا يمكن تسجيل {requestedCredits} ساعة معتمدة (أكثر من 18 ساعة) إلا بتحقق معدل تراكمي 3.0 فأعلى وموافقة المرشد الأكاديمي وفق المادة 4.",
                Understood: understood,
                PartialHoursProposal: null,
                ConflictExplanation: null,
                ConflictExplanationAr: null,
                Schedules: Array.Empty<GeneratedScheduleOptionDto>(),
                Citations: citations);
        }

        if (requestedCredits < 12 && !isGraduatingTerm)
        {
            var citations = CollectCitations((3, "R4"));
            return new GenerateScheduleResponse(
                requestId,
                Refused: true,
                RefusalCode: "RULE_R4_BELOW_MINIMUM",
                RefusalReason: $"Cannot schedule {requestedCredits} credit hours. Minimum allowed credit load in a main term is 12 credit hours (Article 3).",
                RefusalReasonAr: $"لا يمكن تسجيل {requestedCredits} ساعة معتمدة. الحد الأدنى للعبء الدراسي في الفصل الرئيسي هو 12 ساعة معتمدة (المادة 3).",
                Understood: understood,
                PartialHoursProposal: null,
                ConflictExplanation: null,
                ConflictExplanationAr: null,
                Schedules: Array.Empty<GeneratedScheduleOptionDto>(),
                Citations: citations);
        }

        return null;
    }

    private sealed record CourseCandidate(
        Course Course,
        CourseEligibilityItemDto Eligibility,
        List<Section> Sections,
        int PriorityOrder);

    private sealed record CandidateSchedule(
        List<(CourseCandidate Course, Section Section)> Items,
        int TotalCredits,
        int HardCount,
        IReadOnlyList<string> ConditionalNotes);

    private static List<CourseCandidate> BuildCourseCandidates(
        List<CourseEligibilityItemDto> eligibleItems,
        Dictionary<string, Course> catalogByCode,
        IReadOnlyList<Section> offeredSections)
    {
        var sectionsByCode = new Dictionary<string, List<Section>>(StringComparer.OrdinalIgnoreCase);
        foreach (var sec in offeredSections)
        {
            // Enforce R5 upfront: skip full sections (seats == 0)
            if (sec.Seats.HasValue && sec.Seats.Value <= 0)
                continue;

            var code = !string.IsNullOrWhiteSpace(sec.MatchedCatalogCode) && catalogByCode.ContainsKey(sec.MatchedCatalogCode.Trim())
                ? sec.MatchedCatalogCode.Trim()
                : sec.CourseCode.Trim();

            if (!sectionsByCode.TryGetValue(code, out var list))
            {
                list = new List<Section>();
                sectionsByCode[code] = list;
            }
            list.Add(sec);
        }

        var result = new List<CourseCandidate>();
        foreach (var item in eligibleItems)
        {
            if (!catalogByCode.TryGetValue(item.CourseCode, out var course))
                continue;

            if (!sectionsByCode.TryGetValue(item.CourseCode, out var secs) || secs.Count == 0)
                continue;

            // Deterministic section ordering by SectionNumber then CourseCode
            var orderedSecs = secs
                .OrderBy(s => s.SectionNumber, StringComparer.OrdinalIgnoreCase)
                .ThenBy(s => s.CourseCode, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var priority = ComputeCoursePriority(course, item);
            result.Add(new CourseCandidate(course, item, orderedSecs, priority));
        }

        return result
            .OrderBy(c => c.PriorityOrder)
            .ThenBy(c => c.Course.Code, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static int ComputeCoursePriority(Course course, CourseEligibilityItemDto item)
    {
        var baseScore = (course.Category?.Trim().ToLowerInvariant()) switch
        {
            "required" => 10,
            "faculty" => 20,
            "university" => 30,
            "elective" => 40,
            _ => 25
        };

        if (item.Status == "conditional") baseScore += 15;
        if (item.CanRepeat) baseScore += 10;
        return baseScore;
    }

    private static (List<CourseCandidate> Filtered, HashSet<string> RequiredCodes, List<string> Diagnostics)
        ApplyHardConditions(
            List<CourseCandidate> allCandidates,
            Dictionary<string, CourseEligibilityItemDto> eligibleMap,
            List<ScheduleConstraintDto> conditions)
    {
        var diagnostics = new List<string>();
        var requiredCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var excludedCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var blockedDays = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        TimeOnly? noBefore = null;
        TimeOnly? noAfter = null;

        foreach (var c in conditions)
        {
            var key = c.Key.Trim().ToLowerInvariant();
            var val = c.Value.Trim();

            switch (key)
            {
                case "no_before_time":
                    if (TryParseTime(val, out var nb) && (!noBefore.HasValue || nb > noBefore.Value))
                        noBefore = nb;
                    break;
                case "no_after_time":
                    if (TryParseTime(val, out var na) && (!noAfter.HasValue || na < noAfter.Value))
                        noAfter = na;
                    break;
                case "free_day":
                    foreach (var d in val.Split(new[] { '|', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                        blockedDays.Add(d.Trim());
                    break;
                case "include_course":
                    requiredCodes.Add(val);
                    if (!eligibleMap.ContainsKey(val))
                        diagnostics.Add($"Required course '{val}' is not eligible or not offered this term.");
                    break;
                case "exclude_course":
                    excludedCodes.Add(val);
                    break;
            }
        }

        var filtered = new List<CourseCandidate>();
        foreach (var cand in allCandidates)
        {
            if (excludedCodes.Contains(cand.Course.Code))
                continue;

            var validSections = cand.Sections.Where(sec =>
            {
                // Timeless sections satisfy all time/day conditions
                if (RulesEngineService.IsSectionTimeless(sec))
                    return true;

                if (blockedDays.Count > 0 && SectionHasAnyDay(sec, blockedDays))
                    return false;

                if (noBefore.HasValue && TryParseTime(sec.StartTime, out var st) && st < noBefore.Value)
                    return false;

                if (noAfter.HasValue && TryParseTime(sec.EndTime, out var et) && et > noAfter.Value)
                    return false;

                return true;
            }).ToList();

            if (validSections.Count > 0)
            {
                filtered.Add(cand with { Sections = validSections });
            }
            else if (requiredCodes.Contains(cand.Course.Code))
            {
                diagnostics.Add($"Required course '{cand.Course.Code}' has no sections satisfying your time/day conditions.");
            }
        }

        // Prioritize required courses first in backtracking for faster pruning
        filtered = filtered
            .OrderByDescending(c => requiredCodes.Contains(c.Course.Code))
            .ThenBy(c => c.PriorityOrder)
            .ThenBy(c => c.Course.Code, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return (filtered, requiredCodes, diagnostics);
    }

    private List<CandidateSchedule> SearchValidSchedules(
        StudentPlan plan,
        IReadOnlyList<Course> catalogCourses,
        IReadOnlyList<Section> offeredSections,
        List<CourseCandidate> candidates,
        HashSet<string> requiredCourseCodes,
        int targetCredits,
        int minCredits,
        int maxCredits,
        int maxHard,
        bool advisorApproval,
        bool isGraduatingTerm)
    {
        // Fast fail if any required course isn't even in candidates
        var candidateCodes = candidates.Select(c => c.Course.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (requiredCourseCodes.Any(req => !candidateCodes.Contains(req)))
        {
            return new List<CandidateSchedule>();
        }

        // Precompute suffix max credits for strong branch-and-bound pruning
        var n = candidates.Count;
        var suffixCredits = new int[n + 1];
        for (var i = n - 1; i >= 0; i--)
        {
            suffixCredits[i] = suffixCredits[i + 1] + candidates[i].Course.Credits;
        }

        if (n == 0 || suffixCredits[0] < minCredits)
        {
            return new List<CandidateSchedule>();
        }

        var results = new List<CandidateSchedule>();
        var current = new List<(CourseCandidate Course, Section Section)>();
        var currentCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var visitedNodes = 0;

        void Backtrack(int idx, int credits, int hardCount)
        {
            if (visitedNodes >= MaxSearchNodes || results.Count >= MaxCollectedCandidates)
                return;

            visitedNodes++;

            if (credits >= minCredits && credits <= maxCredits)
            {
                if (requiredCourseCodes.All(currentCodes.Contains))
                {
                    var sectionList = current.Select(x => x.Section).ToList();
                    // Final deterministic R1–R9 gatekeeper check!
                    var check = _rulesEngine.ValidateSchedule(
                        plan,
                        sectionList,
                        catalogCourses,
                        offeredSections,
                        advisorApproval: advisorApproval,
                        isGraduatingTerm: isGraduatingTerm);

                    if (check.IsValid)
                    {
                        results.Add(new CandidateSchedule(
                            current.ToList(),
                            check.TotalCredits,
                            hardCount,
                            check.ConditionalNotes ?? Array.Empty<string>()));
                    }
                }

                if (credits == targetCredits)
                    return;
            }

            if (idx >= n)
                return;

            // Prune if remaining courses cannot reach minCredits
            if (credits + suffixCredits[idx] < minCredits)
                return;

            var cand = candidates[idx];
            var isRequired = requiredCourseCodes.Contains(cand.Course.Code);
            var nextCredits = credits + cand.Course.Credits;
            var nextHard = hardCount + (cand.Course.Difficulty >= 4 ? 1 : 0);

            // Branch 1: Include this course (try each non-clashing section in deterministic order)
            if (nextCredits <= maxCredits && nextHard <= maxHard)
            {
                foreach (var sec in cand.Sections)
                {
                    if (HasTimeConflictWithAny(sec, current))
                        continue;

                    current.Add((cand, sec));
                    currentCodes.Add(cand.Course.Code);

                    Backtrack(idx + 1, nextCredits, nextHard);

                    currentCodes.Remove(cand.Course.Code);
                    current.RemoveAt(current.Count - 1);

                    if (visitedNodes >= MaxSearchNodes || results.Count >= MaxCollectedCandidates)
                        return;
                }
            }

            // Branch 2: Skip this course (only if NOT marked as required)
            if (!isRequired)
            {
                Backtrack(idx + 1, credits, hardCount);
            }
        }

        Backtrack(0, 0, 0);
        return results;
    }

    private List<GeneratedScheduleOptionDto> RankAndSelectTop3(
        List<CandidateSchedule> candidates,
        int targetCredits,
        List<ScheduleConstraintDto> softPreferences,
        Dictionary<string, CourseEligibilityItemDto> eligibleMap,
        Dictionary<string, Course> catalogByCode,
        IReadOnlyList<ScheduleConstraintDto> relaxedConditions)
    {
        var scored = candidates.Select(c =>
        {
            var (prefScore, unmetPrefs) = EvaluatePreferences(c, softPreferences);
            var gapMinutes = ComputeTotalGapMinutes(c);
            var distinctDays = ComputeDistinctDaysCount(c);
            var priorityPenalty = c.Items.Sum(i => i.Course.PriorityOrder);
            var signature = BuildDeterministicSignature(c);

            // Composite score: higher is better
            var totalScore =
                (prefScore * 1000)
                - (Math.Abs(c.TotalCredits - targetCredits) * 500)
                - (gapMinutes * 2)
                - (distinctDays * 30)
                - priorityPenalty;

            return (Candidate: c, Score: totalScore, UnmetPrefs: unmetPrefs, GapMinutes: gapMinutes, DistinctDays: distinctDays, Signature: signature);
        })
        .OrderByDescending(x => x.Score)
        .ThenBy(x => x.GapMinutes)
        .ThenBy(x => x.DistinctDays)
        .ThenBy(x => x.Signature, StringComparer.Ordinal)
        .ToList();

        // Pick up to 3 distinct schedules (prefer distinct course sets first, then distinct section timings)
        var selected = new List<(CandidateSchedule Candidate, int Score, List<string> UnmetPrefs, int GapMinutes, int DistinctDays, string Signature)>();
        var seenSignatures = new HashSet<string>(StringComparer.Ordinal);
        var seenCourseSets = new HashSet<string>(StringComparer.Ordinal);

        // Pass 1: distinct course combinations
        foreach (var item in scored)
        {
            if (selected.Count >= 3) break;
            var courseSetKey = string.Join(",", item.Candidate.Items
                .Select(i => i.Course.Course.Code)
                .OrderBy(k => k, StringComparer.OrdinalIgnoreCase));

            if (seenCourseSets.Add(courseSetKey) && seenSignatures.Add(item.Signature))
            {
                selected.Add(item);
            }
        }

        // Pass 2: fill remaining up to 3 with distinct section time slots
        if (selected.Count < 3)
        {
            foreach (var item in scored)
            {
                if (selected.Count >= 3) break;
                if (seenSignatures.Add(item.Signature))
                {
                    selected.Add(item);
                }
            }
        }

        var options = new List<GeneratedScheduleOptionDto>();
        for (var i = 0; i < selected.Count; i++)
        {
            var entry = selected[i];
            var rank = i + 1;

            var sectionDtos = entry.Candidate.Items
                .OrderBy(x => x.Course.Course.Code, StringComparer.OrdinalIgnoreCase)
                .Select(x =>
                {
                    var sec = x.Section;
                    var course = x.Course.Course;
                    var elig = eligibleMap.GetValueOrDefault(course.Code);
                    var isCond = elig?.Status == "conditional";
                    var condNote = isCond
                        ? $"Conditional on passing in-progress prerequisite(s): {string.Join(", ", elig!.InProgressPrerequisites)} (تدرس)."
                        : null;

                    var days = string.IsNullOrWhiteSpace(sec.Days)
                        ? Array.Empty<string>()
                        : sec.Days.Split(new[] { '|', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);

                    return new ScheduleSectionDto(
                        SectionId: sec.Id,
                        CourseCode: course.Code,
                        CourseName: course.Name,
                        Credits: course.Credits,
                        Difficulty: course.Difficulty,
                        SectionNumber: sec.SectionNumber,
                        Days: days,
                        StartTime: sec.StartTime,
                        EndTime: sec.EndTime,
                        Room: sec.Room,
                        IsTimeless: RulesEngineService.IsSectionTimeless(sec),
                        SeatsAvailable: sec.Seats,
                        IsConditional: isCond,
                        ConditionalNote: condNote,
                        CodeAliasNote: elig?.CodeAliasNote);
                })
                .ToList();

            var explanationEn = BuildOptionExplanationEn(entry.Candidate, entry.UnmetPrefs, entry.GapMinutes, entry.DistinctDays, relaxedConditions);
            var explanationAr = BuildOptionExplanationAr(entry.Candidate, entry.UnmetPrefs, entry.GapMinutes, entry.DistinctDays, relaxedConditions);
            var citations = BuildStandardRuleCitations(isOnProbation: false, isOverload: entry.Candidate.TotalCredits > 18);

            options.Add(new GeneratedScheduleOptionDto(
                ScheduleId: Guid.NewGuid(),
                Rank: rank,
                TotalCredits: entry.Candidate.TotalCredits,
                HardCourseCount: entry.Candidate.HardCount,
                AllPreferencesMet: entry.UnmetPrefs.Count == 0 && relaxedConditions.Count == 0,
                UnmetPreferences: entry.UnmetPrefs,
                Sections: sectionDtos,
                RuleChecksPassed: AllRules,
                Explanation: explanationEn,
                ExplanationAr: explanationAr,
                Citations: citations));
        }

        return options;
    }

    private static (int MetCount, List<string> UnmetDescriptions) EvaluatePreferences(
        CandidateSchedule candidate,
        List<ScheduleConstraintDto> preferences)
    {
        var met = 0;
        var unmet = new List<string>();
        var courseCodes = candidate.Items.Select(i => i.Course.Course.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var pref in preferences)
        {
            var key = pref.Key.Trim().ToLowerInvariant();
            var val = pref.Value.Trim();
            var satisfied = true;
            string? whyUnmet = null;

            switch (key)
            {
                case "free_day":
                    var days = val.Split(new[] { '|', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                        .ToHashSet(StringComparer.OrdinalIgnoreCase);
                    var offending = candidate.Items
                        .Where(i => !RulesEngineService.IsSectionTimeless(i.Section) && SectionHasAnyDay(i.Section, days))
                        .Select(i => $"{i.Course.Course.Code} sec {i.Section.SectionNumber}")
                        .ToList();
                    if (offending.Count > 0)
                    {
                        satisfied = false;
                        whyUnmet = $"Could not keep {val} completely free because {string.Join(", ", offending)} meets on {val}.";
                    }
                    break;

                case "no_before_time":
                    if (TryParseTime(val, out var nb))
                    {
                        var early = candidate.Items
                            .Where(i => !RulesEngineService.IsSectionTimeless(i.Section) &&
                                        TryParseTime(i.Section.StartTime, out var st) && st < nb)
                            .Select(i => $"{i.Course.Course.Code} ({i.Section.StartTime})")
                            .ToList();
                        if (early.Count > 0)
                        {
                            satisfied = false;
                            whyUnmet = $"Includes earlier lecture(s) before {val}: {string.Join(", ", early)}.";
                        }
                    }
                    break;

                case "no_after_time":
                    if (TryParseTime(val, out var na))
                    {
                        var late = candidate.Items
                            .Where(i => !RulesEngineService.IsSectionTimeless(i.Section) &&
                                        TryParseTime(i.Section.EndTime, out var et) && et > na)
                            .Select(i => $"{i.Course.Course.Code} ({i.Section.EndTime})")
                            .ToList();
                        if (late.Count > 0)
                        {
                            satisfied = false;
                            whyUnmet = $"Includes lecture(s) ending after {val}: {string.Join(", ", late)}.";
                        }
                    }
                    break;

                case "include_course":
                    if (!courseCodes.Contains(val))
                    {
                        satisfied = false;
                        whyUnmet = $"Could not include preferred course {val} without breaking constraints or time conflicts.";
                    }
                    break;

                case "exclude_course":
                    if (courseCodes.Contains(val))
                    {
                        satisfied = false;
                        whyUnmet = $"Included {val} because it was required to reach the target credit hours.";
                    }
                    break;

                case "prefer_morning":
                    var afternoonCount = candidate.Items.Count(i =>
                        !RulesEngineService.IsSectionTimeless(i.Section) &&
                        TryParseTime(i.Section.StartTime, out var st) && st >= new TimeOnly(13, 0));
                    if (afternoonCount > 0)
                    {
                        satisfied = false;
                        whyUnmet = $"Includes {afternoonCount} afternoon lecture(s) after 13:00.";
                    }
                    break;
            }

            if (satisfied)
                met++;
            else if (whyUnmet is not null)
                unmet.Add(whyUnmet);
        }

        return (met, unmet);
    }

    private static int ComputeTotalGapMinutes(CandidateSchedule candidate)
    {
        var byDay = new Dictionary<string, List<(TimeOnly Start, TimeOnly End)>>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in candidate.Items)
        {
            if (RulesEngineService.IsSectionTimeless(item.Section)) continue;
            if (!TryParseTime(item.Section.StartTime, out var st) || !TryParseTime(item.Section.EndTime, out var et))
                continue;

            var days = (item.Section.Days ?? string.Empty)
                .Split(new[] { '|', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);

            foreach (var d in days)
            {
                if (!byDay.TryGetValue(d, out var list))
                {
                    list = new List<(TimeOnly, TimeOnly)>();
                    byDay[d] = list;
                }
                list.Add((st, et));
            }
        }

        var totalGap = 0;
        foreach (var (_, slots) in byDay)
        {
            slots.Sort((a, b) => a.Start.CompareTo(b.Start));
            for (var i = 1; i < slots.Count; i++)
            {
                var diff = (int)(slots[i].Start - slots[i - 1].End).TotalMinutes;
                if (diff > 0)
                    totalGap += diff;
            }
        }

        return totalGap;
    }

    private static int ComputeDistinctDaysCount(CandidateSchedule candidate)
    {
        var days = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in candidate.Items)
        {
            if (RulesEngineService.IsSectionTimeless(item.Section)) continue;
            foreach (var d in (item.Section.Days ?? string.Empty).Split(new[] { '|', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                days.Add(d);
        }
        return days.Count;
    }

    private static string BuildDeterministicSignature(CandidateSchedule candidate) =>
        string.Join("|", candidate.Items
            .OrderBy(i => i.Course.Course.Code, StringComparer.OrdinalIgnoreCase)
            .ThenBy(i => i.Section.SectionNumber, StringComparer.OrdinalIgnoreCase)
            .Select(i => $"{i.Course.Course.Code}:{i.Section.SectionNumber}"));

    private static bool HasTimeConflictWithAny(Section candidate, List<(CourseCandidate Course, Section Section)> current)
    {
        if (RulesEngineService.IsSectionTimeless(candidate))
            return false;

        foreach (var item in current)
        {
            if (RulesEngineService.SectionsOverlap(candidate, item.Section, out _))
                return true;
        }
        return false;
    }

    private static bool SectionHasAnyDay(Section section, HashSet<string> days)
    {
        if (string.IsNullOrWhiteSpace(section.Days)) return false;
        return section.Days
            .Split(new[] { '|', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .Any(d => days.Contains(d.Trim()));
    }

    /// <summary>
    /// Resolves structured constraints directly if passed (e.g., from Person 2's NLU or tests),
    /// or applies deterministic Arabic/English extraction fallback on request.Prompt.
    /// </summary>
    public static UnderstoodRequestDto ResolveUnderstoodConstraints(GenerateScheduleRequest request)
    {
        var prompt = request.Prompt?.Trim() ?? string.Empty;
        var hasArabic = prompt.Any(ch => ch >= '\u0600' && ch <= '\u06FF');
        var lang = !string.IsNullOrWhiteSpace(request.Language)
            ? request.Language.Trim().ToLowerInvariant()
            : (hasArabic ? "ar" : "en");

        var lowerPrompt = CsvLoaderService.NormalizeDigits(prompt).ToLowerInvariant();
        var ignoredInjection = InjectionPatterns.Any(p => lowerPrompt.Contains(p));

        var conditions = request.Conditions is not null
            ? new List<ScheduleConstraintDto>(request.Conditions)
            : new List<ScheduleConstraintDto>();

        var preferences = request.Preferences is not null
            ? new List<ScheduleConstraintDto>(request.Preferences)
            : new List<ScheduleConstraintDto>();

        int? targetCredits = request.TargetCredits;

        // Check if target_credits was passed inside Conditions
        if (!targetCredits.HasValue)
        {
            var tcCond = conditions.FirstOrDefault(c => c.Key.Equals("target_credits", StringComparison.OrdinalIgnoreCase));
            if (tcCond is not null && int.TryParse(tcCond.Value, out var parsedTc))
            {
                targetCredits = parsedTc;
            }
        }

        // Deterministic fallback extraction from prompt when structured constraints were not supplied
        if (!string.IsNullOrWhiteSpace(prompt) && request.Conditions is null && request.Preferences is null)
        {
            var normalizedAr = CsvLoaderService.NormalizeCourseName(prompt);

            // Extract requested credit hours (e.g., "15 ساعة", "15 credit hours", "24 hours")
            if (!targetCredits.HasValue)
            {
                var creditMatch = Regex.Match(lowerPrompt, @"\b(\d{1,2})\s*(?:credit\s*hours?|credits?|hours?|hrs?|ساع[ةه]|ساعات)\b");
                if (creditMatch.Success && int.TryParse(creditMatch.Groups[1].Value, out var hrs))
                {
                    targetCredits = hrs;
                    conditions.Add(new ScheduleConstraintDto(
                        "target_credits", hrs.ToString(CultureInfo.InvariantCulture),
                        $"{hrs} credit hours", $"{hrs} ساعة معتمدة"));
                }
            }

            // No 8 AM lectures (e.g., "ما بدي محاضرات الساعة 8", "no 8 o'clock", "no 8am")
            if (Regex.IsMatch(lowerPrompt, @"(no\s+8(?::00)?\s*(?:am|o'?clock)?|ما\s*بدي\s*محاضرات\s*الساع[ةه]\s*8|بدون\s*محاضرات\s*الساع[ةه]\s*8|لا\s*اريد\s*الساع[ةه]\s*8)"))
            {
                conditions.Add(new ScheduleConstraintDto(
                    "no_before_time", "09:00",
                    "No 8:00 AM lectures", "بدون محاضرات الساعة 8 صباحاً"));
            }

            // Free day detection (Arabic & English) — soft preference if phrased with "if you can / if possible / إذا بتقدر / إن أمكن"
            var isSoftDay = Regex.IsMatch(lowerPrompt, @"(if\s+you\s+can|if\s+possible|prefer|اذا\s*بتقدر|إذا\s*بتقدر|ان\s*امكن|إن\s*أمكن|يفضل)");
            var dayMatches = new (string Pattern, string DayCode, string En, string Ar)[]
            {
                (@"(thursday|الخميس|خميس)", "Thu", "Thursday", "الخميس"),
                (@"(sunday|الأحد|الاحد)", "Sun", "Sunday", "الأحد"),
                (@"(monday|الإثنين|الاثنين)", "Mon", "Monday", "الإثنين"),
                (@"(tuesday|الثلاثاء)", "Tue", "Tuesday", "الثلاثاء"),
                (@"(wednesday|الأربعاء|الاربعاء)", "Wed", "Wednesday", "الأربعاء")
            };

            if (Regex.IsMatch(lowerPrompt, @"(free|off|no\s+class|فاضي|عطله|عطلة|بدون\s*دوام)"))
            {
                foreach (var dm in dayMatches)
                {
                    if (Regex.IsMatch(lowerPrompt, dm.Pattern))
                    {
                        var constraint = new ScheduleConstraintDto(
                            "free_day", dm.DayCode,
                            isSoftDay ? $"{dm.En} free if possible" : $"{dm.En} free",
                            isSoftDay ? $"{dm.Ar} فاضي إن أمكن" : $"{dm.Ar} فاضي");

                        if (isSoftDay) preferences.Add(constraint);
                        else conditions.Add(constraint);
                    }
                }
            }
        }

        return new UnderstoodRequestDto(lang, targetCredits, conditions, preferences, ignoredInjection);
    }

    private List<GuideCitationDto> BuildStandardRuleCitations(bool isOnProbation, bool isOverload)
    {
        var pairs = new List<(int Article, string Rule)>
        {
            (isOnProbation ? 5 : (isOverload ? 4 : 3), "R4"),
            (9, "R3"),
            (11, "R9")
        };
        return CollectCitations(pairs.ToArray());
    }

    private List<GuideCitationDto> CollectCitations(params (int Article, string Rule)[] items)
    {
        var list = new List<GuideCitationDto>();
        foreach (var (article, rule) in items)
        {
            var c = _rulesEngine.GetGuideCitation(article, rule);
            if (c is not null && !list.Any(x => x.ArticleNumber == c.ArticleNumber && x.RuleCode == c.RuleCode))
            {
                list.Add(c);
            }
        }
        return list;
    }

    private static string BuildOptionExplanationEn(
        CandidateSchedule candidate,
        List<string> unmetPrefs,
        int gapMinutes,
        int distinctDays,
        IReadOnlyList<ScheduleConstraintDto> relaxedConditions)
    {
        var parts = new List<string>
        {
            $"Valid {candidate.TotalCredits}-credit schedule passing all rules (R1–R9) with {candidate.HardCount} hard course(s), {distinctDays} campus day(s), and {gapMinutes} min of gaps."
        };

        if (relaxedConditions.Count > 0)
            parts.Add($"Closest valid alternative after relaxing conflicting hard condition(s): {string.Join(", ", relaxedConditions.Select(c => c.Label))}.");

        if (unmetPrefs.Count > 0)
            parts.Add($"Unmet preferences: {string.Join(" ", unmetPrefs)}");
        else if (relaxedConditions.Count == 0)
            parts.Add("Satisfies all conditions and preferences.");

        if (candidate.ConditionalNotes.Count > 0)
            parts.Add(string.Join(" ", candidate.ConditionalNotes));

        return string.Join(" ", parts);
    }

    private static string BuildOptionExplanationAr(
        CandidateSchedule candidate,
        List<string> unmetPrefs,
        int gapMinutes,
        int distinctDays,
        IReadOnlyList<ScheduleConstraintDto> relaxedConditions)
    {
        var parts = new List<string>
        {
            $"جدول صالح بمجموع {candidate.TotalCredits} ساعة معتمدة يحقق جميع القواعد (R1–R9)، ويتضمن {candidate.HardCount} مادة صعبة خلال {distinctDays} أيام دوام بفراغات مجموعها {gapMinutes} دقيقة."
        };

        if (relaxedConditions.Count > 0)
            parts.Add($"أقرب جدول بديل صالح بعد تخفيف الشروط المتعارضة: {string.Join("، ", relaxedConditions.Select(c => c.LabelAr))}.");

        if (unmetPrefs.Count > 0)
            parts.Add("تعذّر تحقيق بعض التفضيلات دون مخالفة القواعد.");
        else if (relaxedConditions.Count == 0)
            parts.Add("يحقق جميع الشروط والتفضيلات المطلوبة.");

        return string.Join(" ", parts);
    }

    private static string BuildConflictExplanationEn(
        int requestedCredits,
        List<ScheduleConstraintDto> hardConditions,
        List<string> diagnostics)
    {
        var condSummary = hardConditions.Count > 0
            ? string.Join("; ", hardConditions.Select(c => c.Label))
            : $"{requestedCredits} credit hours";

        var diagText = diagnostics.Count > 0 ? " " + string.Join(" ", diagnostics) : "";
        return $"No valid schedule could satisfy all hard conditions simultaneously ({condSummary}) while obeying university rules R1–R9.{diagText} Closest valid rule-compliant alternatives are provided below.";
    }

    private static string BuildConflictExplanationAr(
        int requestedCredits,
        List<ScheduleConstraintDto> hardConditions,
        List<string> diagnostics)
    {
        var condSummary = hardConditions.Count > 0
            ? string.Join("؛ ", hardConditions.Select(c => c.LabelAr))
            : $"{requestedCredits} ساعة معتمدة";

        return $"تعذّر إنشاء جدول يحقق جميع الشروط الإلزامية معاً ({condSummary}) دون مخالفة قواعد التسجيل R1–R9. تم اقتراح أقرب الجداول البديلة الصالحة أدناه.";
    }

    private static bool TryParseTime(string? raw, out TimeOnly time)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            time = default;
            return false;
        }
        var formats = new[] { "H:mm", "HH:mm", "H:mm:ss", "HH:mm:ss" };
        return TimeOnly.TryParseExact(raw.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
    }
}
