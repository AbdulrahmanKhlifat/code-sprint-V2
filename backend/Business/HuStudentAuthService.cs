using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using backend.Data;
using backend.Data.Entities;
using backend.DTOs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Business;

public interface IHuStudentAuthService
{
    Task<(int StatusCode, HuOtpResponseDto Response)> StartRegistrationAsync(
        HuRegisterStartRequestDto request,
        CancellationToken ct = default);

    Task<(int StatusCode, HuAuthSessionResponseDto Response)> VerifyRegistrationAsync(
        HuRegisterVerifyRequestDto request,
        CancellationToken ct = default);

    (int StatusCode, HuAuthSessionResponseDto Response) LoginWithPassword(HuLoginRequestDto request);

    Task<(int StatusCode, HuSyncPlanResponseDto Response)> GetOrRefreshPlanAsync(
        string? sessionToken,
        bool forceRefresh,
        CancellationToken ct = default,
        Guid? studentId = null);

    Task<(int StatusCode, byte[]? PdfBytes, string? ErrorMessage)> GetCachedOrFreshPlanPdfAsync(
        string? sessionToken,
        CancellationToken ct = default,
        Guid? studentId = null);

    Task<(int StatusCode, HuAvailableCoursesResponseDto Response)> GetAvailableCoursesAsync(
        string? sessionToken,
        CancellationToken ct = default,
        Guid? studentId = null);

    Task<HuParsedCatalog?> GetSyncedAvailableCoursesAsync(
        string? sessionToken,
        Guid? studentId,
        string termCode,
        bool forceRefresh = false,
        CancellationToken ct = default);
}

/// <summary>
/// Manages one-time OTP registration and password-only subsequent logins for HU students.
/// - New student registers with StudentNumber + Mobile + Password -> receives OTP ONCE.
/// - On OTP verification, HU GeneratedKey (Footer) is encrypted with AES-256-GCM at rest
///   and the academic plan PDF is fetched & cached ONCE.
/// - All future logins use StudentNumber + Password locally (0 HU server calls, 0 OTPs).
/// - Admins have zero access to student accounts, encrypted keys, or cached plans.
/// </summary>
public class HuStudentAuthService : IHuStudentAuthService
{
    private readonly IHuPortalService _huPortal;
    private readonly IPlanParserService _planParser;
    private readonly IServiceScopeFactory? _scopeFactory;
    private readonly byte[] _aesKey;

    private readonly ConcurrentDictionary<string, PendingRegistration> _pendingRegistrations = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, StoredStudentAccount> _accountsByStdNo = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _sessionTokenToStdNo = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<Guid, string> _studentIdToStdNo = new();

    public HuStudentAuthService(
        IHuPortalService huPortal,
        IPlanParserService planParser,
        IServiceScopeFactory? scopeFactory = null)
    {
        _huPortal = huPortal;
        _planParser = planParser;
        _scopeFactory = scopeFactory;
        _aesKey = DeriveAesKeyFromEnv();
    }

