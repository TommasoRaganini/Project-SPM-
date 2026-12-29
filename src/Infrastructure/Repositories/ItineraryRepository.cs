using Application.Interfaces;
using Domain.Entities;
using Domain.States;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Repositories;

public class ItineraryRepository : IItineraryRepository
{
    private readonly ApplicationDbContext _context;

    public ItineraryRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task AddAsync(
        Itinerary itinerary,
        CancellationToken cancellationToken = default)
    {
        await _context.Itineraries.AddAsync(
            itinerary, cancellationToken);
    }

    public async Task<Itinerary?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _context.Itineraries
            .Include(i => i.Stops)
            .Include(i => i.Segments)
            .Include(i => i.ParticipationHistory)
            .Include(i => i.Proposals)
                .ThenInclude(proposal => proposal.TimeSlots)
            .Include(i => i.Packages)
                .ThenInclude(package => package.Versions)
                    .ThenInclude(version => version.Items)
            .AsSplitQuery()
            .FirstOrDefaultAsync(
                i => i.Id == id,
                cancellationToken);

        itinerary?.RestoreState();

        return itinerary;
    }

    public async Task<IReadOnlyList<Itinerary>> GetPublicCatalogAsync(
        CancellationToken cancellationToken = default)
    {
        var items = await _context.Itineraries
            .AsNoTracking()
            .Where(i => i.Status == ItineraryStatus.Published)
            .ToListAsync(cancellationToken);

        items.ForEach(i => i.RestoreState());

        return items;
    }

    public async Task<IReadOnlyList<Itinerary>> GetOpenForParticipationAsync(
        CancellationToken cancellationToken = default)
    {
        var items = await _context.Itineraries
            .AsNoTracking()
            .Include(i => i.Stops)
            .Include(i => i.Segments)
            .AsSplitQuery()
            .Where(i => i.Status == ItineraryStatus.Published && i.ParticipationStatus == ParticipationStatus.Open)
            .ToListAsync(cancellationToken);

        items.ForEach(i => i.RestoreState());

        return items;
    }

    /// <summary>
    /// US07 AC08: Keep participation open until the proposal and its time slots are committed.
    /// </summary>
    public async Task<bool> TrySaveProposalAsync(Guid itineraryId, CancellationToken cancellationToken = default)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        // A shared row lock allows other submissions while serializing closure with this insert.
        var openItineraries = await _context.Database.SqlQuery<Guid>($"""
            SELECT "Id" FROM itineraries
            WHERE "Id" = {itineraryId} AND "ParticipationStatus" = 'Open' AND "Status" = 'Published'
            FOR SHARE
            """).ToListAsync(cancellationToken);

        if (openItineraries.Count == 0)
        {
            _context.ChangeTracker.Clear();
            return false;
        }

        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>
    /// US09 AC01, AC02, AC06: Keep participation open and included proposals approved/unchanged until committed.
    /// </summary>
    public async Task<PackageSaveOutcome> TrySavePackageAsync(
        Guid itineraryId,
        Guid segmentId,
        string operatorId,
        IReadOnlyCollection<Guid> includedProposalIds,
        decimal packagePrice,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

        var openItineraries = await _context.Database.SqlQuery<Guid>($"""
            SELECT "Id" FROM itineraries
            WHERE "Id" = {itineraryId} AND "ParticipationStatus" = 'Open' AND "Status" = 'Published'
            FOR SHARE
            """).ToListAsync(cancellationToken);

        if (openItineraries.Count == 0)
        {
            _context.ChangeTracker.Clear();
            return PackageSaveOutcome.ParticipationClosed;
        }

        var distinctIds = includedProposalIds.Distinct().ToArray();
        var approvedPrices = await _context.Database.SqlQuery<decimal>($"""
            SELECT "Price" AS "Value" FROM experience_proposals
            WHERE "Id" = ANY({distinctIds})
              AND "ItineraryId" = {itineraryId}
              AND "SegmentId" = {segmentId}
              AND "OperatorId" = {operatorId}
              AND "Status" = 'Approved'
            FOR SHARE
            """).ToListAsync(cancellationToken);

        if (approvedPrices.Count != distinctIds.Length || packagePrice >= approvedPrices.Sum())
        {
            _context.ChangeTracker.Clear();
            return PackageSaveOutcome.IncludedProposalsChanged;
        }

        // US09 AC03: Include the version in the concurrency check even when only its items changed.
        // Removed items are tracked as deleted and no longer appear in version.Items.
        var editedVersionIds = _context.ChangeTracker.Entries<ExperiencePackageVersionItem>()
            .Where(item => item.State is EntityState.Added or EntityState.Deleted)
            .Select(item => item.Entity.PackageVersionId)
            .ToHashSet();

        foreach (var version in _context.ChangeTracker.Entries<ExperiencePackageVersion>())
        {
            if (version.State == EntityState.Unchanged && editedVersionIds.Contains(version.Entity.Id))
                version.Property(v => v.Name).IsModified = true;
        }

        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return PackageSaveOutcome.Saved;
    }

    public async Task SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        await _context.SaveChangesAsync(cancellationToken);
    }
}
