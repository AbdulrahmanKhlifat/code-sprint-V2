using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using backend.Data;
using backend.Data.Entities;

namespace backend.Business;

public sealed record HuParsedCatalog(
    IReadOnlyList<Course> Courses,
    IReadOnlyList<Section> Sections,
    IReadOnlySet<string> CourseCodes);

/// <summary>
/// Parses live JSON responses from Hashemite University's `availablecoursesinplan` endpoint
/// into Course and Section models, and merges them in-memory with the admin-uploaded catalog
/// for HU students WITHOUT modifying any admin-uploaded database tables.
/// </summary>
public static partial class HuAvailableCoursesMapper
{
    private static readonly string[] ArrayWrapperKeys =
    [
        "AvailableCourses", "AvailableCoursesInPlan", "Courses", "CoursesList",
        "AvailableCoursesList", "PlanCourses", "Data", "Result", "Items", "List", "Table"
    ];

    private static readonly string[] NestedSectionKeys =
    [
        "Sections", "OfferedSections", "Classes", "SectionList", "Timetable", "Schedule"
    ];

    private static readonly string[] CodeKeys =
    [
        "CourseNo", "Course_No", "CourseCode", "Course_Code", "CrsNo", "CRS_NO", "Crs_No",
        "Code", "CourseId", "CrsCode", "MadaNo", "SubjectCode", "CourseNumber", "Course_Number",
        "CRSNO", "COURSE_ID"
    ];

    private static readonly string[] NameKeys =
    [
        "CourseName", "Course_Name", "CourseNameAr", "Course_Name_Ar", "CourseNameEn", "Course_Name_En",
        "CrsName", "CRS_NAME", "Crs_Name", "Name", "Title", "SubjectName", "MadaName",
        "CrsDesc", "Description", "ArName", "EnName", "CRS_A_NAME", "CRS_E_NAME"
    ];

    private static readonly string[] CreditKeys =
    [
        "CreditHours", "Credit_Hours", "Credits", "CrsHours", "Crs_Hours", "Hours",
        "CH", "Credit", "Unit", "CrsCredit", "CrHours", "CRD_HRS", "CRS_CRD"
    ];

    private static readonly string[] CategoryKeys =
    [
        "Category", "RequirementType", "ReqType", "Req_Type", "CourseType", "Type",
        "ReqName", "PlanGroup", "GroupName", "REQ_NAME"
    ];

    private static readonly string[] PrereqKeys =
    [
        "Prerequisites", "Prerequisite", "Prereq", "PreReq", "Pre_Req", "PreCourse", "PRE_CRS"
    ];

    private static readonly string[] CoreqKeys =
    [
        "Corequisites", "Corequisite", "CoReq", "Co_Req", "CO_CRS"
    ];

    private static readonly string[] SectionNumberKeys =
    [
        "SectionNo", "Section_No", "Section", "SecNo", "SEC_NO", "SectionNumber",
        "LineNo", "ClassNo", "SEC", "GroupNo"
    ];

    private static readonly string[] DaysKeys =
    [
        "Days", "Day", "ClassDays", "LectureDays", "DaysAr", "DaysEn", "WeekDays", "DAY_NAME"
    ];

    private static readonly string[] StartTimeKeys =
    [
        "StartTime", "Start_Time", "FromTime", "From_Time", "TimeFrom", "Start", "FROM_TIME"
    ];

    private static readonly string[] EndTimeKeys =
    [
        "EndTime", "End_Time", "ToTime", "To_Time", "TimeTo", "End", "TO_TIME"
    ];

    private static readonly string[] CombinedTimeKeys =
    [
        "Time", "ClassTime", "LectureTime", "Period", "TimeSlot", "TIME_SLOT"
    ];

    private static readonly string[] RoomKeys =
    [
        "Room", "RoomNo", "Room_No", "Hall", "HallNo", "Location", "Building", "ClassRoom", "HALL_NAME"
    ];

    private static readonly string[] InstructorKeys =
    [
        "Instructor", "InstructorName", "Doctor", "Lecturer", "Teacher", "DocName", "INST_NAME"
    ];

    private static readonly string[] FreeSeatKeys =
    [
        "AvailableSeats", "Available_Seats", "RemainingSeats", "RemainSeats", "Remain_Seats",
        "FreeSeats", "OpenSeats", "Seats", "Vacancy", "REM_SEATS"
    ];

    private static readonly string[] CapacityKeys =
    [
        "Capacity", "MaxSeats", "Max_Seats", "SeatCapacity", "Limit", "MAX_CAP"
    ];

