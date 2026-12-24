using System.Text.Json;

namespace backend.DTOs;

// --- One-Time OTP Registration & Password-Only Login (Student-only) ---

public record HuRegisterStartRequestDto(
    string StudentNumber,
    string Mobile,
    string Password,
    string? DisplayName = null);

public record HuRegisterVerifyRequestDto(
    string StudentNumber,
    string Otp);

public record HuLoginRequestDto(
    string StudentNumber,
    string Password);

// --- Legacy / Direct HU Session DTOs (kept for flexibility) ---

public record HuOtpRequestDto(
    string StudentNumber,
    string Mobile);

public record HuVerifyOtpRequestDto(
    string StudentNumber,
    string Otp);

public record HuSessionRequestDto(
    string? StudentNumber = null,
    string? FooterKey = null);

// --- Responses (Zero plaintext passwords, zero raw FooterKeys or report URLs exposed) ---

public record HuOtpResponseDto(
    bool Success,
    string Message,
    string MessageAr);

public record HuVerifyOtpResponseDto(
    bool Success,
    string? FooterKey,
    string Message,
    string MessageAr);

public record HuAuthSessionResponseDto(
    bool Success,
    Guid? StudentId,
    string? SessionToken,
    string? DisplayName,
    bool HasCachedPlan,
    ParsedPlanResponseDto? InitialPlan,
    string Message,
    string MessageAr,
    string? AuthToken = null,
    bool OfferManualUpload = false);

public record HuAvailableCoursesResponseDto(
    bool Success,
    JsonElement? RawCourses,
    string? Message);

public record HuSyncPlanResponseDto(
    bool Success,
    string Source,
    bool FromCache,
    ParsedPlanResponseDto? Plan,
    string? Message,
    string? MessageAr,
    bool OfferManualUpload = false);
