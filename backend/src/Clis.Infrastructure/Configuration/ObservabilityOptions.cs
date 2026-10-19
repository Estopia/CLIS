namespace Clis.Infrastructure.Configuration;

public sealed class ObservabilityOptions
{
    public const string SectionName = "Observability";

    public bool Enabled { get; set; }
    public string ConnectionString { get; set; } = string.Empty;
}
