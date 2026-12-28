using Domain.Entities;

namespace Application.DTOs.Responses;

public record ExperiencePackageVersionResponse(
    Guid Id,
    int VersionNumber,
    string Name,
    decimal Price,
    string Status,
    string AuthorOperatorId,
    DateTime CreatedAtUtc,
    string? ReviewedByEditorId,
    DateTime? ReviewedAtUtc,
    string? OutcomeReason,
    decimal IncludedExperiencesSumPrice,
    IReadOnlyList<Guid> IncludedProposalIds)
{
    public static ExperiencePackageVersionResponse FromEntity(
        ExperiencePackageVersion version,
        IReadOnlyDictionary<Guid, ExperienceProposal> proposalsById)
    {
        var proposalIds = version.Items.Select(i => i.ProposalId).OrderBy(id => id).ToList();
        var sum = proposalIds.Sum(id => proposalsById.TryGetValue(id, out var p) ? p.Price : 0m);

        return new ExperiencePackageVersionResponse(
            version.Id,
            version.VersionNumber,
            version.Name,
            version.Price,
            version.Status.ToString(),
            version.AuthorOperatorId,
            version.CreatedAtUtc,
            version.ReviewedByEditorId,
            version.ReviewedAtUtc,
            version.OutcomeReason,
            sum,
            proposalIds);
    }
}

