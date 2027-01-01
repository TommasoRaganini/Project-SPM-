
using Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Persistence;

public class ApplicationDbContext : DbContext
{
    public ApplicationDbContext(
        DbContextOptions<ApplicationDbContext> options) : base(options)
    {
    }

    public DbSet<Itinerary> Itineraries => Set<Itinerary>();
    public DbSet<ItineraryStop> ItineraryStops => Set<ItineraryStop>();
    public DbSet<ItinerarySegment> ItinerarySegments => Set<ItinerarySegment>();
    public DbSet<ItineraryParticipationHistoryEntry> ItineraryParticipationHistory => Set<ItineraryParticipationHistoryEntry>();
    public DbSet<ExperienceProposal> ExperienceProposals => Set<ExperienceProposal>();
    public DbSet<ExperiencePackage> ExperiencePackages => Set<ExperiencePackage>();
    public DbSet<ExperiencePackageVersion> ExperiencePackageVersions => Set<ExperiencePackageVersion>();
    public DbSet<ExperiencePackageVersionItem> ExperiencePackageVersionItems => Set<ExperiencePackageVersionItem>();

    // US13: Anonymous tourist experience ratings.
    public DbSet<ExperienceRating> ExperienceRatings => Set<ExperienceRating>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(ApplicationDbContext).Assembly);
    }
}
