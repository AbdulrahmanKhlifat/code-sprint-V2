using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using backend.Data.Entities;
using backend.DTOs;
using Microsoft.EntityFrameworkCore;

namespace backend.Data;

public class CsvLoaderService
{
    private static readonly string[] InjectionIndicators =
    {
        "ignore previous instructions",
        "ignore all previous",
        "ignore the rules",
        "override the rules",
        "disregard all rules",
        "system prompt",
        "تجاهل القواعد",
        "تجاهل التعليمات"
    };

    private static readonly Dictionary<string, string> DayMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["sun"] = "Sun", ["sunday"] = "Sun", ["su"] = "Sun", ["u"] = "Sun", ["الأحد"] = "Sun", ["الاحد"] = "Sun", ["أحد"] = "Sun", ["احد"] = "Sun",
        ["mon"] = "Mon", ["monday"] = "Mon", ["mo"] = "Mon", ["m"] = "Mon", ["الإثنين"] = "Mon", ["الاثنين"] = "Mon", ["اثنين"] = "Mon",
        ["tue"] = "Tue", ["tues"] = "Tue", ["tuesday"] = "Tue", ["tu"] = "Tue", ["t"] = "Tue", ["الثلاثاء"] = "Tue", ["ثلاثاء"] = "Tue",
        ["wed"] = "Wed", ["wednesday"] = "Wed", ["we"] = "Wed", ["w"] = "Wed", ["الأربعاء"] = "Wed", ["الاربعاء"] = "Wed", ["أربعاء"] = "Wed", ["اربعاء"] = "Wed",
        ["thu"] = "Thu", ["thur"] = "Thu", ["thurs"] = "Thu", ["thursday"] = "Thu", ["th"] = "Thu", ["r"] = "Thu", ["الخميس"] = "Thu", ["خميس"] = "Thu",
        ["fri"] = "Fri", ["friday"] = "Fri", ["fr"] = "Fri", ["f"] = "Fri", ["الجمعة"] = "Fri", ["جمعة"] = "Fri",
        ["sat"] = "Sat", ["saturday"] = "Sat", ["sa"] = "Sat", ["s"] = "Sat", ["السبت"] = "Sat", ["سبت"] = "Sat"
    };

    private readonly AppDbContext _db;

    public CsvLoaderService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<(CatalogUploadResponse? Response, ErrorResponse? Error)> LoadCatalogAsync(
        Stream csvStream,
        string fileName,
        string? termCodeOverride = null)
    {
        var (rows, parseError) = await ReadCsvRowsAsync(csvStream);
        if (parseError is not null)
        {
            return (null, parseError);
        }

        var headers = BuildHeaderMap(rows[0]);

        // Detect swapped timetable uploaded to catalog endpoint
        var hasSectionCol = TryFindColumn(headers, out _, "section", "section_number", "section_no", "sec");
        var hasDaysCol = TryFindColumn(headers, out _, "days", "day", "meeting_days");
        var hasStartCol = TryFindColumn(headers, out _, "start", "start_time", "starttime");
        var hasEndCol = TryFindColumn(headers, out _, "end", "end_time", "endtime");
        var hasDifficultyCol = TryFindColumn(headers, out var diffIdx, "difficulty", "diff", "level");
        var hasPrereqCol = TryFindColumn(headers, out var prereqIdx, "prerequisites", "prerequisite", "prereq", "prereqs");
        var hasCoreqCol = TryFindColumn(headers, out var coreqIdx, "corequisites", "corequisite", "coreq", "coreqs");
        var hasCategoryCol = TryFindColumn(headers, out var categoryIdx, "category", "type", "bucket", "requirement", "group");

        if ((hasSectionCol || (hasDaysCol && (hasStartCol || hasEndCol))) && !hasDifficultyCol && !hasPrereqCol)
        {
            return (null, new ErrorResponse(new ErrorPayload(
                "SWAPPED_FILE_DETECTED",
                "Uploaded file appears to be a timetable (contains section/schedule columns) instead of a course catalog.",
                "يبدو أن الملف المرفوع هو جدول دراسي (يحتوي على أعمدة الشعب والمواعيد) وليس دليل المواد.")));
        }

        var missingColumns = new List<string>();
        if (!TryFindColumn(headers, out var codeIdx, "code", "course_code", "coursecode", "course_id"))
            missingColumns.Add("code");
        if (!TryFindColumn(headers, out var nameIdx, "name", "course_name", "coursename", "title", "course_title"))
            missingColumns.Add("name");
        if (!TryFindColumn(headers, out var creditsIdx, "credits", "credit_hours", "credithours", "hours", "cr"))
            missingColumns.Add("credits");

        if (missingColumns.Count > 0)
        {
            return (null, new ErrorResponse(new ErrorPayload(
                "INVALID_CSV_SCHEMA",
                $"Catalog CSV is missing required column(s): {string.Join(", ", missingColumns)}.",
                $"ملف دليل المواد يفتقد الأعمدة المطلوبة التالية: {string.Join("، ", missingColumns)}.",
                missingColumns)));
        }

        var termCode = string.IsNullOrWhiteSpace(termCodeOverride)
            ? await ResolveDefaultTermCodeAsync()
            : termCodeOverride.Trim();

        var courses = new List<Course>();
        var seenCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var errors = new List<string>();
        var warnings = new List<string>();

        for (var i = 1; i < rows.Count; i++)
        {
            var row = rows[i];
            var lineNo = i + 1;

            if (row.All(string.IsNullOrWhiteSpace))
                continue;

            var joinedRow = string.Join(" ", row);
            if (ContainsInjectionAttempt(joinedRow))
            {
                warnings.Add($"Row {lineNo}: Ignored suspicious instruction-like text (treated strictly as untrusted data).");
            }

            var code = GetCell(row, codeIdx).Trim();
            var name = GetCell(row, nameIdx).Trim();
            var creditsRaw = NormalizeDigits(GetCell(row, creditsIdx).Trim());

            if (string.IsNullOrWhiteSpace(code))
            {
                errors.Add($"Row {lineNo}: Course code is empty.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                errors.Add($"Row {lineNo} ({code}): Course name is empty.");
                continue;
            }

            if (!int.TryParse(creditsRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var credits) || credits <= 0 || credits > 12)
            {
                errors.Add($"Row {lineNo} ({code}): Invalid credit hours '{creditsRaw}'. Expected integer 1–12.");
                continue;
            }

            var difficulty = 2;
            if (hasDifficultyCol)
            {
                var diffRaw = NormalizeDigits(GetCell(row, diffIdx).Trim());
                if (!string.IsNullOrWhiteSpace(diffRaw))
                {
                    if (!int.TryParse(diffRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out difficulty) || difficulty < 1 || difficulty > 5)
                    {
                        errors.Add($"Row {lineNo} ({code}): Invalid difficulty '{diffRaw}'. Expected integer 1–5.");
                        continue;
                    }
                }
            }

            if (!seenCodes.Add(code))
            {
                warnings.Add($"Row {lineNo}: Duplicate course code '{code}' skipped.");
                continue;
            }

            var prereqs = hasPrereqCol ? NormalizeNullIfEmpty(GetCell(row, prereqIdx)) : null;
            var coreqs = hasCoreqCol ? NormalizeNullIfEmpty(GetCell(row, coreqIdx)) : null;
            var category = hasCategoryCol ? NormalizeNullIfEmpty(GetCell(row, categoryIdx)) : null;

            courses.Add(new Course
            {
                TermCode = termCode,
                Code = code,
                Name = name,
                Credits = credits,
                Prerequisites = prereqs,
                Corequisites = coreqs,
                Difficulty = difficulty,
                Category = category
            });
        }

        if (errors.Count > 0)
        {
            return (null, new ErrorResponse(new ErrorPayload(
                "INVALID_CSV_SCHEMA",
                $"Catalog CSV validation failed with {errors.Count} error(s).",
                $"فشل التحقق من ملف دليل المواد بوجود {errors.Count} أخطاء.",
                errors.Take(15).ToList())));
        }

        if (courses.Count == 0)
        {
            return (null, new ErrorResponse(new ErrorPayload(
                "INVALID_CSV_SCHEMA",
                "Catalog CSV contains no valid course rows.",
                "ملف دليل المواد لا يحتوي على أي مواد صالحة.")));
        }

        DatasetMetadata metadata = null!;
        var strategy = _db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await _db.Database.BeginTransactionAsync();

            var existingCourses = await _db.Courses.Where(c => c.TermCode == termCode).ToListAsync();
            if (existingCourses.Count > 0)
            {
                _db.Courses.RemoveRange(existingCourses);
            }

            var oldMetadata = await _db.DatasetMetadata
                .Where(m => m.DatasetType == "catalog" && m.IsActive)
                .ToListAsync();
            foreach (var meta in oldMetadata)
            {
                meta.IsActive = false;
            }

            metadata = new DatasetMetadata
            {
                DatasetType = "catalog",
                TermCode = termCode,
                FileName = Path.GetFileName(fileName),
                RecordCount = courses.Count,
                IsActive = true,
                UploadedAt = DateTime.UtcNow
            };

            _db.Courses.AddRange(courses);
            _db.DatasetMetadata.Add(metadata);

            // If timetable sections already exist for this term, re-link MatchedCatalogCode (including same-name aliases)
            var existingSections = await _db.Sections.Where(s => s.TermCode == termCode).ToListAsync();
            if (existingSections.Count > 0)
            {
                LinkSectionsToCatalog(existingSections, courses);
            }

            await _db.SaveChangesAsync();
            await tx.CommitAsync();
        });

        return (new CatalogUploadResponse(metadata.Id, termCode, courses.Count, warnings), null);
    }

    public async Task<(TimetableUploadResponse? Response, ErrorResponse? Error)> LoadTimetableAsync(
        Stream csvStream,
        string fileName,
        string? termCodeOverride = null)
    {
        var (rows, parseError) = await ReadCsvRowsAsync(csvStream);
        if (parseError is not null)
        {
            return (null, parseError);
        }

        var headers = BuildHeaderMap(rows[0]);

        var hasSectionCol = TryFindColumn(headers, out var sectionIdx, "section", "section_number", "section_no", "sec");
        var hasDifficultyCol = TryFindColumn(headers, out _, "difficulty", "diff", "level");
        var hasPrereqCol = TryFindColumn(headers, out _, "prerequisites", "prerequisite", "prereq", "prereqs");
        var hasCoreqCol = TryFindColumn(headers, out _, "corequisites", "corequisite", "coreq", "coreqs");

        // Detect swapped catalog uploaded to timetable endpoint
        if ((hasDifficultyCol || hasPrereqCol || hasCoreqCol) && !hasSectionCol)
        {
            return (null, new ErrorResponse(new ErrorPayload(
                "SWAPPED_FILE_DETECTED",
                "Uploaded file appears to be a course catalog (contains difficulty/prerequisites columns) instead of a term timetable.",
                "يبدو أن الملف المرفوع هو دليل المواد (يحتوي على أعمدة الصعوبة والمتطلبات) وليس الجدول الدراسي.")));
        }

        var missingColumns = new List<string>();
        if (!TryFindColumn(headers, out var codeIdx, "code", "course_code", "coursecode", "course_id"))
            missingColumns.Add("code");
        if (!hasSectionCol)
            missingColumns.Add("section");

        if (missingColumns.Count > 0)
        {
            return (null, new ErrorResponse(new ErrorPayload(
                "INVALID_CSV_SCHEMA",
                $"Timetable CSV is missing required column(s): {string.Join(", ", missingColumns)}.",
                $"ملف الجدول الدراسي يفتقد الأعمدة المطلوبة التالية: {string.Join("، ", missingColumns)}.",
                missingColumns)));
        }

        var hasTermCol = TryFindColumn(headers, out var termIdx, "term", "term_code", "semester");
        var hasDaysCol = TryFindColumn(headers, out var daysIdx, "days", "day", "meeting_days");
        var hasStartCol = TryFindColumn(headers, out var startIdx, "start", "start_time", "starttime", "from");
        var hasEndCol = TryFindColumn(headers, out var endIdx, "end", "end_time", "endtime", "to");
        var hasNameCol = TryFindColumn(headers, out var nameIdx, "name", "course_name", "coursename", "title");
        var hasCreditsCol = TryFindColumn(headers, out var creditsIdx, "credits", "credit_hours", "hours");
        var hasRoomCol = TryFindColumn(headers, out var roomIdx, "room", "hall", "location", "classroom");
        var hasSeatsCol = TryFindColumn(headers, out var seatsIdx, "seats", "available_seats", "free_seats", "seats_available", "open_seats", "capacity");
        var hasInstructorCol = TryFindColumn(headers, out var instructorIdx, "instructor", "teacher", "lecturer", "professor");

        var fallbackTerm = string.IsNullOrWhiteSpace(termCodeOverride)
            ? await ResolveDefaultTermCodeAsync()
            : termCodeOverride.Trim();

        string? detectedTerm = null;
        var sections = new List<Section>();
        var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var errors = new List<string>();
        var warnings = new List<string>();
        var anySeatValue = false;

        for (var i = 1; i < rows.Count; i++)
        {
            var row = rows[i];
            var lineNo = i + 1;

            if (row.All(string.IsNullOrWhiteSpace))
                continue;

            var joinedRow = string.Join(" ", row);
            if (ContainsInjectionAttempt(joinedRow))
            {
                warnings.Add($"Row {lineNo}: Ignored suspicious instruction-like text (treated strictly as untrusted data).");
            }

            var rowTerm = hasTermCol ? GetCell(row, termIdx).Trim() : string.Empty;
            var termCode = !string.IsNullOrWhiteSpace(termCodeOverride)
                ? termCodeOverride.Trim()
                : (!string.IsNullOrWhiteSpace(rowTerm) ? rowTerm : fallbackTerm);

            detectedTerm ??= termCode;

            var code = GetCell(row, codeIdx).Trim();
            var sectionNum = NormalizeDigits(GetCell(row, sectionIdx).Trim());

            if (string.IsNullOrWhiteSpace(code))
            {
                errors.Add($"Row {lineNo}: Course code is empty.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(sectionNum))
            {
                errors.Add($"Row {lineNo} ({code}): Section number is empty.");
                continue;
            }

            var rawDays = hasDaysCol ? GetCell(row, daysIdx).Trim() : string.Empty;
            var rawStart = hasStartCol ? NormalizeDigits(GetCell(row, startIdx).Trim()) : string.Empty;
            var rawEnd = hasEndCol ? NormalizeDigits(GetCell(row, endIdx).Trim()) : string.Empty;

            bool isTimeless;
            string? normalizedDays = null;
            string? normalizedStart = null;
            string? normalizedEnd = null;

            if (string.IsNullOrWhiteSpace(rawDays) && string.IsNullOrWhiteSpace(rawStart) && string.IsNullOrWhiteSpace(rawEnd))
            {
                // Timeless section (e.g., field training or graduation project) — preserve!
                isTimeless = true;
            }
            else if (string.IsNullOrWhiteSpace(rawDays) || string.IsNullOrWhiteSpace(rawStart) || string.IsNullOrWhiteSpace(rawEnd))
            {
                errors.Add($"Row {lineNo} ({code} sec {sectionNum}): Incomplete schedule time. Days, start, and end must all be provided or all left empty.");
                continue;
            }
            else
            {
                isTimeless = false;
                if (!TryNormalizeDays(rawDays, out normalizedDays))
                {
                    errors.Add($"Row {lineNo} ({code} sec {sectionNum}): Unrecognized day token in '{rawDays}'.");
                    continue;
                }

                if (!TryParseTime(rawStart, out var startTime) || !TryParseTime(rawEnd, out var endTime))
                {
                    errors.Add($"Row {lineNo} ({code} sec {sectionNum}): Invalid start/end time ('{rawStart}' - '{rawEnd}'). Expected HH:mm.");
                    continue;
                }

                if (startTime >= endTime)
                {
                    errors.Add($"Row {lineNo} ({code} sec {sectionNum}): Start time ({rawStart}) must be earlier than end time ({rawEnd}).");
                    continue;
                }

                normalizedStart = startTime.ToString("HH:mm", CultureInfo.InvariantCulture);
                normalizedEnd = endTime.ToString("HH:mm", CultureInfo.InvariantCulture);
            }

            int? seats = null;
            if (hasSeatsCol)
            {
                var rawSeats = NormalizeDigits(GetCell(row, seatsIdx).Trim());
                if (!string.IsNullOrWhiteSpace(rawSeats))
                {
                    if (!int.TryParse(rawSeats, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedSeats) || parsedSeats < 0)
                    {
                        errors.Add($"Row {lineNo} ({code} sec {sectionNum}): Invalid seats count '{rawSeats}'. Expected non-negative integer or empty.");
                        continue;
                    }
                    seats = parsedSeats;
                    anySeatValue = true;
                }
            }

            int? credits = null;
            if (hasCreditsCol)
            {
                var rawCredits = NormalizeDigits(GetCell(row, creditsIdx).Trim());
                if (!string.IsNullOrWhiteSpace(rawCredits))
                {
                    if (int.TryParse(rawCredits, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedCredits) && parsedCredits > 0)
                    {
                        credits = parsedCredits;
                    }
                    else
                    {
                        warnings.Add($"Row {lineNo} ({code} sec {sectionNum}): Ignored invalid timetable credits value '{rawCredits}'.");
                    }
                }
            }

            var dedupeKey = $"{termCode}|{code}|{sectionNum}";
            if (!seenKeys.Add(dedupeKey))
            {
                warnings.Add($"Row {lineNo}: Duplicate section '{code}' section '{sectionNum}' skipped.");
                continue;
            }

            sections.Add(new Section
            {
                TermCode = termCode,
                CourseCode = code,
                SectionNumber = sectionNum,
                CourseName = hasNameCol ? NormalizeNullIfEmpty(GetCell(row, nameIdx)) : null,
                Credits = credits,
                Days = normalizedDays,
                StartTime = normalizedStart,
                EndTime = normalizedEnd,
                Room = hasRoomCol ? NormalizeNullIfEmpty(GetCell(row, roomIdx)) : null,
                Seats = seats,
                Instructor = hasInstructorCol ? NormalizeNullIfEmpty(GetCell(row, instructorIdx)) : null,
                IsTimeless = isTimeless
            });
        }

        if (errors.Count > 0)
        {
            return (null, new ErrorResponse(new ErrorPayload(
                "INVALID_CSV_SCHEMA",
                $"Timetable CSV validation failed with {errors.Count} error(s).",
                $"فشل التحقق من ملف الجدول الدراسي بوجود {errors.Count} أخطاء.",
                errors.Take(15).ToList())));
        }

        if (sections.Count == 0)
        {
            return (null, new ErrorResponse(new ErrorPayload(
                "INVALID_CSV_SCHEMA",
                "Timetable CSV contains no valid section rows.",
                "ملف الجدول الدراسي لا يحتوي على أي شعب صالحة.")));
        }

        var activeTermCode = detectedTerm ?? fallbackTerm;

        DatasetMetadata metadata = null!;
        List<AliasMappingDto> aliasMappings = new();
        var timelessCount = sections.Count(s => s.IsTimeless);
        var hasSeatCounts = hasSeatsCol && anySeatValue;

        var strategy = _db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await _db.Database.BeginTransactionAsync();

            var catalogCourses = await _db.Courses
                .AsNoTracking()
                .Where(c => c.TermCode == activeTermCode)
                .ToListAsync();

            aliasMappings = LinkSectionsToCatalog(sections, catalogCourses);

            var existingSections = await _db.Sections.Where(s => s.TermCode == activeTermCode).ToListAsync();
            if (existingSections.Count > 0)
            {
                _db.Sections.RemoveRange(existingSections);
            }

            var oldMetadata = await _db.DatasetMetadata
                .Where(m => m.DatasetType == "timetable" && m.IsActive)
                .ToListAsync();
            foreach (var meta in oldMetadata)
            {
                meta.IsActive = false;
            }

            metadata = new DatasetMetadata
            {
                DatasetType = "timetable",
                TermCode = activeTermCode,
                FileName = Path.GetFileName(fileName),
                RecordCount = sections.Count,
                TimelessCount = timelessCount,
                HasSeats = hasSeatCounts,
                IsActive = true,
                UploadedAt = DateTime.UtcNow
            };

            _db.Sections.AddRange(sections);
            _db.DatasetMetadata.Add(metadata);

            await _db.SaveChangesAsync();
            await tx.CommitAsync();
        });

        return (new TimetableUploadResponse(
            metadata.Id,
            activeTermCode,
            sections.Count,
            timelessCount,
            hasSeatCounts,
            aliasMappings,
            warnings), null);
    }

    public async Task<ActiveDatasetsResponse> GetActiveDatasetsAsync(string contentRootPath)
    {
        var active = await _db.DatasetMetadata
            .AsNoTracking()
            .Where(m => m.IsActive)
            .OrderByDescending(m => m.UploadedAt)
            .ToListAsync();

        var catalogMeta = active.FirstOrDefault(m => m.DatasetType == "catalog");
        var timetableMeta = active.FirstOrDefault(m => m.DatasetType == "timetable");
        var termCode = timetableMeta?.TermCode ?? catalogMeta?.TermCode ?? "2026-2";

        var guideInfo = InspectGuideFile(contentRootPath);

        return new ActiveDatasetsResponse(
            termCode,
            catalogMeta is null
                ? null
                : new DatasetFileInfoDto(catalogMeta.FileName, catalogMeta.RecordCount, catalogMeta.UploadedAt),
            timetableMeta is null
                ? null
                : new DatasetFileInfoDto(
                    timetableMeta.FileName,
                    timetableMeta.RecordCount,
                    timetableMeta.UploadedAt,
                    timetableMeta.TimelessCount,
                    timetableMeta.HasSeats),
            guideInfo);
    }

    public async Task<IReadOnlyList<Course>> GetActiveCoursesAsync()
    {
        var activeTerm = await ResolveDefaultTermCodeAsync();
        return await _db.Courses
            .AsNoTracking()
            .Where(c => c.TermCode == activeTerm)
            .OrderBy(c => c.Code)
            .Take(500)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<Section>> GetActiveSectionsAsync()
    {
        var activeTerm = await ResolveDefaultTermCodeAsync();
        return await _db.Sections
            .AsNoTracking()
            .Where(s => s.TermCode == activeTerm)
            .OrderBy(s => s.CourseCode)
            .ThenBy(s => s.SectionNumber)
            .Take(500)
            .ToListAsync();
    }

    /// <summary>
    /// Links timetable sections to catalog courses by exact code OR normalized same-name alias (e.g., 7708880499 -> 7704041121).
    /// </summary>
    public static List<AliasMappingDto> LinkSectionsToCatalog(List<Section> sections, List<Course> catalogCourses)
    {
        var aliases = new List<AliasMappingDto>();
        if (catalogCourses.Count == 0)
        {
            return aliases;
        }

        var byCode = catalogCourses.ToDictionary(c => c.Code.Trim(), c => c, StringComparer.OrdinalIgnoreCase);
        var byNormalizedName = new Dictionary<string, Course>(StringComparer.OrdinalIgnoreCase);

        foreach (var course in catalogCourses)
        {
            var normName = NormalizeCourseName(course.Name);
            if (!string.IsNullOrEmpty(normName) && !byNormalizedName.ContainsKey(normName))
            {
                byNormalizedName[normName] = course;
            }
        }

        var recordedAliasKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var section in sections)
        {
            if (byCode.TryGetValue(section.CourseCode.Trim(), out var exactCourse))
            {
                section.MatchedCatalogCode = exactCourse.Code;
                continue;
            }

            if (!string.IsNullOrWhiteSpace(section.CourseName))
            {
                var normSecName = NormalizeCourseName(section.CourseName);
                if (byNormalizedName.TryGetValue(normSecName, out var nameMatchedCourse))
                {
                    section.MatchedCatalogCode = nameMatchedCourse.Code;
                    var aliasKey = $"{section.CourseCode}->{nameMatchedCourse.Code}";
                    if (recordedAliasKeys.Add(aliasKey))
                    {
                        aliases.Add(new AliasMappingDto(
                            section.CourseCode,
                            nameMatchedCourse.Code,
                            nameMatchedCourse.Name));
                    }
                }
            }
        }

        return aliases;
    }

    private async Task<string> ResolveDefaultTermCodeAsync()
    {
        var activeTerm = await _db.DatasetMetadata
            .AsNoTracking()
            .Where(m => m.IsActive)
            .OrderByDescending(m => m.UploadedAt)
            .Select(m => m.TermCode)
            .FirstOrDefaultAsync();

        return string.IsNullOrWhiteSpace(activeTerm) ? "2026-2" : activeTerm;
    }

    private static GuideInfoDto InspectGuideFile(string contentRootPath)
    {
        var guidePath = Path.Combine(contentRootPath, "..", "data", "guide", "registration-guide.md");
        if (!File.Exists(guidePath))
        {
            return new GuideInfoDto(0, 0, false);
        }

        var text = File.ReadAllText(guidePath, Encoding.UTF8);
        var articleCount = Regex.Matches(text, @"^###\s+المادة\s+\d+", RegexOptions.Multiline).Count;
        var pageCount = Regex.Matches(text, @"<!--\s*page:\s*\d+\s*-->", RegexOptions.IgnoreCase).Count;
        return new GuideInfoDto(articleCount, pageCount, true);
    }

    private static async Task<(List<List<string>> Rows, ErrorResponse? Error)> ReadCsvRowsAsync(Stream stream)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        var content = await reader.ReadToEndAsync();

        if (string.IsNullOrWhiteSpace(content))
        {
            return (new List<List<string>>(), new ErrorResponse(new ErrorPayload(
                "INVALID_CSV_SCHEMA",
                "Uploaded CSV file is empty.",
                "ملف CSV المرفوع فارغ.")));
        }

        if (content.Contains('\0'))
        {
            return (new List<List<string>>(), new ErrorResponse(new ErrorPayload(
                "INVALID_CSV_SCHEMA",
                "Uploaded file appears to be binary or corrupted, not a valid UTF-8 CSV.",
                "الملف المرفوع تالف أو ليس ملف CSV نصياً صالحاً.")));
        }

        // Strip UTF-8 BOM if still present
        if (content.Length > 0 && content[0] == '\uFEFF')
        {
            content = content[1..];
        }

        var rows = ParseCsv(content);
        if (rows.Count < 2)
        {
            return (rows, new ErrorResponse(new ErrorPayload(
                "INVALID_CSV_SCHEMA",
                "CSV file must contain a header row and at least one data row.",
                "يجب أن يحتوي ملف CSV على صف عناوين وصف بيانات واحد على الأقل.")));
        }

        return (rows, null);
    }

    /// <summary>
    /// RFC-4180 compliant CSV parser handling quoted fields, embedded commas, and escaped double quotes.
    /// </summary>
    public static List<List<string>> ParseCsv(string content)
    {
        var rows = new List<List<string>>();
        var currentRow = new List<string>();
        var cell = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < content.Length; i++)
        {
            var ch = content[i];

            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < content.Length && content[i + 1] == '"')
                    {
                        cell.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    cell.Append(ch);
                }
            }
            else
            {
                if (ch == '"')
                {
                    inQuotes = true;
                }
                else if (ch == ',')
                {
                    currentRow.Add(cell.ToString());
                    cell.Clear();
                }
                else if (ch == '\r')
                {
                    if (i + 1 < content.Length && content[i + 1] == '\n')
                    {
                        i++;
                    }
                    currentRow.Add(cell.ToString());
                    cell.Clear();
                    if (currentRow.Any(c => !string.IsNullOrWhiteSpace(c)))
                    {
                        rows.Add(currentRow);
                    }
                    currentRow = new List<string>();
                }
                else if (ch == '\n')
                {
                    currentRow.Add(cell.ToString());
                    cell.Clear();
                    if (currentRow.Any(c => !string.IsNullOrWhiteSpace(c)))
                    {
                        rows.Add(currentRow);
                    }
                    currentRow = new List<string>();
                }
                else
                {
                    cell.Append(ch);
                }
            }
        }

        if (cell.Length > 0 || currentRow.Count > 0)
        {
            currentRow.Add(cell.ToString());
            if (currentRow.Any(c => !string.IsNullOrWhiteSpace(c)))
            {
                rows.Add(currentRow);
            }
        }

        return rows;
    }

    private static Dictionary<string, int> BuildHeaderMap(List<string> headerRow)
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < headerRow.Count; i++)
        {
            var normalized = headerRow[i].Trim().TrimStart('\uFEFF').ToLowerInvariant().Replace(" ", "_").Replace("-", "_");
            if (!string.IsNullOrWhiteSpace(normalized) && !map.ContainsKey(normalized))
            {
                map[normalized] = i;
            }
        }
        return map;
    }

    private static bool TryFindColumn(Dictionary<string, int> headers, out int index, params string[] aliases)
    {
        foreach (var alias in aliases)
        {
            if (headers.TryGetValue(alias, out index))
            {
                return true;
            }
        }
        index = -1;
        return false;
    }

    private static string GetCell(List<string> row, int index) =>
        index >= 0 && index < row.Count ? row[index] : string.Empty;

    private static string? NormalizeNullIfEmpty(string value)
    {
        var trimmed = value.Trim();
        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }

    private static bool TryNormalizeDays(string rawDays, out string normalized)
    {
        var tokens = rawDays.Split(new[] { '|', ',', '/', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
        {
            normalized = string.Empty;
            return false;
        }

        var result = new List<string>();
        foreach (var token in tokens)
        {
            if (!DayMap.TryGetValue(token.Trim(), out var standardDay))
            {
                normalized = string.Empty;
                return false;
            }

            if (!result.Contains(standardDay))
            {
                result.Add(standardDay);
            }
        }

        normalized = string.Join("|", result);
        return true;
    }

    private static bool TryParseTime(string rawTime, out TimeOnly time)
    {
        var formats = new[] { "H:mm", "HH:mm", "H:mm:ss", "HH:mm:ss" };
        return TimeOnly.TryParseExact(rawTime.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
    }

    private static bool ContainsInjectionAttempt(string text)
    {
        var lower = text.ToLowerInvariant();
        return InjectionIndicators.Any(lower.Contains);
    }

    public static string NormalizeDigits(string input)
    {
        if (string.IsNullOrEmpty(input)) return input;
        var sb = new StringBuilder(input.Length);
        foreach (var ch in input)
        {
            if (ch >= '\u0660' && ch <= '\u0669')
                sb.Append((char)('0' + (ch - '\u0660')));
            else if (ch >= '\u06F0' && ch <= '\u06F9')
                sb.Append((char)('0' + (ch - '\u06F0')));
            else
                sb.Append(ch);
        }
        return sb.ToString();
    }

    public static string NormalizeCourseName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return string.Empty;

        var s = NormalizeDigits(name).Trim().ToLowerInvariant();
        // Normalize Arabic orthographic variants (أ/إ/آ -> ا, ة -> ه, ى -> ي) & remove diacritics/tatweel
        var sb = new StringBuilder(s.Length);
        var prevSpace = false;

        foreach (var ch in s)
        {
            if (ch == '\u0640' || (ch >= '\u064B' && ch <= '\u065F') || ch == '\u0670')
                continue;

            var mapped = ch switch
            {
                'أ' or 'إ' or 'آ' => 'ا',
                'ة' => 'ه',
                'ى' => 'ي',
                _ => ch
            };

            if (char.IsWhiteSpace(mapped))
            {
                if (!prevSpace)
                {
                    sb.Append(' ');
                    prevSpace = true;
                }
            }
            else
            {
                sb.Append(mapped);
                prevSpace = false;
            }
        }

        return sb.ToString().Trim();
    }
}
