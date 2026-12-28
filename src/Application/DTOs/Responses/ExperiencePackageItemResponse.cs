using Domain.Entities;

namespace Application.DTOs.Responses;

public record ExperiencePackageItemResponse(
    Guid ProposalId,
    string Title,
    string PricingType,
    decimal Price,
    string Status)
{
    public static ExperiencePackageItemResponse FromEntity(ExperienceProposal proposal) => new(
        proposal.Id,
        proposal.Title,
        proposal.PricingType.ToString(),
        proposal.Price,
        proposal.Status.ToString());
}

