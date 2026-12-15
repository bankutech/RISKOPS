using Microsoft.EntityFrameworkCore;
using RiskOps.Application.Abstractions;
using RiskOps.Domain.Common;

namespace RiskOps.Application.Services;

public static class CodeAndConcurrencyHelper
{
    public static string EncodeRowVersion(byte[]? rowVersion) =>
        rowVersion is { Length: > 0 } ? Convert.ToBase64String(rowVersion) : string.Empty;

    public static byte[]? DecodeRowVersion(string? encoded)
    {
        if (string.IsNullOrWhiteSpace(encoded)) return null;
        try
        {
            return Convert.FromBase64String(encoded);
        }
        catch (FormatException)
        {
            throw new ValidationDomainException("Invalid concurrency token (rowVersion).");
        }
    }

    public static void EnsureRowVersionMatches(byte[] current, string? providedBase64)
    {
        var provided = DecodeRowVersion(providedBase64);
        if (provided is null || provided.Length == 0 || current.Length == 0)
            return;

        if (!current.AsSpan().SequenceEqual(provided))
        {
            throw new ConflictException(
                "This record was modified by another user. Please refresh and try again.",
                "concurrency_conflict");
        }
    }

    public static async Task<string> GenerateCodeAsync(
        IRiskOpsDbContext db,
        Guid organizationId,
        string prefix,
        Func<Task<List<string>>> fetchExistingCodes,
        CancellationToken cancellationToken = default)
    {
        _ = db;
        _ = organizationId;
        _ = cancellationToken;

        var codes = await fetchExistingCodes();
        var maxSeq = 0;
        var fullPrefix = $"{prefix}-";

        foreach (var code in codes)
        {
            if (code.StartsWith(fullPrefix, StringComparison.OrdinalIgnoreCase))
            {
                var suffix = code[fullPrefix.Length..];
                if (int.TryParse(suffix, out var parsed) && parsed > maxSeq)
                    maxSeq = parsed;
            }
        }

        return $"{fullPrefix}{(maxSeq + 1):D4}";
    }

    public static string EscapeCsv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        // Neutralize spreadsheet formula injection (=, +, -, @)
        var sanitized = value;
        if (sanitized[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
            sanitized = "'" + sanitized;

        if (sanitized.Contains('"') || sanitized.Contains(',') || sanitized.Contains('\n') || sanitized.Contains('\r'))
            return "\"" + sanitized.Replace("\"", "\"\"") + "\"";

        return sanitized;
    }

    public static async Task<string> NextFacilityCodeAsync(IRiskOpsDbContext db, Guid orgId, CancellationToken ct) =>
        await GenerateCodeAsync(db, orgId, "FAC", () =>
            db.Facilities.AsNoTracking().Where(f => f.OrganizationId == orgId).Select(f => f.Code).ToListAsync(ct), ct);

    public static async Task<string> NextAssetTagAsync(IRiskOpsDbContext db, Guid orgId, CancellationToken ct) =>
        await GenerateCodeAsync(db, orgId, "AST", () =>
            db.Assets.AsNoTracking().Where(a => a.OrganizationId == orgId).Select(a => a.AssetTag).ToListAsync(ct), ct);

    public static async Task<string> NextInspectionNumberAsync(IRiskOpsDbContext db, Guid orgId, int year, CancellationToken ct) =>
        await GenerateCodeAsync(db, orgId, $"INS-{year}", () =>
            db.Inspections.AsNoTracking().Where(i => i.OrganizationId == orgId).Select(i => i.InspectionNumber).ToListAsync(ct), ct);

    public static async Task<string> NextFindingCodeAsync(IRiskOpsDbContext db, Guid orgId, int year, CancellationToken ct) =>
        await GenerateCodeAsync(db, orgId, $"RSK-{year}", () =>
            db.RiskFindings.AsNoTracking().Where(r => r.OrganizationId == orgId).Select(r => r.FindingCode).ToListAsync(ct), ct);

    public static async Task<string> NextActionCodeAsync(IRiskOpsDbContext db, Guid orgId, int year, CancellationToken ct) =>
        await GenerateCodeAsync(db, orgId, $"ACT-{year}", () =>
            db.CorrectiveActions.AsNoTracking().Where(a => a.OrganizationId == orgId).Select(a => a.ActionCode).ToListAsync(ct), ct);
}
