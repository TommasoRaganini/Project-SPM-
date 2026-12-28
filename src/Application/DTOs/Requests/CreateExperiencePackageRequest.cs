namespace Application.DTOs.Requests;

public record CreateExperiencePackageRequest(
    string? Name,
    decimal? Price,
    IReadOnlyList<Guid>? ExperienceProposalIds);

