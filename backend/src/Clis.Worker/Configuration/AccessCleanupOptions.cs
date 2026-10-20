using Clis.Infrastructure.Persistence.Access;

namespace Clis.Worker.Configuration;

public sealed class AccessCleanupOptions
{
    public const string SectionName = "AccessCleanup";
    public const int MinimumIntervalSeconds = 5;
    public const int MaximumBatchSize = 5000;

    public int IntervalSeconds { get; set; } = 60;
    public int BatchSize { get; set; } = 500;

    // Months after a revoked or expired membership grant ended before it is erased with its events (ADR-0007).
    public int MembershipRetentionMonths { get; set; } = AccessCleanup.DefaultMembershipRetentionMonths;
}
