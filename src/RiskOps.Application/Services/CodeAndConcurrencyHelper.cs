using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using RiskOps.Application.Abstractions;
using RiskOps.Domain.Common;
using RiskOps.Domain.Entities;

namespace RiskOps.Application.Services;

public static class CodeAndConcurrencyHelper
{
    public const string IdempotencyHeaderName = "Idempotency-Key";
    private static readonly JsonSerializerOptions IdempotencyJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    public static bool IsUniqueConstraintViolation(DbUpdateException ex)
    {
        var msg = ex.InnerException?.Message ?? ex.Message;
        return msg.Contains("UNIQUE constraint failed", StringComparison.OrdinalIgnoreCase)
               || msg.Contains("duplicate key", StringComparison.OrdinalIgnoreCase)
               || msg.Contains("Cannot insert duplicate key", StringComparison.OrdinalIgnoreCase)
               || msg.Contains("violation of UNIQUE KEY", StringComparison.OrdinalIgnoreCase)
               || msg.Contains("2601")
               || msg.Contains("2627");
    }

    /// <summary>
    /// Retries SaveChangesAsync when concurrent inserts collide on a unique human-readable code index
    /// (e.g. FAC-0006, RSK-2026-0017). Non-unique database errors propagate immediately.
    /// </summary>
    public static async Task SaveWithUniqueCodeRetryAsync(
        IRiskOpsDbContext db,
        Func<CancellationToken, Task<string>> generateCodeAsync,
        Action<string> assignCode,
        CancellationToken ct,
        int maxAttempts = 3)
    {
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            var code = await generateCodeAsync(ct);
            assignCode(code);
            try
            {
                await db.SaveChangesAsync(ct);
                return;
            }
            catch (DbUpdateException ex) when (attempt < maxAttempts && IsUniqueConstraintViolation(ex))
            {
                // Regenerate the next sequential code on the next loop iteration.
            }
        }
    }

    public static string? ValidateIdempotencyKey(string? rawKey)
    {
        if (string.IsNullOrWhiteSpace(rawKey)) return null;
        var trimmed = rawKey.Trim();
        if (trimmed.Length > 128)
            throw new ValidationDomainException("Idempotency-Key header must be 128 characters or fewer.");
        return trimmed;
    }

    public static void ValidateDateRange(DateTime? fromUtc, DateTime? toUtc)
    {
        if (fromUtc.HasValue && toUtc.HasValue && fromUtc.Value > toUtc.Value)
            throw new ValidationDomainException("Start date (fromUtc) must be earlier than or equal to end date (toUtc).");
    }

    public static async Task<string?> FindIdempotentResponseAsync(
        IRiskOpsDbContext db,
        Guid orgId,
        Guid userId,
        string routeKey,
        string? idempotencyKey,
        CancellationToken ct)
    {
        if (string.IsNullOrEmpty(idempotencyKey)) return null;
        var cutoff = DateTime.UtcNow.AddHours(-24);
        return await db.IdempotencyRecords.AsNoTracking()
            .Where(r => r.OrganizationId == orgId &&
                        r.UserId == userId &&
                        r.RouteKey == routeKey &&
                        r.IdempotencyKey == idempotencyKey &&
                        r.CreatedAt >= cutoff)
            .Select(r => r.ResponseJson)
            .FirstOrDefaultAsync(ct);
    }

    public static async Task StoreIdempotentResponseAsync<TPayload>(
        IRiskOpsDbContext db,
        Guid orgId,
        Guid userId,
        string routeKey,
        string? idempotencyKey,
        int statusCode,
        TPayload payload,
        CancellationToken ct)
    {
        if (string.IsNullOrEmpty(idempotencyKey)) return;
        db.IdempotencyRecords.Add(new IdempotencyRecord
        {
            OrganizationId = orgId,
            UserId = userId,
            RouteKey = routeKey,
            IdempotencyKey = idempotencyKey,
            StatusCode = statusCode,
            ResponseJson = JsonSerializer.Serialize(payload, IdempotencyJsonOptions),
            CreatedAt = DateTime.UtcNow
        });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            // Parallel duplicate request already persisted the idempotency record.
        }
    }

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

    public static async Task<string> NextImpairmentCodeAsync(IRiskOpsDbContext db, Guid orgId, int year, CancellationToken ct)
    {
        var prefix = $"IMP-{year}";
        var fullPrefix = $"{prefix}-";
        var latest = await db.ImpairmentPermits.AsNoTracking()
            .Where(p => p.OrganizationId == orgId && p.PermitCode.StartsWith(fullPrefix))
            .OrderByDescending(p => p.PermitCode.Length)
            .ThenByDescending(p => p.PermitCode)
            .Select(p => p.PermitCode)
            .FirstOrDefaultAsync(ct);
        return NextFormattedCode(prefix, latest);
    }
}
