namespace Clis.Api.Configuration;

public sealed class AzureAdOptions
{
    public const string SectionName = "AzureAd";

    public bool Enabled { get; set; }
    public string TenantId { get; set; } = string.Empty;
    public string ClientId { get; set; } = string.Empty;
    public string Audience { get; set; } = string.Empty;
    public string[] AllowedClientIds { get; set; } = [];
}
