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
        await _context.Itineraries.AddAsync(itinerary, cancellationToken);
    }

    public async Task<Itinerary?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _context.Itineraries
            .Include(i => i.Stops)
            .Include(i => i.Segments)
            .Include(i => i.ParticipationHistory)
            .AsSplitQuery()
            .FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

        itinerary?.RestoreState();
        return itinerary;
    }

    public async Task<Itinerary?> GetByIdWithSegmentsAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var itinerary = await _context.Itineraries
            .Include(i => i.Segments)
            .FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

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

    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        await _context.SaveChangesAsync(cancellationToken);
    }
}