    public async Task<(int StatusCode, HuOtpResponseDto Response)> StartRegistrationAsync(
        HuRegisterStartRequestDto request,
        CancellationToken ct = default)
    {
        var stdNo = request.StudentNumber.Trim();
        var mobile = request.Mobile.Trim();

        if (string.IsNullOrWhiteSpace(stdNo) || string.IsNullOrWhiteSpace(mobile) || string.IsNullOrWhiteSpace(request.Password))
        {
            return (400, new HuOtpResponseDto(
                false,
                "Student number, mobile number, and password are required.",
                "الرقم الجامعي ورقم الهاتف وكلمة المرور مطلوبة."));
        }

        if (request.Password.Length < 6)
        {
            return (400, new HuOtpResponseDto(
                false,
                "Password must be at least 6 characters.",
                "يجب أن تكون كلمة المرور 6 أحرف على الأقل."));
        }

        // Prevent duplicate OTP requests for already-registered students
        if (_accountsByStdNo.ContainsKey(stdNo))
        {
            return (409, new HuOtpResponseDto(
                false,
                "This student account is already registered. Please log in with your password.",
                "هذا الحساب مسجل مسبقاً. يرجى تسجيل الدخول بكلمة المرور."));
        }

        // Throttle repeated OTP requests within 60 seconds for the same pending student
        if (_pendingRegistrations.TryGetValue(stdNo, out var existingPending) &&
            DateTime.UtcNow - existingPending.CreatedAt < TimeSpan.FromSeconds(60))
        {
            return (429, new HuOtpResponseDto(
                false,
                "An OTP was already sent recently. Please check your phone or wait 60 seconds.",
                "تم إرسال رمز تحقق مؤخراً. يرجى تفقد هاتفك أو الانتظار 60 ثانية."));
        }

        var otpResult = await _huPortal.RequestOtpAsync(stdNo, mobile, ct);
        if (!otpResult.Success)
        {
            return (400, otpResult);
        }

        var (hash, salt) = HashPassword(request.Password);
        _pendingRegistrations[stdNo] = new PendingRegistration(
            StudentNumber: stdNo,
            DisplayName: string.IsNullOrWhiteSpace(request.DisplayName) ? "Student" : request.DisplayName.Trim(),
            PasswordHash: hash,
            PasswordSalt: salt,
            CreatedAt: DateTime.UtcNow,
            ExpiresAt: DateTime.UtcNow.AddMinutes(10));

        return (200, new HuOtpResponseDto(
            true,
            "OTP sent once for registration. Enter it to complete your account setup.",
            "تم إرسال رمز التحقق لمرة واحدة لإتمام التسجيل. أدخله لتفعيل حسابك."));
    }

