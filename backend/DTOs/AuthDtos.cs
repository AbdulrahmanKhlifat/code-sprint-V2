using System.ComponentModel.DataAnnotations;

namespace backend.DTOs;

public record RegisterRequest(
    [Required, EmailAddress] string Email,
    [Required, MinLength(6)] string Password,
    string? Role,
    [Required, MinLength(1)] string DisplayName,
    string? UniversityNumber);

public record LoginRequest(
    [Required, EmailAddress] string Email,
    [Required] string Password);

public record UserProfileDto(
    Guid Id,
    string Email,
    string Role,
    string DisplayName);

public record AuthResponse(
    string Token,
    UserProfileDto User);
