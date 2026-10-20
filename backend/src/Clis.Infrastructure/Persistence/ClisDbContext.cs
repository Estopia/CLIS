using Clis.Infrastructure.Persistence.Access;
using Microsoft.EntityFrameworkCore;

namespace Clis.Infrastructure.Persistence;

public sealed class ClisDbContext(DbContextOptions<ClisDbContext> options) : DbContext(options)
{
    public DbSet<SignInTransactionRow> SignInTransactions => Set<SignInTransactionRow>();
    public DbSet<SessionRecordRow> SessionRecords => Set<SessionRecordRow>();
    public DbSet<MembershipGrantRow> MembershipGrants => Set<MembershipGrantRow>();
    public DbSet<MembershipGrantEventRow> MembershipGrantEvents => Set<MembershipGrantEventRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ClisDbContext).Assembly);
}
