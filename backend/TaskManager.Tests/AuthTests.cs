using System.Net;
using System.Net.Http.Json;
using TaskManager.Api.Data;
using TaskManager.Api.Models;

namespace TaskManager.Tests;

public class AuthTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static string NewEmail() => $"{Guid.NewGuid():N}@example.com";

    private Task<HttpResponseMessage> RegisterAsync(HttpClient client, string email, string? password = null) =>
        client.PostAsJsonAsync("/api/auth/register", new RegisterRequest("Test User", email, password ?? factory.Password));

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string email, string password) =>
        client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));

    [Fact]
    public async Task Register_SignsInAsRegularUser_AndLogoutEndsSession()
    {
        using var client = factory.CreateHttpsClient();
        var email = NewEmail();

        using var register = await RegisterAsync(client, email);
        Assert.Equal(HttpStatusCode.OK, register.StatusCode);
        var cookie = Assert.Single(register.Headers.GetValues("Set-Cookie")).ToLowerInvariant();
        Assert.Contains("httponly", cookie);
        Assert.Contains("secure", cookie);
        Assert.Contains("samesite=strict", cookie);

        var me = await client.GetFromJsonAsync<UserResponse>("/api/auth/me");
        Assert.NotNull(me);
        Assert.Equal(email, me.Email);
        Assert.Equal([AppRoles.User], me.Roles);

        using var logout = await client.PostAsync("/api/auth/logout", null);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        using var afterLogout = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, afterLogout.StatusCode);
    }

    [Fact]
    public async Task Register_RejectsDuplicateEmail()
    {
        using var client = factory.CreateHttpsClient();
        var email = NewEmail();
        using var first = await RegisterAsync(client, email);
        first.EnsureSuccessStatusCode();

        using var second = await RegisterAsync(client, email.ToUpperInvariant());

        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
        var body = await second.Content.ReadAsStringAsync();
        Assert.Contains("DuplicateEmail", body);
        Assert.DoesNotContain("DuplicateUserName", body);
    }

    [Fact]
    public async Task Register_SameEmailAtTheSameTime_CreatesOneAccountAndNoServerErrors()
    {
        using var client = factory.CreateHttpsClient();
        var email = NewEmail();

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => RegisterAsync(client, email)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        foreach (var rejected in responses.Where(r => r.StatusCode != HttpStatusCode.OK))
        {
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
            Assert.Contains("DuplicateEmail", await rejected.Content.ReadAsStringAsync());
        }
    }

    [Theory]
    [InlineData("not-an-email", null)]
    [InlineData("weak@example.com", "abc")]
    public async Task Register_RejectsInvalidInput(string email, string? password)
    {
        using var client = factory.CreateHttpsClient();

        using var response = await RegisterAsync(client, email, password);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Login_WrongPasswordAndUnknownEmail_GetTheSameAnswer()
    {
        using var client = factory.CreateHttpsClient();
        var email = NewEmail();
        using var register = await RegisterAsync(client, email);
        register.EnsureSuccessStatusCode();

        using var wrongPassword = await LoginAsync(client, email, "wrong");
        using var unknownEmail = await LoginAsync(client, NewEmail(), "wrong");

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);
        Assert.Contains("Invalid email or password.", await wrongPassword.Content.ReadAsStringAsync());
        Assert.Contains("Invalid email or password.", await unknownEmail.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(4, HttpStatusCode.OK)]
    [InlineData(5, HttpStatusCode.Unauthorized)]
    public async Task Login_LocksAccountAfterFiveWrongPasswords(int wrongAttempts, HttpStatusCode expected)
    {
        using var client = factory.CreateHttpsClient();
        var email = NewEmail();
        using var register = await RegisterAsync(client, email);
        register.EnsureSuccessStatusCode();
        for (var i = 0; i < wrongAttempts; i++)
        {
            using var _ = await LoginAsync(client, email, "wrong");
        }

        using var response = await LoginAsync(client, email, factory.Password);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task UserList_IsAdminOnly()
    {
        using var anonymous = factory.CreateHttpsClient();
        using var anonymousResponse = await anonymous.GetAsync("/api/users");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousResponse.StatusCode);

        using var user = factory.CreateHttpsClient();
        using var register = await RegisterAsync(user, NewEmail());
        register.EnsureSuccessStatusCode();
        using var userResponse = await user.GetAsync("/api/users");
        Assert.Equal(HttpStatusCode.Forbidden, userResponse.StatusCode);

        using var admin = factory.CreateHttpsClient();
        using var login = await LoginAsync(admin, ApiFactory.AdminEmail, factory.Password);
        login.EnsureSuccessStatusCode();
        var list = await admin.GetFromJsonAsync<List<UserSummary>>("/api/users");
        Assert.NotNull(list);
        Assert.Contains(list, u => u.Email == ApiFactory.AdminEmail);
    }
}
