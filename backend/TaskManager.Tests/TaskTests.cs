using System.Net;
using System.Net.Http.Json;
using TaskManager.Api.Data;
using TaskManager.Api.Models;

namespace TaskManager.Tests;

public class TaskTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly DateOnly Jan10 = new(2027, 1, 10);

    private static TaskRequest NewTask(
        string title = "Task",
        string? category = null,
        TaskPriority priority = TaskPriority.Medium,
        TaskItemStatus status = TaskItemStatus.Pending,
        DateOnly? due = null,
        string? assignedTo = null) =>
        new(title, null, category, priority, status, due, assignedTo);

    private async Task<(HttpClient Client, string Id)> NewUserAsync()
    {
        var client = factory.CreateHttpsClient();
        using var response = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest("Test User", $"{Guid.NewGuid():N}@example.com", factory.Password));
        response.EnsureSuccessStatusCode();
        var user = await response.Content.ReadFromJsonAsync<UserResponse>();
        Assert.NotNull(user);
        return (client, user.Id);
    }

    private async Task<HttpClient> AdminAsync()
    {
        var client = factory.CreateHttpsClient();
        using var response = await client.PostAsJsonAsync("/api/auth/login",
            new LoginRequest(ApiFactory.AdminEmail, factory.Password));
        response.EnsureSuccessStatusCode();
        return client;
    }

    private static async Task<TaskResponse> CreateAsync(HttpClient client, TaskRequest request)
    {
        using var response = await client.PostAsJsonAsync("/api/tasks", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var task = await response.Content.ReadFromJsonAsync<TaskResponse>();
        Assert.NotNull(task);
        return task;
    }

    private static async Task<HttpStatusCode> StatusAsync(Task<HttpResponseMessage> request)
    {
        using var response = await request;
        return response.StatusCode;
    }

    [Fact]
    public async Task Tasks_RequireLogin()
    {
        using var client = factory.CreateHttpsClient();

        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(client.GetAsync("/api/tasks")));
    }

    [Fact]
    public async Task Create_Update_Delete_RoundTrip()
    {
        var (client, userId) = await NewUserAsync();
        using var _ = client;

        var created = await CreateAsync(client, NewTask("Write report", "Work", TaskPriority.High, due: Jan10));
        Assert.Equal(userId, created.CreatedById);
        Assert.Equal(userId, created.AssignedToId);
        Assert.Equal(created, await client.GetFromJsonAsync<TaskResponse>($"/api/tasks/{created.Id}"));

        using var update = await client.PutAsJsonAsync($"/api/tasks/{created.Id}",
            NewTask("Send report", "Home", TaskPriority.Low, TaskItemStatus.Completed));
        update.EnsureSuccessStatusCode();
        var updated = await update.Content.ReadFromJsonAsync<TaskResponse>();
        Assert.Equal(created with
        {
            Title = "Send report",
            Category = "Home",
            Priority = TaskPriority.Low,
            Status = TaskItemStatus.Completed,
            DueDate = null,
        }, updated);

        Assert.Equal(HttpStatusCode.NoContent, await StatusAsync(client.DeleteAsync($"/api/tasks/{created.Id}")));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(client.GetAsync($"/api/tasks/{created.Id}")));
    }

    [Theory]
    [InlineData("""{"title":" ","priority":"Low","status":"Pending"}""")]
    [InlineData("""{"title":"No status","priority":"Low"}""")]
    [InlineData("""{"title":"Unknown name","priority":"Urgent","status":"Pending"}""")]
    [InlineData("""{"title":"Unknown number","priority":99,"status":"Pending"}""")]
    [InlineData("""{"title":"Bad date","priority":"Low","status":"Pending","dueDate":"2027-02-30"}""")]
    public async Task Create_RejectsInvalidInput(string json)
    {
        var (client, _) = await NewUserAsync();
        using var c = client;
        using var body = new StringContent(json, System.Text.Encoding.UTF8, "application/json");

        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(client.PostAsync("/api/tasks", body)));
    }

    [Theory]
    [InlineData("", "soon,later,undated")]
    [InlineData("?status=Completed", "later")]
    [InlineData("?priority=High", "soon")]
    [InlineData("?category=work", "soon,undated")]
    [InlineData("?dueFrom=2027-01-11", "later")]
    [InlineData("?dueTo=2027-01-10", "soon")]
    [InlineData("?category=Work&status=Completed", "")]
    public async Task List_FiltersAndSortsByDueDate(string query, string expected)
    {
        var (client, _) = await NewUserAsync();
        using var c = client;
        await CreateAsync(client, NewTask("undated", "Work"));
        await CreateAsync(client, NewTask("later", "Home", status: TaskItemStatus.Completed, due: Jan10.AddDays(5)));
        await CreateAsync(client, NewTask("soon", "Work", TaskPriority.High, due: Jan10));

        var tasks = await client.GetFromJsonAsync<List<TaskResponse>>("/api/tasks" + query);

        Assert.NotNull(tasks);
        Assert.Equal(expected, string.Join(",", tasks.Select(t => t.Title)));
    }

    [Fact]
    public async Task List_RejectsUnknownStatus()
    {
        var (client, _) = await NewUserAsync();
        using var c = client;

        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(client.GetAsync("/api/tasks?status=Nope")));
    }

    [Fact]
    public async Task OtherUsersTasks_AreHidden_ButAdminSeesThem()
    {
        var (owner, _) = await NewUserAsync();
        var (stranger, _) = await NewUserAsync();
        using var o = owner;
        using var s = stranger;
        using var admin = await AdminAsync();
        var task = await CreateAsync(owner, NewTask(status: TaskItemStatus.InProgress));
        var url = $"/api/tasks/{task.Id}";

        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(stranger.GetAsync(url)));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(stranger.PutAsJsonAsync(url, NewTask("Stolen"))));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(stranger.DeleteAsync(url)));
        Assert.Empty((await stranger.GetFromJsonAsync<List<TaskResponse>>("/api/tasks"))!);
        Assert.Equal(new TaskCounts(0, 0, 0), await stranger.GetFromJsonAsync<TaskCounts>("/api/tasks/counts"));

        Assert.Equal(new TaskCounts(0, 1, 0), await owner.GetFromJsonAsync<TaskCounts>("/api/tasks/counts"));
        Assert.Equal(task, await admin.GetFromJsonAsync<TaskResponse>(url));
        Assert.True((await admin.GetFromJsonAsync<TaskCounts>("/api/tasks/counts"))!.InProgress >= 1);
    }

    [Fact]
    public async Task EmptyAssignee_MeansYourselfOnCreate_AndNoChangeOnUpdate()
    {
        var (user, userId) = await NewUserAsync();
        using var u = user;
        using var admin = await AdminAsync();

        var task = await CreateAsync(user, NewTask(assignedTo: ""));
        Assert.Equal(userId, task.AssignedToId);

        using var update = await admin.PutAsJsonAsync($"/api/tasks/{task.Id}", NewTask(assignedTo: ""));
        update.EnsureSuccessStatusCode();
        Assert.Equal(userId, (await update.Content.ReadFromJsonAsync<TaskResponse>())!.AssignedToId);
    }

    [Fact]
    public async Task Assigning_IsAdminOnly_AndAssigneeCanEditButNotDelete()
    {
        var (user, userId) = await NewUserAsync();
        var (other, otherId) = await NewUserAsync();
        using var u = user;
        using var o = other;
        using var admin = await AdminAsync();

        Assert.Equal(HttpStatusCode.BadRequest,
            await StatusAsync(user.PostAsJsonAsync("/api/tasks", NewTask(assignedTo: otherId))));
        Assert.Equal(HttpStatusCode.BadRequest,
            await StatusAsync(admin.PostAsJsonAsync("/api/tasks", NewTask(assignedTo: "missing"))));

        var task = await CreateAsync(admin, NewTask(assignedTo: userId));
        var url = $"/api/tasks/{task.Id}";

        using var edit = await user.PutAsJsonAsync(url, NewTask(status: TaskItemStatus.Completed));
        edit.EnsureSuccessStatusCode();
        var edited = await user.GetFromJsonAsync<TaskResponse>(url);
        Assert.Equal(userId, edited!.AssignedToId);
        Assert.Equal(TaskItemStatus.Completed, edited.Status);
        Assert.Equal(HttpStatusCode.BadRequest,
            await StatusAsync(user.PutAsJsonAsync(url, NewTask(assignedTo: otherId))));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(user.DeleteAsync(url)));

        using var reassign = await admin.PutAsJsonAsync(url, NewTask(assignedTo: otherId));
        reassign.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(other.GetAsync(url)));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(user.GetAsync(url)));
    }
}
