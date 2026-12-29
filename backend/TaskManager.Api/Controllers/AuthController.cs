using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TaskManager.Api.Data;
using TaskManager.Api.Models;

namespace TaskManager.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(
    UserManager<AppUser> users,
    SignInManager<AppUser> signIn,
    AppDbContext db) : ControllerBase
{
    [HttpPost("register")]
    public async Task<ActionResult<UserResponse>> Register(RegisterRequest request)
    {
        var user = new AppUser { UserName = request.Email, Email = request.Email, FullName = request.FullName };

        // One transaction, so a failure never leaves an account without a role.
        await using var transaction = await db.Database.BeginTransactionAsync();
        IdentityResult result;
        try
        {
            result = await users.CreateAsync(user, request.Password);
        }
        catch (DbUpdateException e) when (e.InnerException is SqlException { Number: 2601 or 2627 })
        {
            // Unique index violation: someone registered this email after Identity checked it.
            result = IdentityResult.Failed(users.ErrorDescriber.DuplicateEmail(request.Email));
        }

        if (result.Succeeded)
        {
            result = await users.AddToRoleAsync(user, AppRoles.User);
        }

        if (!result.Succeeded)
        {
            // The username is the email, so a duplicate would otherwise be reported twice.
            foreach (var error in result.Errors.Where(e => e.Code != nameof(IdentityErrorDescriber.DuplicateUserName)))
            {
                ModelState.AddModelError(error.Code, error.Description);
            }

            return ValidationProblem(ModelState);
        }

        await transaction.CommitAsync();
        await signIn.SignInAsync(user, isPersistent: false);
        return await ToResponseAsync(user);
    }

    [HttpPost("login")]
    public async Task<ActionResult<UserResponse>> Login(LoginRequest request)
    {
        var user = await users.FindByEmailAsync(request.Email);
        if (user is null ||
            !(await signIn.PasswordSignInAsync(user, request.Password, isPersistent: false, lockoutOnFailure: true)).Succeeded)
        {
            // Same answer for unknown, wrong and locked, so it does not reveal which emails exist.
            return Problem("Invalid email or password.", statusCode: StatusCodes.Status401Unauthorized);
        }

        return await ToResponseAsync(user);
    }

    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await signIn.SignOutAsync();
        return NoContent();
    }

    [Authorize]
    [HttpGet("me")]
    public async Task<ActionResult<UserResponse>> Me()
    {
        var user = await users.GetUserAsync(User);
        return user is null ? Unauthorized() : await ToResponseAsync(user);
    }

    private async Task<UserResponse> ToResponseAsync(AppUser user) =>
        new(user.Id, user.FullName, user.Email!, await users.GetRolesAsync(user));
}