    public async Task<(int StatusCode, HuAuthSessionResponseDto Response)> VerifyRegistrationAsync(
        HuRegisterVerifyRequestDto request,
        CancellationToken ct = default)
    {
        var stdNo = request.StudentNumber.Trim();
        var otp = request.Otp.Trim();

        if (!_pendingRegistrations.TryGetValue(stdNo, out var pending))
        {
            return (400, new HuAuthSessionResponseDto(
                false, null, null, null, false, null,
                "No pending registration found for this student number. Start registration first.",
                "لا يوجد طلب تسجيل معلق لهذا الرقم الجامعي. يرجى بدء التسجيل أولاً."));
        }

        if (DateTime.UtcNow > pending.ExpiresAt)
        {
            _pendingRegistrations.TryRemove(stdNo, out _);
            return (400, new HuAuthSessionResponseDto(
                false, null, null, null, false, null,
                "Registration OTP expired. Please start registration again.",
                "انتهت صلاحية رمز التحقق. يرجى إعادة التسجيل."));
        }

        var verifyResult = await _huPortal.VerifyOtpAsync(stdNo, otp, ct);
        if (!verifyResult.Success || string.IsNullOrWhiteSpace(verifyResult.FooterKey))
        {
            return (401, new HuAuthSessionResponseDto(
                false, null, null, null, false, null,
                verifyResult.Message,
                verifyResult.MessageAr));
        }

        var plaintextFooter = verifyResult.FooterKey.Trim();

        // 1. Fetch & parse the online academic progress PDF + availablecoursesinplan using the plaintext Footer key BEFORE encryption
        ParsedPlanResponseDto? initialPlan = null;
        byte[]? fetchedPdfBytes = null;
        HuParsedCatalog? initialAvailableCourses = null;

        var activeCatalog = await TryGetActiveCatalogCodesAsync(ct);

        // Pre-fetch availablecoursesinplan so HU course codes are recognized during plan parsing & ready for scheduling
        try
        {
            var availRes = await _huPortal.GetAvailableCoursesAsync(stdNo, plaintextFooter, ct);
            if (availRes.Success && availRes.RawCourses.HasValue)
            {
                var parsedAvail = HuAvailableCoursesMapper.ParseAvailableCourses(availRes.RawCourses.Value, "2026-2");
                if (parsedAvail.Courses.Count > 0)
                {
                    initialAvailableCourses = parsedAvail;
                    if (activeCatalog is not null)
                    {
                        var combined = new HashSet<string>(activeCatalog, StringComparer.OrdinalIgnoreCase);
                        foreach (var code in parsedAvail.CourseCodes) combined.Add(code);
                        activeCatalog = combined;
                    }
                }
            }
        }
        catch
        {
            // Non-fatal: schedule generator will check availablecoursesinplan again live
        }

        var (pdfOk, pdfBytes, _) = await _huPortal.DownloadAcademicPlanPdfAsync(stdNo, plaintextFooter, ct);
        if (pdfOk && pdfBytes is not null)
        {
            fetchedPdfBytes = pdfBytes;
            var piiContext = new PiiRedactionContext(
                StudentName: pending.DisplayName,
                UniversityNumber: stdNo);
            initialPlan = _planParser.ParsePdf(pdfBytes, piiContext, activeCatalog);
        }

        // 2. Now encrypt the HU GeneratedKey (Footer) with AES-256-GCM before storing at rest
        var encryptedFooter = EncryptSecret(plaintextFooter);

        var hasParsedCourses = initialPlan is not null && initialPlan.Courses.Count > 0;
        var (studentId, authToken, persistedPlan) = await TryPersistStudentAndPlanAsync(
            stdNo,
            pending.DisplayName,
            pending.PasswordHash,
            hasParsedCourses ? initialPlan : null,
            ct);

        if (persistedPlan is not null)
        {
            initialPlan = persistedPlan;
        }

        var offerManualUpload = !hasParsedCourses;

        var account = new StoredStudentAccount(
            StudentId: studentId,
            StudentNumber: stdNo,
            DisplayName: pending.DisplayName,
            PasswordHash: pending.PasswordHash,
            PasswordSalt: pending.PasswordSalt,
            EncryptedFooterKey: encryptedFooter,
            CachedPlan: hasParsedCourses ? initialPlan : null,
            CachedPdfBytes: fetchedPdfBytes,
            CachedAvailableCourses: initialAvailableCourses,
            AvailableCoursesFetchedAt: initialAvailableCourses is not null ? DateTime.UtcNow : null,
            RegisteredAt: DateTime.UtcNow);

        _accountsByStdNo[stdNo] = account;
        _studentIdToStdNo[account.StudentId] = stdNo;
        _pendingRegistrations.TryRemove(stdNo, out _);

        var sessionToken = IssueSessionToken(stdNo);

        return (201, new HuAuthSessionResponseDto(
            Success: true,
            StudentId: account.StudentId,
            SessionToken: sessionToken,
            DisplayName: account.DisplayName,
            HasCachedPlan: hasParsedCourses,
            InitialPlan: hasParsedCourses ? initialPlan : null,
            Message: hasParsedCourses
                ? "Registration complete! Your academic plan was parsed online. Next time, log in with password only."
                : "Registration complete, but your online academic plan did not appear. Please upload your study plan PDF or image manually.",
            MessageAr: hasParsedCourses
                ? "تم إتمام التسجيل وتحليل خطتك الدراسية إلكترونياً! في المرات القادمة يمكنك الدخول بكلمة المرور فقط."
                : "تم إتمام التسجيل، ولكن لم تظهر خطتك الدراسية إلكترونياً. يرجى رفع ملف الخطة الدراسية (PDF أو صورة) يدوياً.",
            AuthToken: authToken,
            OfferManualUpload: offerManualUpload));
    }

