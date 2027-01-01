using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace TaskManager.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<AppUser>(options)
{
    public DbSet<TaskItem> Tasks => Set<TaskItem>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Fixed ids and stamps: random ones would make EF see a model change on every run.
        builder.Entity<IdentityRole>().HasData(
            new IdentityRole { Id = "1", Name = AppRoles.Admin, NormalizedName = "ADMIN", ConcurrencyStamp = "1" },
            new IdentityRole { Id = "2", Name = AppRoles.User, NormalizedName = "USER", ConcurrencyStamp = "2" });

        // SQL Server rejects two cascading paths from users to tasks.
        builder.Entity<TaskItem>().HasOne(t => t.CreatedBy).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.Entity<TaskItem>().HasOne(t => t.AssignedTo).WithMany().OnDelete(DeleteBehavior.Restrict);
    }
}
