using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaskManager.Api.Data;
using TaskManager.Api.Models;

namespace TaskManager.Tests;

public class LoggingTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task UnhandledError_HidesDetailsFromUser_AndLogsThemUnderTheSameTraceId()
    {
        const string cause = "Invalid object name 'Tasks'";
        using var client = factory.CreateHttpsClient();
        using var anonymous = await client.GetAsync("/api/tasks");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal("application/problem+json", anonymous.Content.Headers.ContentType?.MediaType);

        using var register = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest("Test User", "log@example.com", factory.Password));
        register.EnsureSuccessStatusCode();
        var user = await register.Content.ReadFromJsonAsync<UserResponse>();
        using var failedLogin = await client.PostAsJsonAsync("/api/auth/login",
            new LoginRequest("log@example.com", "typed-wrong-password"));
        Assert.Equal(HttpStatusCode.Unauthorized, failedLogin.StatusCode);

        // Breaks the database for real; this test class has its own.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.ExecuteSqlAsync($"DROP TABLE Tasks");
        }

        using var response = await client.GetAsync("/api/tasks");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(cause, body);
        Assert.DoesNotContain("Exception", body);
        var traceId = JsonDocument.Parse(body).RootElement.GetProperty("traceId").GetString()!.Split('-')[1];

        var log = await factory.ReadLogAsync();
        Assert.Contains(log.Split('\n'), line => line.Contains("[ERR]") && line.Contains(traceId));
        Assert.Contains(cause, log);
        Assert.Contains($"User {user!.Id} registered", log);
        Assert.Contains($"Failed login for user {user.Id}", log);
        Assert.DoesNotContain(factory.Password, log);
        Assert.DoesNotContain("typed-wrong-password", log);
    }
}