    public (int StatusCode, HuAuthSessionResponseDto Response) LoginWithPassword(HuLoginRequestDto request)
    {
        var stdNo = request.StudentNumber.Trim();
        if (string.IsNullOrWhiteSpace(stdNo) || string.IsNullOrWhiteSpace(request.Password))
        {
            return (400, new HuAuthSessionResponseDto(
                false, null, null, null, false, null,
                "Student number and password are required.",
                "الرقم الجامعي وكلمة المرور مطلوبان."));
        }

        if (!_accountsByStdNo.TryGetValue(stdNo, out var account) ||
            !VerifyPassword(request.Password, account.PasswordHash, account.PasswordSalt))
        {
            return (401, new HuAuthSessionResponseDto(
                false, null, null, null, false, null,
                "Invalid student number or password.",
                "الرقم الجامعي أو كلمة المرور غير صحيحة."));
        }

        var sessionToken = IssueSessionToken(stdNo);
        var authToken = TryIssueJwtForStudent(account);
        var hasCachedCourses = account.CachedPlan is not null && account.CachedPlan.Courses.Count > 0;

        return (200, new HuAuthSessionResponseDto(
            Success: true,
            StudentId: account.StudentId,
            SessionToken: sessionToken,
            DisplayName: account.DisplayName,
            HasCachedPlan: hasCachedCourses,
            InitialPlan: hasCachedCourses ? account.CachedPlan : null,
            Message: hasCachedCourses
                ? "Logged in successfully (password only — no OTP required)."
                : "Logged in successfully. Your online plan is not cached yet — you can refresh online or upload your study plan manually.",
            MessageAr: hasCachedCourses
                ? "تم تسجيل الدخول بنجاح باستخدام كلمة المرور."
                : "تم تسجيل الدخول بنجاح. لم يتم العثور على خطة محفوظة — يمكنك تحديثها إلكترونياً أو رفع ملف الخطة يدوياً.",
            AuthToken: authToken,
            OfferManualUpload: !hasCachedCourses));
    }

    public async Task<(int StatusCode, HuSyncPlanResponseDto Response)> GetOrRefreshPlanAsync(
        string? sessionToken,
        bool forceRefresh,
        CancellationToken ct = default,
        Guid? studentId = null)
    {
        if (!TryGetAccountBySessionOrStudentId(sessionToken, studentId, out var account))
        {
            return (401, new HuSyncPlanResponseDto(
                false, "hu_portal", false, null,
                "Invalid or missing student session token. You can upload your study plan manually.",
                "جلسة الطالب غير صالحة أو مفقودة. يمكنك رفع خطتك الدراسية يدوياً.",
                OfferManualUpload: true));
        }

        if (!forceRefresh && account!.CachedPlan is not null && account.CachedPlan.Courses.Count > 0)
        {
            return (200, new HuSyncPlanResponseDto(
                Success: true,
                Source: "hu_portal",
                FromCache: true,
                Plan: account.CachedPlan,
                Message: "Loaded your cached academic plan (no HU server call needed).",
                MessageAr: "تم تحميل خطتك الدراسية المحفوظة.",
                OfferManualUpload: false));
        }

        var footerKey = DecryptSecret(account!.EncryptedFooterKey);
        var (ok, pdfBytes, err) = await _huPortal.DownloadAcademicPlanPdfAsync(account.StudentNumber, footerKey, ct);
        if (!ok || pdfBytes is null)
        {
            return (502, new HuSyncPlanResponseDto(
                false, "hu_portal", false, null,
                (err ?? "Failed to refresh academic plan from HU portal.") + " Please upload your study plan PDF or image manually.",
                "تعذر جلب الخطة الدراسية من بوابة الجامعة. يرجى رفع ملف الخطة الدراسية (PDF أو صورة) يدوياً.",
                OfferManualUpload: true));
        }

        var piiContext = new PiiRedactionContext(
            StudentName: account.DisplayName,
            UniversityNumber: account.StudentNumber);

        var activeCatalog = await TryGetActiveCatalogCodesAsync(ct);
        var parsed = _planParser.ParsePdf(pdfBytes, piiContext, activeCatalog);
        if (parsed.Courses.Count == 0)
        {
            return (200, new HuSyncPlanResponseDto(
                Success: false,
                Source: "hu_portal",
                FromCache: false,
                Plan: parsed,
                Message: "Your online academic plan did not contain readable courses. Please upload your study plan PDF or image manually.",
                MessageAr: "لم تظهر مواد مقروءة في خطتك الدراسية الإلكترونية. يرجى رفع ملف الخطة الدراسية (PDF أو صورة) يدوياً.",
                OfferManualUpload: true));
        }

        var (_, _, persisted) = await TryPersistStudentAndPlanAsync(
            account.StudentNumber,
            account.DisplayName,
            account.PasswordHash,
            parsed,
            ct);
        if (persisted is not null)
        {
            parsed = persisted;
        }

        _accountsByStdNo[account.StudentNumber] = account with
        {
            CachedPlan = parsed,
            CachedPdfBytes = pdfBytes
        };

        return (200, new HuSyncPlanResponseDto(
            Success: true,
            Source: "hu_portal",
            FromCache: false,
            Plan: parsed,
            Message: "Academic plan refreshed from HU portal and cached.",
            MessageAr: "تم تحديث الخطة الدراسية من بوابة الجامعة بنجاح.",
            OfferManualUpload: false));
    }

