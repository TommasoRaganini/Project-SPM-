using System.Text.Json.Serialization;

namespace Application.DTOs.Requests;

public record UpdateExperiencePackageRequest(
    string? Name,
    [property: JsonConverter(typeof(PackagePriceConverter))]
    decimal? Price,
    IReadOnlyList<Guid>? ExperienceProposalIds);

