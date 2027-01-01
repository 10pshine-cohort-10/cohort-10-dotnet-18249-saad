using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaskManager.Api.Data;

namespace TaskManager.Tests;

/// <summary>Runs the real API against its own throwaway LocalDB database.</summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string AdminEmail = "admin@example.com";

    private readonly string _database = $"TaskManagerTests_{Guid.NewGuid():N}";

    private readonly string _logs = Directory.CreateTempSubdirectory("TaskManagerTests").FullName;

    public string Password { get; } = $"Aa1!{Guid.NewGuid()}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Default",
            $@"Server=(localdb)\MSSQLLocalDB;Database={_database};Trusted_Connection=True");
        builder.UseSetting("LogFile", Path.Combine(_logs, ".log"));
        builder.UseSetting("Admin:Email", AdminEmail);
        builder.UseSetting("Admin:Password", Password);
    }

    // https, because the login cookie is only sent over secure connections.
    public HttpClient CreateHttpsClient() =>
        CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });

    public async Task<string> ReadLogAsync()
    {
        // The API still has the file open, so it must be opened for shared reading.
        await using var file = new FileStream(
            Assert.Single(Directory.GetFiles(_logs)), FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(file);
        return await reader.ReadToEndAsync();
    }

    Task IAsyncLifetime.InitializeAsync() => Task.CompletedTask;

    async Task IAsyncLifetime.DisposeAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureDeletedAsync();
    }
}
