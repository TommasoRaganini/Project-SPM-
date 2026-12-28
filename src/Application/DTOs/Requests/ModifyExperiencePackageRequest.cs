namespace Application.DTOs.Requests;

public record ModifyExperiencePackageRequest(
    string? Name = null,
    decimal? Price = null,
    IReadOnlyList<Guid>? ExperienceProposalIds = null);

