using Domain.Entities;

namespace Application.Interfaces;

public interface IItineraryRepository
{
    Task AddAsync(Itinerary itinerary, CancellationToken cancellationToken = default);
    Task<Itinerary?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Itinerary>> GetPublicCatalogAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Itinerary>> GetOpenForParticipationAsync(CancellationToken cancellationToken = default);
    Task<bool> TrySaveProposalAsync(Guid itineraryId, CancellationToken cancellationToken = default);
    Task<PackageSaveOutcome> TrySavePackageAsync(
        Guid itineraryId,
        Guid segmentId,
        string operatorId,
        IReadOnlyCollection<Guid> includedProposalIds,
        decimal packagePrice,
        CancellationToken cancellationToken = default);
    Task<PackageSaveOutcome> TrySavePackageModificationAsync(
        Guid itineraryId,
        Guid packageId,
        int newVersionNumber,
        Guid segmentId,
        string operatorId,
        IReadOnlyCollection<Guid> includedProposalIds,
        decimal packagePrice,
        CancellationToken cancellationToken = default);
    Task<PackageSaveOutcome> TryApprovePackageVersionAsync(
        Guid itineraryId,
        Guid packageId,
        Guid segmentId,
        string operatorId,
        IReadOnlyCollection<Guid> includedProposalIds,
        decimal packagePrice,
        Action? archivePrevious,
        Action approveNew,
        CancellationToken cancellationToken = default);
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
