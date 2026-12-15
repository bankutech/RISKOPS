using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using RiskOps.Domain.Common;

namespace RiskOps.Infrastructure.Persistence;

/// <summary>
/// Enforces UTC CreatedAt/UpdatedAt timestamps and blocks any update or deletion of append-only records
/// (AuditLog, RiskAssessment, ActionHistory) at the persistence boundary.
/// </summary>
public sealed class AuditSaveChangesInterceptor : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ApplyRules(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        ApplyRules(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private static void ApplyRules(DbContext? context)
    {
        if (context is null) return;

        var now = DateTime.UtcNow;

        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.Entity is IAppendOnly && entry.State is EntityState.Modified or EntityState.Deleted)
            {
                throw new InvalidOperationException(
                    $"Entity '{entry.Entity.GetType().Name}' is append-only and cannot be modified or deleted.");
            }

            if (entry.Entity is AuditableEntity auditable)
            {
                if (entry.State == EntityState.Added)
                {
                    if (auditable.CreatedAt == default)
                        auditable.CreatedAt = now;
                }
                else if (entry.State == EntityState.Modified)
                {
                    auditable.UpdatedAt = now;
                }
            }

            // Ensure non-SQL-Server test providers (e.g., SQLite) always get updated RowVersion bytes
            if (context.Database.ProviderName?.Contains("SqlServer", StringComparison.OrdinalIgnoreCase) != true
                && entry.Entity is IHasRowVersion versioned
                && entry.State is EntityState.Added or EntityState.Modified)
            {
                versioned.RowVersion = Guid.NewGuid().ToByteArray();
            }
        }
    }
}