    public async Task<(int StatusCode, byte[]? PdfBytes, string? ErrorMessage)> GetCachedOrFreshPlanPdfAsync(
        string? sessionToken,
        CancellationToken ct = default,
        Guid? studentId = null)
    {
        if (!TryGetAccountBySessionOrStudentId(sessionToken, studentId, out var account))
        {
            return (401, null, "Invalid or missing HU student session.");
        }

        if (account!.CachedPdfBytes is { Length: > 0 })
        {
            return (200, account.CachedPdfBytes, null);
        }

        var footerKey = DecryptSecret(account.EncryptedFooterKey);
        var (ok, pdfBytes, err) = await _huPortal.DownloadAcademicPlanPdfAsync(account.StudentNumber, footerKey, ct);
        if (!ok || pdfBytes is null)
        {
            return (502, null, err ?? "Failed to fetch official HU academic plan PDF.");
        }

        _accountsByStdNo[account.StudentNumber] = account with { CachedPdfBytes = pdfBytes };
        return (200, pdfBytes, null);
    }

    public async Task<(int StatusCode, HuAvailableCoursesResponseDto Response)> GetAvailableCoursesAsync(
        string? sessionToken,
        CancellationToken ct = default,
        Guid? studentId = null)
    {
        if (!TryGetAccountBySessionOrStudentId(sessionToken, studentId, out var account))
        {
            return (401, new HuAvailableCoursesResponseDto(false, null, "Invalid or missing student session token."));
        }

        var footerKey = DecryptSecret(account!.EncryptedFooterKey);
        var res = await _huPortal.GetAvailableCoursesAsync(account.StudentNumber, footerKey, ct);
        if (res.Success && res.RawCourses.HasValue)
        {
            var parsed = HuAvailableCoursesMapper.ParseAvailableCourses(res.RawCourses.Value, "2026-2");
            if (parsed.Courses.Count > 0)
            {
                _accountsByStdNo[account.StudentNumber] = account with
                {
                    CachedAvailableCourses = parsed,
                    AvailableCoursesFetchedAt = DateTime.UtcNow
                };
            }
        }
        return res.Success ? (200, res) : (502, res);
    }

