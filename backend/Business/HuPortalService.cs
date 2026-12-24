using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using backend.DTOs;

namespace backend.Business;

public interface IHuPortalService
{
    Task<HuOtpResponseDto> RequestOtpAsync(string studentNumber, string mobile, CancellationToken ct = default);
    Task<HuVerifyOtpResponseDto> VerifyOtpAsync(string studentNumber, string otp, CancellationToken ct = default);
    Task<HuAvailableCoursesResponseDto> GetAvailableCoursesAsync(string studentNumber, string footerKey, CancellationToken ct = default);
    Task<(bool Success, byte[]? PdfBytes, string? ErrorMessage)> DownloadAcademicPlanPdfAsync(
        string studentNumber,
        string footerKey,
        CancellationToken ct = default);
    string NormalizeReportUrlForEnglish(string rawAcademicPlanLink);
}

/// <summary>
/// Integrates with Hashemite University (HU) student portal APIs:
/// - checkUserphone (OTP request)
/// - getnewkey (OTP verification -> GeneratedKey used as Footer)
/// - availablecoursesinplan (available courses)
/// - getacademicprogresslink (report URL + &envid=en -> PDF download)
///
/// Privacy guarantee: NEVER logs student numbers, phone numbers, OTPs, Footer keys, or report URLs.
/// </summary>
public partial class HuPortalService : IHuPortalService
{
    private const string BaseUrl = "https://apistd.hu.edu.jo/hu";
    private readonly HttpClient _httpClient;
    private readonly ILogger<HuPortalService> _logger;

    public HuPortalService(HttpClient httpClient, ILogger<HuPortalService> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<HuOtpResponseDto> RequestOtpAsync(string studentNumber, string mobile, CancellationToken ct = default)
    {
        var payload = new
        {
            Header = "ok",
            UserName = studentNumber.Trim(),
            Mobile = mobile.Trim()
        };

        var (ok, root, error) = await PostHuApiAsync($"{BaseUrl}/checkUserphone", payload, ct);
        if (!ok)
        {
            return new HuOtpResponseDto(
                false,
                error ?? "Failed to send OTP from HU portal.",
                "تعذر إرسال رمز التحقق من بوابة الجامعة الهاشمية.");
        }

        var opResult = GetStringProp(root, "OprationResult");
        var huErr = GetStringProp(root, "ErorrMessage");

        if (opResult == "1")
        {
            return new HuOtpResponseDto(
                true,
                "OTP sent to your registered mobile number.",
                "تم إرسال رمز التحقق إلى رقم هاتفك المسجل.");
        }

        var errText = IsNullOrLiteralNull(huErr) ? "Invalid student number or mobile number." : huErr!;
        return new HuOtpResponseDto(false, errText, "رقم الطالب أو رقم الهاتف غير صحيح.");
    }

    public async Task<HuVerifyOtpResponseDto> VerifyOtpAsync(string studentNumber, string otp, CancellationToken ct = default)
    {
        var payload = new
        {
            Header = "ok",
            UserName = studentNumber.Trim(),
            OTP = otp.Trim()
        };

        var (ok, root, error) = await PostHuApiAsync($"{BaseUrl}/getnewkey", payload, ct);
        if (!ok)
        {
            return new HuVerifyOtpResponseDto(
                false,
                null,
                error ?? "Failed to verify OTP with HU portal.",
                "تعذر التحقق من الرمز مع بوابة الجامعة.");
        }

        var opResult = GetStringProp(root, "OprationResult");
        var generatedKey = GetStringProp(root, "GeneratedKey")
            ?? GetStringProp(root, "Footer")
            ?? GetStringProp(root, "FooterKey");
        var huErr = GetStringProp(root, "ErorrMessage");

        if (opResult == "1" && !IsNullOrLiteralNull(generatedKey))
        {
            return new HuVerifyOtpResponseDto(
                true,
                generatedKey!.Trim(),
                "Verified successfully.",
                "تم التحقق بنجاح.");
        }

        var errText = IsNullOrLiteralNull(huErr) ? "Invalid or expired OTP." : huErr!;
        return new HuVerifyOtpResponseDto(false, null, errText, "رمز التحقق غير صحيح أو منتهي الصلاحية.");
    }

    public async Task<HuAvailableCoursesResponseDto> GetAvailableCoursesAsync(
        string studentNumber,
        string footerKey,
        CancellationToken ct = default)
    {
        var payload = new
        {
            Header = "ok",
            UserName = studentNumber.Trim(),
            Footer = footerKey.Trim()
        };

        var (ok, root, error) = await PostHuApiAsync($"{BaseUrl}/availablecoursesinplan", payload, ct);
        if (!ok)
        {
            return new HuAvailableCoursesResponseDto(false, null, error ?? "Failed to fetch available courses.");
        }

        return new HuAvailableCoursesResponseDto(true, root.Clone(), null);
    }

    public async Task<(bool Success, byte[]? PdfBytes, string? ErrorMessage)> DownloadAcademicPlanPdfAsync(
        string studentNumber,
        string footerKey,
        CancellationToken ct = default)
    {
        var payload = new
        {
            Header = "ok",
            UserName = studentNumber.Trim(),
            Footer = footerKey.Trim()
        };

        var (ok, root, error) = await PostHuApiAsync($"{BaseUrl}/getacademicprogresslink", payload, ct);
        if (!ok)
        {
            return (false, null, error ?? "Failed to retrieve academic progress link from HU portal.");
        }

        var opResult = GetStringProp(root, "OprationResult");
        var rawLink = GetStringProp(root, "AcademicPlanLink");
        var huErr = GetStringProp(root, "ErorrMessage");

        if (opResult != "1" || IsNullOrLiteralNull(rawLink))
        {
            var errText = IsNullOrLiteralNull(huErr)
                ? "HU portal did not return an academic plan link. Your session key may have expired."
                : huErr!;
            return (false, null, errText);
        }

        var englishReportUrl = NormalizeReportUrlForEnglish(rawLink!);

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, englishReportUrl);
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/pdf"));
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*"));

            using var resp = await _httpClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!resp.IsSuccessStatusCode)
            {
                _logger.LogWarning("HU report server returned HTTP {StatusCode} while fetching academic plan PDF.", (int)resp.StatusCode);
                return (false, null, $"HU report server returned HTTP {(int)resp.StatusCode}.");
            }

