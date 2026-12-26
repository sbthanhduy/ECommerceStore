using System.ComponentModel.DataAnnotations;

namespace API.DTOs;

public record ConfirmEmailDto([Required] string UserId, [Required] string Code);

public record ForgotPasswordDto([Required, EmailAddress] string Email);

public record ResetPasswordDto([Required, EmailAddress] string Email, [Required] string Code,
    [Required] string NewPassword);
