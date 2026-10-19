namespace Clis.Infrastructure.Configuration;

public sealed class PersistenceOptions
{
    public const string SectionName = "Persistence";

    public bool Enabled { get; set; }
}
