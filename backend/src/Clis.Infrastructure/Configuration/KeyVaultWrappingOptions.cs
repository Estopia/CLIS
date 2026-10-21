namespace Clis.Infrastructure.Configuration;

/// <summary>
/// Disabled by default. SyntheticDevelopmentApproved is a technical development gate, not approval
/// to retain real identities or membership. VaultRegion is a declaration, not proof of residency.
/// </summary>
public sealed class KeyVaultWrappingOptions
{
    public const string SectionName = "KeyVaultWrapping";

    public bool Enabled { get; set; }
    public bool SyntheticDevelopmentApproved { get; set; }
    public string KeyId { get; set; } = "";
    public string VaultRegion { get; set; } = "";

    /// <summary>Client ID of a user-assigned managed identity; empty selects the system-assigned identity.</summary>
    public string UserAssignedClientId { get; set; } = "";
}
