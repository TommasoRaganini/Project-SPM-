using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Repositories;

internal static class PostgreSqlConcurrencyLocks
{
    public static async Task<bool> LockOpenItineraryAsync(
        ApplicationDbContext context,
        Guid itineraryId,
        CancellationToken cancellationToken)
    {
        // A shared row lock allows concurrent submissions while serializing closure with this write.
        var openItineraries = await context.Database.SqlQuery<Guid>($"""
            SELECT "Id" FROM itineraries
            WHERE "Id" = {itineraryId} AND "ParticipationStatus" = 'Open' AND "Status" = 'Published'
            FOR SHARE
            """).ToListAsync(cancellationToken);

        return openItineraries.Count > 0;
    }

    public static async Task<bool> LockActivePackageAsync(
        ApplicationDbContext context,
        Guid itineraryId,
        Guid packageId,
        CancellationToken cancellationToken)
    {
        var activePackages = await context.Database.SqlQuery<Guid>($"""
            SELECT "Id" FROM experience_packages
            WHERE "Id" = {packageId} AND "ItineraryId" = {itineraryId} AND "IsWithdrawn" = false
            FOR UPDATE
            """).ToListAsync(cancellationToken);

        return activePackages.Count > 0;
    }

    public static async Task<bool> LockAndVerifyApprovedProposalsAsync(
        ApplicationDbContext context,
        Guid itineraryId,
        Guid segmentId,
        string operatorId,
        IReadOnlyCollection<Guid> includedProposalIds,
        decimal packagePrice,
        CancellationToken cancellationToken)
    {
        var distinctIds = includedProposalIds.Distinct().ToArray();
        var approvedPrices = await context.Database.SqlQuery<decimal>($"""
            SELECT "Price" AS "Value" FROM experience_proposals
            WHERE "Id" = ANY({distinctIds})
              AND "ItineraryId" = {itineraryId}
              AND "SegmentId" = {segmentId}
              AND "OperatorId" = {operatorId}
              AND "Status" = 'Approved'
            FOR SHARE
            """).ToListAsync(cancellationToken);

        return approvedPrices.Count == distinctIds.Length && packagePrice < approvedPrices.Sum();
    }
}

