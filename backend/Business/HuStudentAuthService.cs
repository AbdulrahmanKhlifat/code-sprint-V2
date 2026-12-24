using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using backend.DTOs;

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
        string sessionToken,
        bool forceRefresh,
        CancellationToken ct = default);

    Task<(int StatusCode, HuAvailableCoursesResponseDto Response)> GetAvailableCoursesAsync(
        string sessionToken,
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
    private readonly byte[] _aesKey;

    private readonly ConcurrentDictionary<string, PendingRegistration> _pendingRegistrations = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, StoredStudentAccount> _accountsByStdNo = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _sessionTokenToStdNo = new(StringComparer.Ordinal);

    public HuStudentAuthService(IHuPortalService huPortal, IPlanParserService planParser)
    {
        _huPortal = huPortal;
        _planParser = planParser;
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

        // Encrypt the HU GeneratedKey (Footer) before storing
        var encryptedFooter = EncryptSecret(verifyResult.FooterKey);

        // Fetch and parse the student's academic plan PDF ONCE right now and cache it
        ParsedPlanResponseDto? initialPlan = null;
        var (pdfOk, pdfBytes, _) = await _huPortal.DownloadAcademicPlanPdfAsync(stdNo, verifyResult.FooterKey, ct);
        if (pdfOk && pdfBytes is not null)
        {
            var piiContext = new PiiRedactionContext(
                StudentName: pending.DisplayName,
                UniversityNumber: stdNo);
            initialPlan = _planParser.ParsePdf(pdfBytes, piiContext);
        }

        var account = new StoredStudentAccount(
            StudentId: Guid.NewGuid(),
            StudentNumber: stdNo,
            DisplayName: pending.DisplayName,
            PasswordHash: pending.PasswordHash,
            PasswordSalt: pending.PasswordSalt,
            EncryptedFooterKey: encryptedFooter,
            CachedPlan: initialPlan,
            RegisteredAt: DateTime.UtcNow);

        _accountsByStdNo[stdNo] = account;
        _pendingRegistrations.TryRemove(stdNo, out _);

        var sessionToken = IssueSessionToken(stdNo);

        return (201, new HuAuthSessionResponseDto(
            Success: true,
            StudentId: account.StudentId,
            SessionToken: sessionToken,
            DisplayName: account.DisplayName,
            HasCachedPlan: initialPlan is not null,
            InitialPlan: initialPlan,
            Message: "Registration complete! Next time, log in using only your student number and password.",
            MessageAr: "تم إتمام التسجيل بنجاح! في المرات القادمة يمكنك الدخول باستخدام الرقم الجامعي وكلمة المرور فقط."));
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

        return (200, new HuAuthSessionResponseDto(
            Success: true,
            StudentId: account.StudentId,
            SessionToken: sessionToken,
            DisplayName: account.DisplayName,
            HasCachedPlan: account.CachedPlan is not null,
            InitialPlan: account.CachedPlan,
            Message: "Logged in successfully (password only — no OTP required).",
            MessageAr: "تم تسجيل الدخول بنجاح باستخدام كلمة المرور."));
    }

    public async Task<(int StatusCode, HuSyncPlanResponseDto Response)> GetOrRefreshPlanAsync(
        string sessionToken,
        bool forceRefresh,
        CancellationToken ct = default)
    {
        if (!TryGetAccountBySession(sessionToken, out var account))
        {
            return (401, new HuSyncPlanResponseDto(
                false, "hu_portal", false, null,
                "Invalid or missing student session token.",
                "جلسة الطالب غير صالحة أو مفقودة."));
        }

        if (!forceRefresh && account!.CachedPlan is not null)
        {
            return (200, new HuSyncPlanResponseDto(
                Success: true,
                Source: "hu_portal",
                FromCache: true,
                Plan: account.CachedPlan,
                Message: "Loaded your cached academic plan (no HU server call needed).",
                MessageAr: "تم تحميل خطتك الدراسية المحفوظة."));
        }

        var footerKey = DecryptSecret(account!.EncryptedFooterKey);
        var (ok, pdfBytes, err) = await _huPortal.DownloadAcademicPlanPdfAsync(account.StudentNumber, footerKey, ct);
        if (!ok || pdfBytes is null)
        {
            return (502, new HuSyncPlanResponseDto(
                false, "hu_portal", false, null,
                err ?? "Failed to refresh academic plan from HU portal.",
                "تعذر تحديث الخطة الدراسية من بوابة الجامعة."));
        }

        var piiContext = new PiiRedactionContext(
            StudentName: account.DisplayName,
            UniversityNumber: account.StudentNumber);

        var parsed = _planParser.ParsePdf(pdfBytes, piiContext);
        _accountsByStdNo[account.StudentNumber] = account with { CachedPlan = parsed };

        return (200, new HuSyncPlanResponseDto(
            Success: true,
            Source: "hu_portal",
            FromCache: false,
            Plan: parsed,
            Message: "Academic plan refreshed from HU portal and cached.",
            MessageAr: "تم تحديث الخطة الدراسية من بوابة الجامعة بنجاح."));
    }

    public async Task<(int StatusCode, HuAvailableCoursesResponseDto Response)> GetAvailableCoursesAsync(
        string sessionToken,
        CancellationToken ct = default)
    {
        if (!TryGetAccountBySession(sessionToken, out var account))
        {
            return (401, new HuAvailableCoursesResponseDto(false, null, "Invalid or missing student session token."));
        }

        var footerKey = DecryptSecret(account!.EncryptedFooterKey);
        var res = await _huPortal.GetAvailableCoursesAsync(account.StudentNumber, footerKey, ct);
        return res.Success ? (200, res) : (502, res);
    }

    private bool TryGetAccountBySession(string sessionToken, out StoredStudentAccount? account)
    {
        account = null;
        if (string.IsNullOrWhiteSpace(sessionToken)) return false;
        if (!_sessionTokenToStdNo.TryGetValue(sessionToken.Trim(), out var stdNo)) return false;
        return _accountsByStdNo.TryGetValue(stdNo, out account);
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
        DateTime RegisteredAt);
}
