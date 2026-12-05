using System.Globalization;
using System.Text.Json;
using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace FaizaDistribution.Infrastructure;

/// <summary>
/// Builds the technical <c>data_*</c> audit rows for every added, modified or deleted entity.
/// Business events (for example "operation_posted") are written separately through <see cref="Audit"/>.
/// </summary>
internal static class DataChangeAuditor
{
    /// <summary>Fields whose before/after values are recorded. Other fields (hashes, secrets) never reach the journal.</summary>
    private static readonly HashSet<string> AuditedFields =
    [
        "Name", "Code", "Active", "FullName", "Currency", "BalanceLimit", "Amount", "Description", "Date", "Type",
        "Status", "OpeningBalance", "ClosingBalance", "ClosingDifference", "ClosingNote", "ResponsibleId", "CancelReason", "Position",
    ];

    public static AuditEvent[] BuildEvents(ChangeTracker changeTracker, ICurrentActor? actor) =>
        changeTracker.Entries()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Where(entry => IsAudited(entry.Entity))
            .Select(entry => BuildEvent(entry, actor))
            .ToArray();

    /// <summary>Journal and session bookkeeping rows are not audited themselves, otherwise auditing would never end.</summary>
    private static bool IsAudited(object entity) =>
        entity is not (AuditEvent or RefreshToken or LoginAttempt or UserSession or AuditSeal or NumberSequence);

    private static AuditEvent BuildEvent(EntityEntry entry, ICurrentActor? actor)
    {
        var changes = entry.Properties
            .Where(property => AuditedFields.Contains(property.Metadata.Name)
                && (entry.State != EntityState.Modified || property.IsModified))
            .ToDictionary(
                property => property.Metadata.Name,
                property => new
                {
                    before = entry.State == EntityState.Added ? null : Format(property.OriginalValue),
                    after = entry.State == EntityState.Deleted ? null : Format(property.CurrentValue),
                });

        var id = ReadValue(entry, "Id");
        var row = new AuditEvent
        {
            UserId = actor?.UserId,
            Action = "data_" + entry.State.ToString().ToLowerInvariant(),
            Entity = entry.Metadata.ClrType.Name,
            EntityId = id is long number && number > 0 ? number : null,
            Details = JsonSerializer.Serialize(new { changes }),
        };
        row.CashboxId = ReadValue(entry, "CashboxId") as long? ?? (entry.Entity is Cashbox ? row.EntityId : null);
        row.ShiftId = ReadValue(entry, "ShiftId") as long? ?? (entry.Entity is CashShift ? row.EntityId : null);
        row.BranchId = ReadValue(entry, "BranchId") as long? ?? (entry.Entity is Branch ? row.EntityId : null);
        actor?.Context?.ApplyTo(row);
        return row;
    }

    private static object? ReadValue(EntityEntry entry, string propertyName) =>
        entry.Properties.FirstOrDefault(property => property.Metadata.Name == propertyName)?.CurrentValue;

    /// <summary>Money is written with two decimals so the journal never depends on the server culture.</summary>
    private static object? Format(object? value) =>
        value is decimal amount ? amount.ToString("0.00", CultureInfo.InvariantCulture) : value;
}
