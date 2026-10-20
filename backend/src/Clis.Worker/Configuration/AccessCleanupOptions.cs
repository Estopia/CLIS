namespace Clis.Worker.Configuration;

public sealed class AccessCleanupOptions
{
    public const string SectionName = "AccessCleanup";
    public const int MinimumIntervalSeconds = 5;
    public const int MaximumBatchSize = 5000;

    public int IntervalSeconds { get; set; } = 60;
    public int BatchSize { get; set; } = 500;
}
