using Microsoft.EntityFrameworkCore;
using backend.Models;

namespace backend.Data;

// Defines the app db context behavior and data used by this feature.
public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    // Register your tables (DbSets) here
    public DbSet<Employee> Employees { get; set; }

    // Handles the model creating event.
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Map to the existing dbo.Employee table
        modelBuilder.Entity<Employee>(entity =>
        {
            entity.ToTable("Employee", "dbo");
        });
    }
}
