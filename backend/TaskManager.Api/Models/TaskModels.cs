using System.ComponentModel.DataAnnotations;
using TaskManager.Api.Data;

namespace TaskManager.Api.Models;

/// <summary>Leave AssignedToId empty to keep the current assignee, or yourself on a new task.</summary>
public record TaskRequest(
    [Required, StringLength(200)] string Title,
    [StringLength(2000)] string? Description,
    [StringLength(50)] string? Category,
    [Required, EnumDataType(typeof(TaskPriority))] TaskPriority? Priority,
    [Required, EnumDataType(typeof(TaskItemStatus))] TaskItemStatus? Status,
    DateOnly? DueDate,
    string? AssignedToId);

public record TaskFilter(
    TaskItemStatus? Status,
    TaskPriority? Priority,
    string? Category,
    DateOnly? DueFrom,
    DateOnly? DueTo);

public record TaskResponse(
    int Id,
    string Title,
    string? Description,
    string? Category,
    TaskPriority Priority,
    TaskItemStatus Status,
    DateOnly? DueDate,
    DateTimeOffset CreatedAt,
    string CreatedById,
    string CreatedByName,
    string AssignedToId,
    string AssignedToName);

public record TaskCounts(int Pending, int InProgress, int Completed);
