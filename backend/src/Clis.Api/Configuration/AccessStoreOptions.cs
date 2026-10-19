namespace Clis.Api.Configuration;

public sealed class AccessStoreOptions
{
    public const string SectionName = "AccessStore";
    public const string RequiredRole = "clis.access.store";

    public bool Enabled { get; set; }
    public string[] WorkloadClientIds { get; set; } = [];
    public int PermitLimitPerMinute { get; set; } = 600;
    public int ReadPermitLimitPerMinute { get; set; } = 1200;
}
