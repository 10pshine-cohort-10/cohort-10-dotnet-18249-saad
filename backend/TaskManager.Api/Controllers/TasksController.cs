using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaskManager.Api.Data;
using TaskManager.Api.Models;
using TaskManager.Api.Services;

namespace TaskManager.Api.Controllers;

[ApiController]
[Route("api/tasks")]
[Authorize]
public class TasksController(TaskService tasks) : ControllerBase
{
    private Caller Caller => new(User.FindFirstValue(ClaimTypes.NameIdentifier)!, User.IsInRole(AppRoles.Admin));

    [HttpGet]
    public Task<List<TaskResponse>> List([FromQuery] TaskFilter filter) => tasks.ListAsync(Caller, filter);

    [HttpGet("counts")]
    public Task<TaskCounts> Counts() => tasks.CountAsync(Caller);

    [HttpGet("{id:int}")]
    public async Task<ActionResult<TaskResponse>> Get(int id) =>
        await tasks.GetAsync(Caller, id) is { } task ? task : NotFound();

    [HttpPost]
    public async Task<ActionResult<TaskResponse>> Create(TaskRequest request)
    {
        var (task, error) = await tasks.CreateAsync(Caller, request);
        return task is null ? SaveFailed(error) : CreatedAtAction(nameof(Get), new { id = task.Id }, task);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<TaskResponse>> Update(int id, TaskRequest request)
    {
        var (task, error) = await tasks.UpdateAsync(Caller, id, request);
        return task is null ? SaveFailed(error) : task;
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id) =>
        await tasks.DeleteAsync(Caller, id) switch
        {
            DeleteResult.Deleted => NoContent(),
            DeleteResult.Forbidden => Forbid(),
            _ => NotFound(),
        };

    private ActionResult SaveFailed(string? assigneeError)
    {
        if (assigneeError is null)
        {
            return NotFound();
        }

        ModelState.AddModelError(nameof(TaskRequest.AssignedToId), assigneeError);
        return ValidationProblem(ModelState);
    }
}
