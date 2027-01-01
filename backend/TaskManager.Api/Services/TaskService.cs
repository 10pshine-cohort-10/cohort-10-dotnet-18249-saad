using Microsoft.EntityFrameworkCore;
using TaskManager.Api.Data;
using TaskManager.Api.Models;

namespace TaskManager.Api.Services;

public record Caller(string Id, bool IsAdmin);

/// <summary>Both values are null when the task does not exist or the caller may not see it.</summary>
public record SaveResult(TaskResponse? Task, string? AssigneeError = null);

public enum DeleteResult
{
    Deleted,
    NotFound,
    Forbidden,
}

public class TaskService(AppDbContext db, ILogger<TaskService> logger)
{
    // shortcut: returns every match, add paging when lists grow past a few hundred tasks.
    public Task<List<TaskResponse>> ListAsync(Caller caller, TaskFilter filter)
    {
        var tasks = VisibleTo(caller);
        if (filter.Status is not null) tasks = tasks.Where(t => t.Status == filter.Status);
        if (filter.Priority is not null) tasks = tasks.Where(t => t.Priority == filter.Priority);
        if (!string.IsNullOrEmpty(filter.Category)) tasks = tasks.Where(t => t.Category == filter.Category);
        if (filter.DueFrom is not null) tasks = tasks.Where(t => t.DueDate >= filter.DueFrom);
        if (filter.DueTo is not null) tasks = tasks.Where(t => t.DueDate <= filter.DueTo);

        return ToResponse(tasks
                .OrderBy(t => t.DueDate == null)
                .ThenBy(t => t.DueDate)
                .ThenByDescending(t => t.Priority)
                .ThenBy(t => t.Id))
            .ToListAsync();
    }

    public async Task<TaskCounts> CountAsync(Caller caller)
    {
        var counts = await VisibleTo(caller)
            .GroupBy(t => t.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Status, g => g.Count);
        return new TaskCounts(
            counts.GetValueOrDefault(TaskItemStatus.Pending),
            counts.GetValueOrDefault(TaskItemStatus.InProgress),
            counts.GetValueOrDefault(TaskItemStatus.Completed));
    }

    public Task<TaskResponse?> GetAsync(Caller caller, int id) =>
        ToResponse(VisibleTo(caller).Where(t => t.Id == id)).SingleOrDefaultAsync();

    public async Task<SaveResult> CreateAsync(Caller caller, TaskRequest request)
    {
        var assignee = string.IsNullOrEmpty(request.AssignedToId) ? caller.Id : request.AssignedToId;
        if (await CheckAssigneeAsync(caller, caller.Id, assignee) is { } error)
        {
            return new SaveResult(null, error);
        }

        var task = new TaskItem
        {
            Title = request.Title,
            CreatedAt = DateTimeOffset.UtcNow,
            CreatedById = caller.Id,
            AssignedToId = assignee,
        };
        Apply(request, task);
        db.Tasks.Add(task);
        await db.SaveChangesAsync();
        logger.LogInformation("User {UserId} created task {TaskId}", caller.Id, task.Id);
        return new SaveResult(await GetAsync(caller, task.Id));
    }

    public async Task<SaveResult> UpdateAsync(Caller caller, int id, TaskRequest request)
    {
        var task = await VisibleTo(caller).SingleOrDefaultAsync(t => t.Id == id);
        if (task is null)
        {
            return new SaveResult(null);
        }

        var assignee = string.IsNullOrEmpty(request.AssignedToId) ? task.AssignedToId : request.AssignedToId;
        if (await CheckAssigneeAsync(caller, task.AssignedToId, assignee) is { } error)
        {
            return new SaveResult(null, error);
        }

        task.AssignedToId = assignee;
        Apply(request, task);
        await db.SaveChangesAsync();
        logger.LogInformation("User {UserId} updated task {TaskId}", caller.Id, id);
        return new SaveResult(await GetAsync(caller, id));
    }

    public async Task<DeleteResult> DeleteAsync(Caller caller, int id)
    {
        var task = await VisibleTo(caller).SingleOrDefaultAsync(t => t.Id == id);
        if (task is null)
        {
            return DeleteResult.NotFound;
        }

        if (!caller.IsAdmin && task.CreatedById != caller.Id)
        {
            return DeleteResult.Forbidden;
        }

        db.Tasks.Remove(task);
        await db.SaveChangesAsync();
        logger.LogInformation("User {UserId} deleted task {TaskId}", caller.Id, id);
        return DeleteResult.Deleted;
    }

    // Every query starts here, so nobody can reach another user's tasks.
    private IQueryable<TaskItem> VisibleTo(Caller caller) =>
        db.Tasks.Where(t => caller.IsAdmin || t.CreatedById == caller.Id || t.AssignedToId == caller.Id);

    private async Task<string?> CheckAssigneeAsync(Caller caller, string current, string requested)
    {
        if (requested == current)
        {
            return null;
        }

        if (!caller.IsAdmin)
        {
            return "Only admins can assign tasks to other users.";
        }

        return await db.Users.AnyAsync(u => u.Id == requested) ? null : "This user does not exist.";
    }

    private static void Apply(TaskRequest request, TaskItem task)
    {
        task.Title = request.Title;
        task.Description = request.Description;
        task.Category = request.Category;
        task.Priority = request.Priority!.Value;
        task.Status = request.Status!.Value;
        task.DueDate = request.DueDate;
    }

    private static IQueryable<TaskResponse> ToResponse(IQueryable<TaskItem> tasks) =>
        tasks.Select(t => new TaskResponse(
            t.Id, t.Title, t.Description, t.Category, t.Priority, t.Status, t.DueDate, t.CreatedAt,
            t.CreatedById, t.CreatedBy!.FullName, t.AssignedToId, t.AssignedTo!.FullName));
}
