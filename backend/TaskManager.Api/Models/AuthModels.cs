using System.ComponentModel.DataAnnotations;

namespace TaskManager.Api.Models;

public record RegisterRequest(
    [Required, StringLength(100)] string FullName,
    [Required, EmailAddress, StringLength(256)] string Email,
    [Required, StringLength(100)] string Password);

public record LoginRequest(
    [Required] string Email,
    [Required] string Password);

public record UserResponse(string Id, string FullName, string Email, IList<string> Roles);

public record UserSummary(string Id, string FullName, string Email);
