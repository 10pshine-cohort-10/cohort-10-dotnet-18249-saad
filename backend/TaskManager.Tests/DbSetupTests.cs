using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaskManager.Api.Data;
using TaskManager.Api.Models;

namespace TaskManager.Tests;

public class DbSetupTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task FailedAdminSetup_LeavesNoAccount_AndNextStartRecovers()
    {
        const string email = "second-admin@example.com";
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var adminRole = db.Roles.Where(r => r.Name == AppRoles.Admin);
        await using var restarted = factory.WithWebHostBuilder(b => b.UseSetting("Admin:Email", email));

        // Hiding the role makes setup fail after the account is created.
        await adminRole.ExecuteUpdateAsync(s => s.SetProperty(r => r.NormalizedName, "HIDDEN"));
        Assert.ThrowsAny<Exception>(() => restarted.CreateClient());
        Assert.False(await db.Users.AnyAsync(u => u.Email == email));

        await adminRole.ExecuteUpdateAsync(s => s.SetProperty(r => r.NormalizedName, "ADMIN"));
        await using var recovered = factory.WithWebHostBuilder(b => b.UseSetting("Admin:Email", email));
        using var client = recovered.CreateClient();
        using var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, factory.Password));
        login.EnsureSuccessStatusCode();
        var user = await login.Content.ReadFromJsonAsync<UserResponse>();
        Assert.Equal([AppRoles.Admin], user!.Roles);
    }
}
