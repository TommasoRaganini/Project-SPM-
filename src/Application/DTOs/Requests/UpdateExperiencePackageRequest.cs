namespace Application.DTOs.Requests;

public record UpdateExperiencePackageRequest(
    string? Name,
    decimal? Price,
    IReadOnlyList<Guid>? ExperienceProposalIds);

