using System.Text.Json.Serialization;

namespace Application.DTOs.Requests;

public record CreateExperiencePackageRequest(
    string? Name,
    [property: JsonConverter(typeof(PackagePriceConverter))]
    decimal? Price,
    IReadOnlyList<Guid>? ExperienceProposalIds);

