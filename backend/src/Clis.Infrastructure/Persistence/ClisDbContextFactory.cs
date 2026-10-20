using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Clis.Infrastructure.Persistence;

/// <summary>Design-time only. The placeholder server name is never connected to.</summary>
internal sealed class ClisDbContextFactory : IDesignTimeDbContextFactory<ClisDbContext>
{
    public ClisDbContext CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<ClisDbContext>()
        .UseSqlServer("Server=design-time.invalid;Database=design-time;Encrypt=True").Options);
}
