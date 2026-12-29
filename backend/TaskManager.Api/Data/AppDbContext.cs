using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace TaskManager.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<AppUser>(options)
{
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Fixed ids and stamps: random ones would make EF see a model change on every run.
        builder.Entity<IdentityRole>().HasData(
            new IdentityRole { Id = "1", Name = AppRoles.Admin, NormalizedName = "ADMIN", ConcurrencyStamp = "1" },
            new IdentityRole { Id = "2", Name = AppRoles.User, NormalizedName = "USER", ConcurrencyStamp = "2" });
    }
}
