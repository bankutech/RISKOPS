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

    public static string NextFormattedCode(string prefix, string? latestCode)
    {
        var fullPrefix = $"{prefix}-";
        var maxSeq = 0;
        if (!string.IsNullOrEmpty(latestCode) && latestCode.StartsWith(fullPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var suffix = latestCode[fullPrefix.Length..];
            if (int.TryParse(suffix, out var parsed))
                maxSeq = parsed;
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

    // Uses indexed prefix range lookup + ORDER BY DESC LIMIT 1 instead of scanning all org codes into memory.
    public static async Task<string> NextFacilityCodeAsync(IRiskOpsDbContext db, Guid orgId, CancellationToken ct)
    {
        const string prefix = "FAC";
        var fullPrefix = $"{prefix}-";
        var latest = await db.Facilities.AsNoTracking()
            .Where(f => f.OrganizationId == orgId && f.Code.StartsWith(fullPrefix))
            .OrderByDescending(f => f.Code.Length)
            .ThenByDescending(f => f.Code)
            .Select(f => f.Code)
            .FirstOrDefaultAsync(ct);
        return NextFormattedCode(prefix, latest);
    }

    public static async Task<string> NextAssetTagAsync(IRiskOpsDbContext db, Guid orgId, CancellationToken ct)
    {
        const string prefix = "AST";
        var fullPrefix = $"{prefix}-";
        var latest = await db.Assets.AsNoTracking()
            .Where(a => a.OrganizationId == orgId && a.AssetTag.StartsWith(fullPrefix))
            .OrderByDescending(a => a.AssetTag.Length)
            .ThenByDescending(a => a.AssetTag)
            .Select(a => a.AssetTag)
            .FirstOrDefaultAsync(ct);
        return NextFormattedCode(prefix, latest);
    }

    public static async Task<string> NextInspectionNumberAsync(IRiskOpsDbContext db, Guid orgId, int year, CancellationToken ct)
    {
        var prefix = $"INS-{year}";
        var fullPrefix = $"{prefix}-";
        var latest = await db.Inspections.AsNoTracking()
            .Where(i => i.OrganizationId == orgId && i.InspectionNumber.StartsWith(fullPrefix))
            .OrderByDescending(i => i.InspectionNumber.Length)
            .ThenByDescending(i => i.InspectionNumber)
            .Select(i => i.InspectionNumber)
            .FirstOrDefaultAsync(ct);
        return NextFormattedCode(prefix, latest);
    }

    public static async Task<string> NextFindingCodeAsync(IRiskOpsDbContext db, Guid orgId, int year, CancellationToken ct)
    {
        var prefix = $"RSK-{year}";
        var fullPrefix = $"{prefix}-";
        var latest = await db.RiskFindings.AsNoTracking()
            .Where(r => r.OrganizationId == orgId && r.FindingCode.StartsWith(fullPrefix))
            .OrderByDescending(r => r.FindingCode.Length)
            .ThenByDescending(r => r.FindingCode)
            .Select(r => r.FindingCode)
            .FirstOrDefaultAsync(ct);
        return NextFormattedCode(prefix, latest);
    }

    public static async Task<string> NextActionCodeAsync(IRiskOpsDbContext db, Guid orgId, int year, CancellationToken ct)
    {
        var prefix = $"ACT-{year}";
        var fullPrefix = $"{prefix}-";
        var latest = await db.CorrectiveActions.AsNoTracking()
            .Where(a => a.OrganizationId == orgId && a.ActionCode.StartsWith(fullPrefix))
            .OrderByDescending(a => a.ActionCode.Length)
            .ThenByDescending(a => a.ActionCode)
            .Select(a => a.ActionCode)
            .FirstOrDefaultAsync(ct);
        return NextFormattedCode(prefix, latest);
    }
}
