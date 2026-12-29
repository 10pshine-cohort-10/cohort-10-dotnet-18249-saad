using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace TaskManager.Api.Data;

public class AppUser : IdentityUser
{
    [MaxLength(100)]
    public required string FullName { get; set; }
}