    public async Task<HuParsedCatalog?> GetSyncedAvailableCoursesAsync(
        string? sessionToken,
        Guid? studentId,
        string termCode,
        bool forceRefresh = false,
        CancellationToken ct = default)
    {
        if (!TryGetAccountBySessionOrStudentId(sessionToken, studentId, out var account) || account is null)
        {
            return null;
        }

        if (!forceRefresh &&
            account.CachedAvailableCourses is { Courses.Count: > 0 } &&
            account.AvailableCoursesFetchedAt.HasValue &&
            DateTime.UtcNow - account.AvailableCoursesFetchedAt.Value < TimeSpan.FromMinutes(5))
        {
            return account.CachedAvailableCourses;
        }

        try
        {
            var footerKey = DecryptSecret(account.EncryptedFooterKey);
            var res = await _huPortal.GetAvailableCoursesAsync(account.StudentNumber, footerKey, ct);
            if (res.Success && res.RawCourses.HasValue)
            {
                var parsed = HuAvailableCoursesMapper.ParseAvailableCourses(res.RawCourses.Value, termCode);
                if (parsed.Courses.Count > 0)
                {
                    _accountsByStdNo[account.StudentNumber] = account with
                    {
                        CachedAvailableCourses = parsed,
                        AvailableCoursesFetchedAt = DateTime.UtcNow
                    };
                    return parsed;
                }
            }
        }
        catch
        {
            // Fall back cleanly to cached HU courses or admin catalog on transient HU portal errors
        }

        return account.CachedAvailableCourses;
    }

    private bool TryGetAccountBySessionOrStudentId(
        string? sessionToken,
        Guid? studentId,
        out StoredStudentAccount? account)
    {
        account = null;
        if (!string.IsNullOrWhiteSpace(sessionToken) &&
            _sessionTokenToStdNo.TryGetValue(sessionToken.Trim(), out var stdNoFromToken) &&
            _accountsByStdNo.TryGetValue(stdNoFromToken, out account))
        {
            return true;
        }

        if (studentId.HasValue &&
            _studentIdToStdNo.TryGetValue(studentId.Value, out var stdNoFromId) &&
            _accountsByStdNo.TryGetValue(stdNoFromId, out account))
        {
            return true;
        }

        return false;
    }

