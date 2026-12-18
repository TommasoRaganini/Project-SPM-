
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
    /// US08 AC03: Save the copied proposal as a new proposal in PendingApproval status,
    /// associated with the target itinerary and operator, without modifying the original proposal.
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

    public async Task SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        await _context.SaveChangesAsync(cancellationToken);
    }
}
