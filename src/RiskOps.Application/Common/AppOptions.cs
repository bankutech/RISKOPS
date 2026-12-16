namespace RiskOps.Application.Common;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";
    public string Issuer { get; set; } = "RiskOps.Api";
    public string Audience { get; set; } = "RiskOps.Web";
    public string SigningKey { get; set; } = string.Empty;
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 7;
}

public sealed class StorageOptions
{
    public const string SectionName = "Storage";
    public string Provider { get; set; } = "Local"; // Local | AzureBlob
    public string LocalBasePath { get; set; } = "uploads";
    public long MaxFileSizeBytes { get; set; } = 10 * 1024 * 1024; // 10 MB
    /// <summary>Preferred passwordless endpoint (e.g. https://acct.blob.core.windows.net) using Managed Identity / DefaultAzureCredential.</summary>
    public string? AzureBlobServiceUri { get; set; }
    /// <summary>Optional connection-string fallback (e.g. local Azurite emulator or non-MI hosting).</summary>
    public string? AzureBlobConnectionString { get; set; }
    public string AzureBlobContainerName { get; set; } = "riskops-attachments";
}

public sealed class SeedOptions
{
    public const string SectionName = "Seed";
    public bool Enabled { get; set; }
    public string? DemoUserPassword { get; set; }
}

public sealed class CorsOptions
{
    public const string SectionName = "Cors";
    public string[] AllowedOrigins { get; set; } = ["http://localhost:5173"];
}

public sealed class OverdueEscalationOptions
{
    public const string SectionName = "OverdueEscalation";
    public bool Enabled { get; set; } = true;
    public int IntervalMinutes { get; set; } = 30;
}
