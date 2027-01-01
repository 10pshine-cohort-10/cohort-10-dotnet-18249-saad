using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace TaskManager.Api.Data;

public static class DbSetup
{
    // shortcut: migrates on startup, move to a deploy step before running more than one instance.
    public static async Task MigrateAndSeedAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();

        var email = app.Configuration["Admin:Email"];
        var password = app.Configuration["Admin:Password"];
        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
        {
            return;
        }

        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var admin = await users.FindByEmailAsync(email);
        if (admin is null)
        {
            // One transaction, so a failure never leaves an admin account without its role.
            await using var transaction = await db.Database.BeginTransactionAsync();
            admin = new AppUser { UserName = email, Email = email, FullName = "Administrator" };
            ThrowIfFailed(await users.CreateAsync(admin, password));
            ThrowIfFailed(await users.AddToRoleAsync(admin, AppRoles.Admin));
            await transaction.CommitAsync();
            app.Logger.LogInformation("Created admin account {UserId}", admin.Id);
        }
        else if (!await users.IsInRoleAsync(admin, AppRoles.Admin))
        {
            // Never promote an existing account: anyone could have registered this email first.
            throw new InvalidOperationException("Admin:Email belongs to an existing account that is not an admin.");
        }
    }

    private static void ThrowIfFailed(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                "Could not create the admin: " + string.Join(" ", result.Errors.Select(e => e.Description)));
        }
    }
}