            var bytes = await resp.Content.ReadAsByteArrayAsync(ct);
            if (bytes.Length < 4 || bytes[0] != (byte)'%' || bytes[1] != (byte)'P' || bytes[2] != (byte)'D' || bytes[3] != (byte)'F')
            {
                _logger.LogWarning("HU report endpoint returned non-PDF content ({ByteCount} bytes).", bytes.Length);
                return (false, null, "HU report server did not return a valid PDF document.");
            }

            return (true, bytes, null);
        }
        catch (TaskCanceledException)
        {
            return (false, null, "Timed out while downloading academic plan PDF from HU report server.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error while downloading academic plan PDF from HU report server.");
            return (false, null, "Failed to download academic plan PDF from HU report server.");
        }
    }

    /// <summary>
    /// Cleans whitespace around query parameters (e.g. "num= 2362730401" -> "num=2362730401")
    /// and ensures "&envid=en" is appended so course numbers are rendered in English.
    /// </summary>
    public string NormalizeReportUrlForEnglish(string rawAcademicPlanLink)
    {
        var cleaned = QueryEqualsWhitespaceRegex().Replace(rawAcademicPlanLink.Trim(), "=");
        if (!cleaned.Contains("envid=", StringComparison.OrdinalIgnoreCase))
        {
            cleaned += cleaned.Contains('?') ? "&envid=en" : "?envid=en";
        }
        return cleaned;
    }

    private async Task<(bool Ok, JsonElement Root, string? Error)> PostHuApiAsync(
        string url,
        object payload,
        CancellationToken ct)
    {
        try
        {
            var json = JsonSerializer.Serialize(payload);
            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var response = await _httpClient.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("HU API call failed with HTTP {StatusCode}.", (int)response.StatusCode);
                return (false, default, $"HU portal returned HTTP {(int)response.StatusCode}.");
            }

            using var doc = JsonDocument.Parse(body);
            return (true, doc.RootElement.Clone(), null);
        }
        catch (TaskCanceledException)
        {
            return (false, default, "HU portal request timed out.");
        }
        catch (JsonException)
        {
            return (false, default, "HU portal returned an unexpected response format.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "HU portal network error.");
            return (false, default, "Could not reach the HU portal server.");
        }
    }

    private static string? GetStringProp(JsonElement element, string propertyName)
    {
        if (element.ValueKind != JsonValueKind.Object) return null;
        foreach (var prop in element.EnumerateObject())
        {
            if (prop.Name.Equals(propertyName, StringComparison.OrdinalIgnoreCase))
            {
                return prop.Value.ValueKind == JsonValueKind.String
                    ? prop.Value.GetString()
                    : prop.Value.ToString();
            }
        }
        return null;
    }

    private static bool IsNullOrLiteralNull(string? value) =>
        string.IsNullOrWhiteSpace(value) || value.Equals("null", StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"=\s+")]
    private static partial Regex QueryEqualsWhitespaceRegex();
}