    private static readonly string[] RegisteredKeys =
    [
        "Registered", "Enrolled", "RegCount", "StudentCount", "REG_CNT"
    ];

    public static HuParsedCatalog ParseAvailableCourses(JsonElement root, string termCode)
    {
        var items = ExtractItemArray(root);
        if (items.Count == 0)
        {
            return new HuParsedCatalog(Array.Empty<Course>(), Array.Empty<Section>(), new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        }

        var coursesByCode = new Dictionary<string, Course>(StringComparer.OrdinalIgnoreCase);
        var sections = new List<Section>();
        var seenSections = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in items)
        {
            if (item.ValueKind != JsonValueKind.Object) continue;

            var rawCode = FindFirstString(item, CodeKeys);
            if (string.IsNullOrWhiteSpace(rawCode)) continue;

            var code = ArabicTextNormalizer.NormalizeCourseCode(rawCode);
            if (string.IsNullOrWhiteSpace(code)) continue;

            var name = FindFirstString(item, NameKeys);
            if (string.IsNullOrWhiteSpace(name)) name = code;
            name = name.Trim();
            if (name.Length > 300) name = name[..300];

            var credits = FindFirstInt(item, CreditKeys) ?? 3;
            credits = Math.Clamp(credits, 0, 12);

            var category = FindFirstString(item, CategoryKeys)?.Trim();
            if (category is { Length: > 64 }) category = category[..64];

            var prereqs = FindFirstString(item, PrereqKeys)?.Trim();
            if (prereqs is { Length: > 500 }) prereqs = prereqs[..500];

            var coreqs = FindFirstString(item, CoreqKeys)?.Trim();
            if (coreqs is { Length: > 500 }) coreqs = coreqs[..500];

            var difficulty = Math.Clamp(FindFirstInt(item, ["Difficulty"]) ?? 2, 1, 5);

            if (!coursesByCode.ContainsKey(code))
            {
                coursesByCode[code] = new Course
                {
                    Id = CreateDeterministicGuid($"hu-course:{termCode}:{code}"),
                    TermCode = termCode,
                    Code = code,
                    Name = name,
                    Credits = credits,
                    Prerequisites = string.IsNullOrWhiteSpace(prereqs) || prereqs.Equals("null", StringComparison.OrdinalIgnoreCase) ? null : prereqs,
                    Corequisites = string.IsNullOrWhiteSpace(coreqs) || coreqs.Equals("null", StringComparison.OrdinalIgnoreCase) ? null : coreqs,
                    Difficulty = difficulty,
                    Category = string.IsNullOrWhiteSpace(category) || category.Equals("null", StringComparison.OrdinalIgnoreCase) ? null : category
                };
            }

            // 1. Check nested Sections array on the course object
            var nestedSections = FindNestedArray(item, NestedSectionKeys);
            if (nestedSections.Count > 0)
            {
                var idx = 1;
                foreach (var secElem in nestedSections)
                {
                    if (secElem.ValueKind != JsonValueKind.Object) continue;
                    var sec = ParseSectionElement(secElem, code, name, credits, termCode, idx++);
                    var secKey = $"{sec.CourseCode}|{sec.SectionNumber}|{sec.Days}|{sec.StartTime}|{sec.EndTime}";
                    if (seenSections.Add(secKey))
                    {
                        sections.Add(sec);
                    }
                }
            }
            // 2. Otherwise check flat section fields directly on the item (section-per-row API format)
            else if (HasSectionFields(item))
            {
                var sec = ParseSectionElement(item, code, name, credits, termCode, sections.Count + 1);
                var secKey = $"{sec.CourseCode}|{sec.SectionNumber}|{sec.Days}|{sec.StartTime}|{sec.EndTime}";
                if (seenSections.Add(secKey))
                {
                    sections.Add(sec);
                }
            }
        }

        var courseList = coursesByCode.Values.OrderBy(c => c.Code, StringComparer.OrdinalIgnoreCase).ToList();
        var codeSet = coursesByCode.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return new HuParsedCatalog(courseList, sections, codeSet);
    }

