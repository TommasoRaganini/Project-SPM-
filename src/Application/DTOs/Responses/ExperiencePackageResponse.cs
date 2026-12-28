using Domain.Entities;

namespace Application.DTOs.Responses;

public record ExperiencePackageResponse(
    Guid Id,
    Guid ItineraryId,
    Guid SegmentId,
    string OperatorId,
    string Name,
    decimal Price,
    decimal IncludedExperiencesSumPrice,
    string Status,
    bool IsWithdrawn,
    bool RequiresUpdate,
    bool IsSelectableByTourist,
    string? UnavailableReason,
    DateTime CreatedAtUtc,
    DateTime? WithdrawnAtUtc,
    int CurrentVersionNumber,
    bool HasPendingModification,
    int? PendingVersionNumber,
    IReadOnlyList<ExperiencePackageItemResponse> IncludedExperiences,
    IReadOnlyList<ExperiencePackageVersionResponse> Versions)
{
    public static ExperiencePackageResponse FromEntity(
        ExperiencePackage package,
        IReadOnlyCollection<ExperienceProposal> itineraryProposals)
    {
        var proposalsById = itineraryProposals.ToDictionary(p => p.Id);
        var current = package.CurrentVersion;
        var pending = package.PendingVersion;
        var availability = package.EvaluateAvailability(itineraryProposals);

        var included = current.Items
            .Select(i => proposalsById.TryGetValue(i.ProposalId, out var proposal) ? proposal : null)
            .Where(p => p != null)
            .Select(p => ExperiencePackageItemResponse.FromEntity(p!))
            .OrderBy(item => item.ProposalId)
            .ToList();

        var sum = included.Sum(i => i.Price);

        var versions = package.Versions
            .OrderBy(v => v.VersionNumber)
            .Select(v => ExperiencePackageVersionResponse.FromEntity(v, proposalsById))
            .ToList();

        return new ExperiencePackageResponse(
            package.Id,
            package.ItineraryId,
            package.SegmentId,
            package.OperatorId,
            current.Name,
            current.Price,
            sum,
            package.IsWithdrawn ? "Withdrawn" : current.Status.ToString(),
            package.IsWithdrawn,
            package.RequiresUpdate,
            availability.IsSelectable,
            availability.UnavailableReason,
            package.CreatedAtUtc,
            package.WithdrawnAtUtc,
            current.VersionNumber,
            package.HasPendingModification,
            package.HasPendingModification ? pending?.VersionNumber : null,
            included,
            versions);
    }
}

