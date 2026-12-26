using System.Security.Claims;
using System.Text;
using API.DTOs;
using API.Extensions;
using API.RequestHelpers;
using Core.Entities;
using Core.Interfaces;
using Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;

namespace API.Controllers;

public class AccountController(SignInManager<AppUser> signInManager, IUnitOfWork unit,
    StoreEmails emails) : BaseApiController
{
    [EnableRateLimiting(RateLimitPolicies.Sensitive)]
    [HttpPost("register")]
    public async Task<ActionResult> Register(RegisterDto registerDto)
    {
        var user = new AppUser
        {
            FirstName = registerDto.FirstName,
            LastName = registerDto.LastName,
            Email = registerDto.Email,
            UserName = registerDto.Email
        };

        var result = await signInManager.UserManager.CreateAsync(user, registerDto.Password);

        if (!result.Succeeded)
        {
            return IdentityProblem(result);
        }

        await QueueConfirmationEmail(user);

        return Ok();
    }

    [EnableRateLimiting(RateLimitPolicies.Sensitive)]
    [HttpPost("confirm-email")]
    public async Task<ActionResult> ConfirmEmail(ConfirmEmailDto dto)
    {
        var user = await signInManager.UserManager.FindByIdAsync(dto.UserId);

        if (user == null || DecodeToken(dto.Code) is not { } token ||
            !(await signInManager.UserManager.ConfirmEmailAsync(user, token)).Succeeded)
        {
            return BadRequest("This link is invalid or has expired");
        }

        return NoContent();
    }

    [Authorize]
    [EnableRateLimiting(RateLimitPolicies.Sensitive)]
    [HttpPost("resend-confirmation")]
    public async Task<ActionResult> ResendConfirmation()
    {
        var user = await signInManager.UserManager.GetUserByEmail(User);

        if (!user.EmailConfirmed) await QueueConfirmationEmail(user);

        return NoContent();
    }

    [EnableRateLimiting(RateLimitPolicies.Sensitive)]
    [HttpPost("forgot-password")]
    public async Task<ActionResult> ForgotPassword(ForgotPasswordDto dto)
    {
        var user = await signInManager.UserManager.FindByEmailAsync(dto.Email);

        if (user != null)
        {
            var token = await signInManager.UserManager.GeneratePasswordResetTokenAsync(user);
            unit.Repository<OutboxEmail>().Add(emails.ResetPassword(user.Email!, EncodeToken(token)));
            await unit.Complete();
        }

        // The same answer either way, so nobody can find out who has an account
        return NoContent();
    }

    [EnableRateLimiting(RateLimitPolicies.Sensitive)]
    [HttpPost("reset-password")]
    public async Task<ActionResult> ResetPassword(ResetPasswordDto dto)
    {
        const string invalidLink = "This link is invalid or has expired";

        var userManager = signInManager.UserManager;
        var user = await userManager.FindByEmailAsync(dto.Email);

        if (user == null || DecodeToken(dto.Code) is not { } token) return BadRequest(invalidLink);

        var result = await userManager.ResetPasswordAsync(user, token, dto.NewPassword);

        if (!result.Succeeded)
        {
            if (result.Errors.Any(x => x.Code == nameof(IdentityErrorDescriber.InvalidToken)))
                return BadRequest(invalidLink);

            return IdentityProblem(result);
        }

        // Whoever used the link can read this mailbox
        user.EmailConfirmed = true;
        user.LockoutEnd = null;
        await userManager.UpdateAsync(user);

        return NoContent();
    }

    [Authorize]
    [HttpPost("logout")]
    public async Task<ActionResult> Logout()
    {
        await signInManager.SignOutAsync();

        return NoContent();
    }

    [HttpGet("user-info")]
    public async Task<ActionResult> GetUserInfo()
    {
        if (User.Identity?.IsAuthenticated == false) return NoContent();

        var user = await signInManager.UserManager.GetUserByEmailWithAddress(User);

        return Ok(new
        {
            user.FirstName,
            user.LastName,
            user.Email,
            user.EmailConfirmed,
            Address = user.Address?.ToDto(),
            Roles = User.FindFirstValue(ClaimTypes.Role)
        });
    }

    [HttpGet("auth-status")]
    public ActionResult GetAuthState()
    {
        return Ok(new { IsAuthenticated = User.Identity?.IsAuthenticated ?? false });
    }

    [Authorize]
    [HttpPost("address")]
    public async Task<ActionResult<Address>> CreateOrUpdateAddress(AddressDto addressDto)
    {
        var user = await signInManager.UserManager.GetUserByEmailWithAddress(User);

        if (user.Address == null)
        {
            user.Address = addressDto.ToEntity();
        }
        else 
        {
            user.Address.UpdateFromDto(addressDto);
        }

        var result = await signInManager.UserManager.UpdateAsync(user);

        if (!result.Succeeded) return BadRequest("Problem updating user address");

        return Ok(user.Address.ToDto());
    }

    [Authorize]
    [HttpPost("change-password")]
    public async Task<ActionResult> ChangePassword(ChangePasswordDto changePasswordDto)
    {
        var user = await signInManager.UserManager.GetUserByEmail(User);

        var result = await signInManager.UserManager.ChangePasswordAsync(user,
            changePasswordDto.CurrentPassword, changePasswordDto.NewPassword);

        if (result.Succeeded)
        {
            return Ok("Password updated");
        } 

        return BadRequest("Failed to update password");
    }

    private async Task QueueConfirmationEmail(AppUser user)
    {
        var token = await signInManager.UserManager.GenerateEmailConfirmationTokenAsync(user);
        unit.Repository<OutboxEmail>().Add(emails.ConfirmEmail(user, EncodeToken(token)));
        await unit.Complete();
    }

    private ActionResult IdentityProblem(IdentityResult result)
    {
        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(error.Code, error.Description);
        }

        return ValidationProblem();
    }

    // Tokens contain characters that don't survive a link
    private static string EncodeToken(string token) => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

    private static string? DecodeToken(string code)
    {
        try
        {
            return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(code));
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
