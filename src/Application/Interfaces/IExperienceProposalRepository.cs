
using Domain.Entities;

namespace Application.Interfaces;

public interface IExperienceProposalRepository
{
    Task AddAsync(
        ExperienceProposal proposal,
        CancellationToken cancellationToken = default);

    // Retrieves an experience proposal using itinerary and proposal identifiers.
    Task<ExperienceProposal?> GetByIdAsync(
        Guid itineraryId,
        Guid proposalId,
        CancellationToken cancellationToken = default);

    // US13: Retrieves an experience proposal using only its identifier.
    Task<ExperienceProposal?> GetByIdAsync(
        Guid proposalId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ExperienceProposal>> GetByItineraryAsync(
        Guid itineraryId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ExperienceProposal>> GetByIdsAsync(
        Guid itineraryId,
        IReadOnlyCollection<Guid> proposalIds,
        CancellationToken cancellationToken = default);

    Task<bool> TrySaveWithOpenParticipationAsync(
        Guid itineraryId,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(
        CancellationToken cancellationToken = default);
}