    /// <summary>
    /// Merges live HU `availablecoursesinplan` courses with the admin-uploaded DB catalog/timetable
    /// strictly in memory (never touches admin tables).
    /// - Enriches HU courses with admin prerequisites/difficulty/category when codes or names match.
    /// - Uses live HU sections when provided, else admin timetable sections when matched, else an open HU section.
    /// </summary>
    public static (List<Course> EffectiveCourses, List<Section> EffectiveSections, bool SyncedWithHu) MergeWithAdminCatalog(
        IReadOnlyList<Course> adminCourses,
        IReadOnlyList<Section> adminSections,
        HuParsedCatalog? huCatalog,
        string termCode)
    {
        if (huCatalog is null || huCatalog.Courses.Count == 0)
        {
            return (adminCourses.ToList(), adminSections.ToList(), false);
        }

        var adminCourseByCode = adminCourses
            .GroupBy(c => c.Code.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var adminCourseByNormName = adminCourses
            .Where(c => !string.IsNullOrWhiteSpace(c.Name))
            .GroupBy(c => CsvLoaderService.NormalizeCourseName(c.Name), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var huSectionsByCode = huCatalog.Sections
            .GroupBy(s => s.CourseCode.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        var adminSectionsByCode = new Dictionary<string, List<Section>>(StringComparer.OrdinalIgnoreCase);
        foreach (var sec in adminSections)
        {
            var keys = new[] { sec.MatchedCatalogCode?.Trim(), sec.CourseCode.Trim() }
                .Where(k => !string.IsNullOrWhiteSpace(k))
                .Distinct(StringComparer.OrdinalIgnoreCase);
            foreach (var k in keys)
            {
                if (!adminSectionsByCode.TryGetValue(k!, out var list))
                {
                    list = [];
                    adminSectionsByCode[k!] = list;
                }
                list.Add(sec);
            }
        }

        var effectiveCourses = new List<Course>(huCatalog.Courses.Count);
        var effectiveSections = new List<Section>();

        foreach (var huCourse in huCatalog.Courses)
        {
            var code = huCourse.Code.Trim();
            adminCourseByCode.TryGetValue(code, out var adminMatch);
            if (adminMatch is null && !string.IsNullOrWhiteSpace(huCourse.Name))
            {
                adminCourseByNormName.TryGetValue(CsvLoaderService.NormalizeCourseName(huCourse.Name), out adminMatch);
            }

            var mergedCourse = new Course
            {
                Id = huCourse.Id,
                TermCode = termCode,
                Code = code,
                Name = string.IsNullOrWhiteSpace(huCourse.Name) || huCourse.Name == code
                    ? (adminMatch?.Name ?? code)
                    : huCourse.Name,
                Credits = huCourse.Credits > 0 ? huCourse.Credits : (adminMatch?.Credits ?? 3),
                Prerequisites = !string.IsNullOrWhiteSpace(huCourse.Prerequisites)
                    ? huCourse.Prerequisites
                    : adminMatch?.Prerequisites,
                Corequisites = !string.IsNullOrWhiteSpace(huCourse.Corequisites)
                    ? huCourse.Corequisites
                    : adminMatch?.Corequisites,
                Difficulty = adminMatch is not null && huCourse.Difficulty == 2
                    ? adminMatch.Difficulty
                    : huCourse.Difficulty,
                Category = !string.IsNullOrWhiteSpace(huCourse.Category)
                    ? huCourse.Category
                    : adminMatch?.Category
            };
            effectiveCourses.Add(mergedCourse);

            // 1. Prefer live HU sections returned by availablecoursesinplan
            if (huSectionsByCode.TryGetValue(code, out var liveSecs) && liveSecs.Count > 0)
            {
                effectiveSections.AddRange(liveSecs);
                continue;
            }

            // 2. Next, use matching admin timetable sections (by HU code, matched admin code, or course name)
            List<Section>? matchedAdminSecs = null;
            if (adminSectionsByCode.TryGetValue(code, out var byCode) && byCode.Count > 0)
            {
                matchedAdminSecs = byCode;
            }
            else if (adminMatch is not null && adminSectionsByCode.TryGetValue(adminMatch.Code.Trim(), out var byAdminCode) && byAdminCode.Count > 0)
            {
                matchedAdminSecs = byAdminCode;
            }
            else
            {
                var normName = CsvLoaderService.NormalizeCourseName(mergedCourse.Name);
                var byName = adminSections
                    .Where(s => !string.IsNullOrWhiteSpace(s.CourseName) &&
                                CsvLoaderService.NormalizeCourseName(s.CourseName) == normName)
                    .ToList();
                if (byName.Count > 0) matchedAdminSecs = byName;
            }

            if (matchedAdminSecs is { Count: > 0 })
            {
                foreach (var sec in matchedAdminSecs)
                {
                    effectiveSections.Add(new Section
                    {
                        Id = sec.Id,
                        TermCode = termCode,
                        CourseCode = sec.CourseCode,
                        MatchedCatalogCode = code,
                        SectionNumber = sec.SectionNumber,
                        CourseName = mergedCourse.Name,
                        Credits = mergedCourse.Credits,
                        Days = sec.Days,
                        StartTime = sec.StartTime,
                        EndTime = sec.EndTime,
                        Room = sec.Room,
                        Seats = sec.Seats,
                        Instructor = sec.Instructor,
                        IsTimeless = sec.IsTimeless
                    });
                }
                continue;
            }

            // 3. HU confirmed this course is available in the student's plan, but no fixed timetable slot was listed:
            //    expose as an open timeless HU section so Eligibility & Schedule Generator can schedule it cleanly.
            effectiveSections.Add(new Section
            {
                Id = CreateDeterministicGuid($"hu-sec-open:{termCode}:{code}:1"),
                TermCode = termCode,
                CourseCode = code,
                MatchedCatalogCode = code,
                SectionNumber = "HU-1",
                CourseName = mergedCourse.Name,
                Credits = mergedCourse.Credits,
                Days = null,
                StartTime = null,
                EndTime = null,
                Room = "HU Portal",
                Seats = null,
                Instructor = null,
                IsTimeless = true
            });
        }

        return (effectiveCourses, effectiveSections, true);
    }

    private static List<JsonElement> ExtractItemArray(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Array)
        {
            return root.EnumerateArray().ToList();
        }

        if (root.ValueKind == JsonValueKind.String)
        {
            var raw = root.GetString();
            if (!string.IsNullOrWhiteSpace(raw) && raw.TrimStart().StartsWith('['))
            {
                try
                {
                    using var innerDoc = JsonDocument.Parse(raw);
                    return innerDoc.RootElement.Clone().EnumerateArray().ToList();
                }
                catch { }
            }
            return [];
        }

        if (root.ValueKind != JsonValueKind.Object)
            return [];

        // Check known HU wrapper property names first
        foreach (var key in ArrayWrapperKeys)
        {
            if (TryGetPropIgnoreCase(root, key, out var propVal))
            {
                var extracted = ExtractItemArray(propVal);
                if (extracted.Count > 0) return extracted;
            }
        }

        // Fallback: first non-empty JSON array (or stringified array) property on root
        foreach (var prop in root.EnumerateObject())
        {
            if (prop.Value.ValueKind == JsonValueKind.Array)
            {
                var list = prop.Value.EnumerateArray().ToList();
                if (list.Count > 0) return list;
            }
            else if (prop.Value.ValueKind == JsonValueKind.String)
            {
                var s = prop.Value.GetString()?.TrimStart();
                if (s is not null && s.StartsWith('['))
                {
                    var extracted = ExtractItemArray(prop.Value);
                    if (extracted.Count > 0) return extracted;
                }
            }
        }

        return [];
    }

    private static List<JsonElement> FindNestedArray(JsonElement obj, string[] candidateKeys)
    {
        foreach (var key in candidateKeys)
        {
            if (TryGetPropIgnoreCase(obj, key, out var val) && val.ValueKind == JsonValueKind.Array)
            {
                return val.EnumerateArray().ToList();
            }
        }
        return [];
    }

    private static bool HasSectionFields(JsonElement obj)
    {
        return !string.IsNullOrWhiteSpace(FindFirstString(obj, SectionNumberKeys))
            || !string.IsNullOrWhiteSpace(FindFirstString(obj, DaysKeys))
            || !string.IsNullOrWhiteSpace(FindFirstString(obj, StartTimeKeys))
            || !string.IsNullOrWhiteSpace(FindFirstString(obj, CombinedTimeKeys))
            || FindFirstInt(obj, FreeSeatKeys).HasValue
            || FindFirstInt(obj, CapacityKeys).HasValue;
    }

    private static Section ParseSectionElement(
        JsonElement obj,
        string courseCode,
        string courseName,
        int credits,
        string termCode,
        int fallbackSeq)
    {
        var secNo = FindFirstString(obj, SectionNumberKeys)?.Trim();
        if (string.IsNullOrWhiteSpace(secNo) || secNo.Equals("null", StringComparison.OrdinalIgnoreCase))
            secNo = fallbackSeq.ToString(CultureInfo.InvariantCulture);
        if (secNo.Length > 32) secNo = secNo[..32];

        var rawDays = FindFirstString(obj, DaysKeys);
        var normalizedDays = NormalizeDays(rawDays);

        var startTime = NormalizeSingleTime(FindFirstString(obj, StartTimeKeys));
        var endTime = NormalizeSingleTime(FindFirstString(obj, EndTimeKeys));

        if (string.IsNullOrWhiteSpace(startTime) || string.IsNullOrWhiteSpace(endTime))
        {
            var combinedTime = FindFirstString(obj, CombinedTimeKeys);
            var (parsedStart, parsedEnd) = ParseTimeRange(combinedTime);
            startTime ??= parsedStart;
            endTime ??= parsedEnd;
        }

        var isTimeless = string.IsNullOrWhiteSpace(normalizedDays)
            || string.IsNullOrWhiteSpace(startTime)
            || string.IsNullOrWhiteSpace(endTime);

        var room = FindFirstString(obj, RoomKeys)?.Trim();
        if (string.IsNullOrWhiteSpace(room) || room.Equals("null", StringComparison.OrdinalIgnoreCase))
            room = "HU Portal";
        if (room.Length > 128) room = room[..128];

        var instructor = FindFirstString(obj, InstructorKeys)?.Trim();
        if (string.IsNullOrWhiteSpace(instructor) || instructor.Equals("null", StringComparison.OrdinalIgnoreCase))
            instructor = null;
        if (instructor is { Length: > 200 }) instructor = instructor[..200];

        int? seats = FindFirstInt(obj, FreeSeatKeys);
        if (!seats.HasValue)
        {
            var cap = FindFirstInt(obj, CapacityKeys);
            var reg = FindFirstInt(obj, RegisteredKeys);
            if (cap.HasValue && reg.HasValue)
            {
                seats = Math.Max(0, cap.Value - reg.Value);
            }
        }

        return new Section
        {
            Id = CreateDeterministicGuid($"hu-sec:{termCode}:{courseCode}:{secNo}:{normalizedDays}:{startTime}:{endTime}"),
            TermCode = termCode,
            CourseCode = courseCode,
            MatchedCatalogCode = courseCode,
            SectionNumber = secNo,
            CourseName = courseName,
            Credits = credits,
            Days = isTimeless ? null : normalizedDays,
            StartTime = isTimeless ? null : startTime,
            EndTime = isTimeless ? null : endTime,
            Room = room,
            Seats = seats,
            Instructor = instructor,
            IsTimeless = isTimeless
        };
    }

    internal static string? NormalizeDays(string? rawDays)
    {
        if (string.IsNullOrWhiteSpace(rawDays) || rawDays.Equals("null", StringComparison.OrdinalIgnoreCase))
            return null;

        var norm = ArabicTextNormalizer.NormalizeArabic(rawDays).ToLowerInvariant();
        var tokens = Regex.Split(norm, @"[\s,|/\-،]+")
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .ToList();

        var days = new List<string>();
        void AddDay(string d)
        {
            if (!days.Contains(d, StringComparer.OrdinalIgnoreCase))
                days.Add(d);
        }

        foreach (var tok in tokens)
        {
            switch (tok)
            {
                case "sun" or "sunday" or "su" or "s" or "u" or "الاحد" or "احد" or "ح":
                    AddDay("Sun"); break;
                case "mon" or "monday" or "mo" or "m" or "الاثنين" or "اثنين" or "اثن" or "ن":
                    AddDay("Mon"); break;
                case "tue" or "tues" or "tuesday" or "tu" or "t" or "الثلاثاء" or "ثلاثاء" or "ثل" or "ث":
                    AddDay("Tue"); break;
                case "wed" or "wednesday" or "we" or "w" or "الاربعاء" or "اربعاء" or "ارب" or "ر":
                    AddDay("Wed"); break;
                case "thu" or "thur" or "thurs" or "thursday" or "th" or "الخميس" or "خميس" or "خم" or "خ":
                    AddDay("Thu"); break;
                case "sat" or "saturday" or "sa" or "السبت" or "سبت" or "س":
                    AddDay("Sat"); break;
                case "fri" or "friday" or "fr" or "الجمعه" or "جمعه":
                    AddDay("Fri"); break;
                default:
                    // Handle compact codes like "STT", "MW", "SunTueThu", "حثخ", "نر"
                    if (tok.Contains("sun") || tok.Contains("احد")) AddDay("Sun");
                    if (tok.Contains("mon") || tok.Contains("اثن")) AddDay("Mon");
                    if (tok.Contains("tue") || tok.Contains("ثلا")) AddDay("Tue");
                    if (tok.Contains("wed") || tok.Contains("اربع")) AddDay("Wed");
                    if (tok.Contains("thu") || tok.Contains("خميس")) AddDay("Thu");
                    if (tok.Contains("sat") || tok.Contains("سبت")) AddDay("Sat");
                    if (days.Count == 0 && tok.All(c => "حنثرخس".Contains(c)))
                    {
                        foreach (var c in tok)
                        {
                            if (c == 'ح') AddDay("Sun");
                            else if (c == 'ن') AddDay("Mon");
                            else if (c == 'ث') AddDay("Tue");
                            else if (c == 'ر') AddDay("Wed");
                            else if (c == 'خ') AddDay("Thu");
                            else if (c == 'س') AddDay("Sat");
                        }
                    }
                    break;
            }
        }

        return days.Count > 0 ? string.Join('|', days) : null;
    }

    internal static (string? Start, string? End) ParseTimeRange(string? rawRange)
    {
        if (string.IsNullOrWhiteSpace(rawRange)) return (null, null);
        var normalized = ArabicTextNormalizer.NormalizeDigits(rawRange);
        var matches = TimeTokenRegex().Matches(normalized);
        if (matches.Count < 2) return (null, null);

        var start = NormalizeTimeMatch(matches[0]);
        var end = NormalizeTimeMatch(matches[1]);
        return (start, end);
    }

    internal static string? NormalizeSingleTime(string? rawTime)
    {
        if (string.IsNullOrWhiteSpace(rawTime)) return null;
        var normalized = ArabicTextNormalizer.NormalizeDigits(rawTime);
        var match = TimeTokenRegex().Match(normalized);
        return match.Success ? NormalizeTimeMatch(match) : null;
    }

    private static string? NormalizeTimeMatch(Match m)
    {
        if (!int.TryParse(m.Groups[1].Value, out var hour) ||
            !int.TryParse(m.Groups[2].Value, out var minute))
        {
            return null;
        }

        var ampm = m.Groups[3].Value.Trim().ToLowerInvariant();
        if ((ampm == "pm" || ampm == "م") && hour < 12) hour += 12;
        if ((ampm == "am" || ampm == "ص") && hour == 12) hour = 0;

        if (hour is < 0 or > 23 || minute is < 0 or > 59) return null;
        return $"{hour:D2}:{minute:D2}";
    }

    private static string? FindFirstString(JsonElement obj, string[] candidateKeys)
    {
        foreach (var key in candidateKeys)
        {
            if (TryGetPropIgnoreCase(obj, key, out var val))
            {
                if (val.ValueKind == JsonValueKind.String)
                {
                    var s = val.GetString();
                    if (!string.IsNullOrWhiteSpace(s) && !s.Equals("null", StringComparison.OrdinalIgnoreCase))
                        return s;
                }
                else if (val.ValueKind == JsonValueKind.Number)
                {
                    return val.ToString();
                }
            }
        }
        return null;
    }

    private static int? FindFirstInt(JsonElement obj, string[] candidateKeys)
    {
        foreach (var key in candidateKeys)
        {
            if (TryGetPropIgnoreCase(obj, key, out var val))
            {
                if (val.ValueKind == JsonValueKind.Number && val.TryGetInt32(out var i))
                    return i;
                if (val.ValueKind == JsonValueKind.Number && val.TryGetDouble(out var d))
                    return (int)Math.Round(d);
                if (val.ValueKind == JsonValueKind.String)
                {
                    var s = ArabicTextNormalizer.NormalizeDigits(val.GetString() ?? string.Empty).Trim();
                    if (int.TryParse(s, out var parsed)) return parsed;
                    if (double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out var dp))
                        return (int)Math.Round(dp);
                }
            }
        }
        return null;
    }

    private static bool TryGetPropIgnoreCase(JsonElement obj, string name, out JsonElement value)
    {
        if (obj.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in obj.EnumerateObject())
            {
                if (prop.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    value = prop.Value;
                    return true;
                }
            }
        }
        value = default;
        return false;
    }

    private static Guid CreateDeterministicGuid(string seed)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(seed));
        return new Guid(hash.AsSpan(0, 16));
    }

    [GeneratedRegex(@"(\d{1,2}):(\d{2})(?::\d{2})?\s*(am|pm|ص|م)?", RegexOptions.IgnoreCase)]
    private static partial Regex TimeTokenRegex();
}
