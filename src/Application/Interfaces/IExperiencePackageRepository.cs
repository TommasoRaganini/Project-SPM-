using Domain.Entities;

namespace Application.Interfaces;

public interface IExperiencePackageRepository
{
    Task AddAsync(ExperiencePackage package, CancellationToken cancellationToken = default);
    Task<ExperiencePackage?> GetByIdAsync(Guid itineraryId, Guid packageId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ExperiencePackage>> GetByItineraryAsync(Guid itineraryId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ExperiencePackage>> GetByOperatorAsync(
        Guid itineraryId,
        string operatorId,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ExperiencePackage>> GetActiveContainingProposalAsync(
        Guid itineraryId,
        Guid proposalId,
        CancellationToken cancellationToken = default);
    Task<PackageSaveOutcome> TrySaveAsync(
        Guid itineraryId,
        Guid segmentId,
        string operatorId,
        IReadOnlyCollection<Guid> includedProposalIds,
        decimal packagePrice,
        CancellationToken cancellationToken = default);
    Task<PackageSaveOutcome> TrySaveModificationAsync(
        Guid itineraryId,
        Guid packageId,
        int newVersionNumber,
        Guid segmentId,
        string operatorId,
        IReadOnlyCollection<Guid> includedProposalIds,
        decimal packagePrice,
        CancellationToken cancellationToken = default);
    Task<PackageSaveOutcome> TryApproveVersionAsync(
        Guid itineraryId,
        Guid packageId,
        Guid segmentId,
        string operatorId,
        IReadOnlyCollection<Guid> includedProposalIds,
        decimal packagePrice,
        ExperiencePackage package,
        ExperiencePackageVersion pendingVersion,
        ExperiencePackageVersion? previousApproved,
        string editorId,
        CancellationToken cancellationToken = default);
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