    private string IssueSessionToken(string studentNumber)
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        _sessionTokenToStdNo[token] = studentNumber;
        return token;
    }

    private static (byte[] Hash, byte[] Salt) HashPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, 32);
        return (hash, salt);
    }

    private static bool VerifyPassword(string password, byte[] expectedHash, byte[] salt)
    {
        var actualHash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, 32);
        return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
    }

    private string EncryptSecret(string plaintext)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var plainBytes = Encoding.UTF8.GetBytes(plaintext);
        var cipherBytes = new byte[plainBytes.Length];
        var tag = new byte[16];

        using var aes = new AesGcm(_aesKey, 16);
        aes.Encrypt(nonce, plainBytes, cipherBytes, tag);

        var combined = new byte[nonce.Length + tag.Length + cipherBytes.Length];
        Buffer.BlockCopy(nonce, 0, combined, 0, nonce.Length);
        Buffer.BlockCopy(tag, 0, combined, nonce.Length, tag.Length);
        Buffer.BlockCopy(cipherBytes, 0, combined, nonce.Length + tag.Length, cipherBytes.Length);
        return Convert.ToBase64String(combined);
    }

    private string DecryptSecret(string encryptedBase64)
    {
        var combined = Convert.FromBase64String(encryptedBase64);
        var nonce = combined[..12];
        var tag = combined[12..28];
        var cipherBytes = combined[28..];
        var plainBytes = new byte[cipherBytes.Length];

        using var aes = new AesGcm(_aesKey, 16);
        aes.Decrypt(nonce, cipherBytes, tag, plainBytes);
        return Encoding.UTF8.GetString(plainBytes);
    }

    private async Task<IReadOnlySet<string>?> TryGetActiveCatalogCodesAsync(CancellationToken ct)
    {
        if (_scopeFactory is null) return null;
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var workflow = scope.ServiceProvider.GetService<IPlanWorkflowService>();
            if (workflow is null) return null;
            var codes = await workflow.GetActiveCatalogCodesAsync(ct);
            return codes.Count > 0 ? codes : null;
        }
        catch
        {
            return null;
        }
    }

    private async Task<(Guid StudentId, string? AuthToken, ParsedPlanResponseDto? PersistedPlan)> TryPersistStudentAndPlanAsync(
        string studentNumber,
        string displayName,
        byte[] passwordHash,
        ParsedPlanResponseDto? parsedPlan,
        CancellationToken ct)
    {
        if (_scopeFactory is null)
        {
            return (Guid.NewGuid(), null, parsedPlan);
        }

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetService<AppDbContext>();
            var authService = scope.ServiceProvider.GetService<AuthService>();
            var workflow = scope.ServiceProvider.GetService<IPlanWorkflowService>();

            if (db is null)
            {
                return (Guid.NewGuid(), null, parsedPlan);
            }

            var syntheticEmail = $"{studentNumber}@hu.student.local";
            var student = await db.Students.FirstOrDefaultAsync(
                s => s.UniversityNumber == studentNumber || s.Email == syntheticEmail,
                ct);

            if (student is null)
            {
                student = new Student
                {
                    Id = Guid.NewGuid(),
                    Email = syntheticEmail,
                    PasswordHash = Convert.ToBase64String(passwordHash),
                    Role = "student",
                    DisplayName = displayName,
                    UniversityNumber = studentNumber,
                    CreatedAt = DateTime.UtcNow
                };
                db.Students.Add(student);
                await db.SaveChangesAsync(ct);
            }

            var jwt = authService?.GenerateJwt(student);
            var updatedPlan = parsedPlan;

            if (parsedPlan is not null && parsedPlan.Courses.Count > 0 && workflow is not null)
            {
                try
                {
                    var saved = await workflow.SaveParsedPlanAsync(
                        student.Id,
                        parsedPlan,
                        $"hu-{studentNumber}-plan.pdf",
                        ct);
                    updatedPlan = parsedPlan with { PlanId = saved.PlanId };
                }
                catch
                {
                    // Keep valid studentId + JWT even if persisting the draft plan hits a transient DB error
                }
            }

            return (student.Id, jwt, updatedPlan);
        }
        catch
        {
            return (Guid.NewGuid(), null, parsedPlan);
        }
    }

    private string? TryIssueJwtForStudent(StoredStudentAccount account)
    {
        if (_scopeFactory is null) return null;
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetService<AppDbContext>();
            var authService = scope.ServiceProvider.GetService<AuthService>();
            if (db is null || authService is null) return null;

            var syntheticEmail = $"{account.StudentNumber}@hu.student.local";
            var student = db.Students.AsNoTracking().FirstOrDefault(
                s => s.Id == account.StudentId || s.UniversityNumber == account.StudentNumber || s.Email == syntheticEmail);
            return student is null ? null : authService.GenerateJwt(student);
        }
        catch
        {
            return null;
        }
    }

    private static byte[] DeriveAesKeyFromEnv()
    {
        var secret = Environment.GetEnvironmentVariable("HU_ENCRYPTION_KEY");
        if (!string.IsNullOrWhiteSpace(secret))
        {
            return SHA256.HashData(Encoding.UTF8.GetBytes(secret));
        }

        // Ephemeral process key fallback for local dev if HU_ENCRYPTION_KEY is not set
        return RandomNumberGenerator.GetBytes(32);
    }

    private sealed record PendingRegistration(
        string StudentNumber,
        string DisplayName,
        byte[] PasswordHash,
        byte[] PasswordSalt,
        DateTime CreatedAt,
        DateTime ExpiresAt);

    private sealed record StoredStudentAccount(
        Guid StudentId,
        string StudentNumber,
        string DisplayName,
        byte[] PasswordHash,
        byte[] PasswordSalt,
        string EncryptedFooterKey,
        ParsedPlanResponseDto? CachedPlan,
        byte[]? CachedPdfBytes,
        HuParsedCatalog? CachedAvailableCourses,
        DateTime? AvailableCoursesFetchedAt,
        DateTime RegisteredAt);
}
