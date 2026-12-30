using Application.DTOs.Requests;
using Application.DTOs.Responses;
using Domain.Common;

namespace Application.Interfaces;

public interface IPublicCatalogService
{
    /// <summary>
    /// Retrieves all published itineraries for the public catalog.
    /// </summary>
    Task<PublicCatalogResponse> GetPublicCatalogAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves the public details of a published itinerary, including ordered stops.
    /// </summary>
    Task<Result<PublicItineraryDetailResponse>> GetPublishedItineraryByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Evaluates a stateless tourist personalization summary including modified packages, cost, planned visits, cancellation expiry, and deselection warnings (US10 AC04, AC05; US12 AC01-AC07).
    /// </summary>
    Task<Result<TouristPersonalizationSummaryResponse>> EvaluatePersonalizationSummaryAsync(
        Guid itineraryId,
        EvaluatePersonalizationSummaryRequest? request,
        CancellationToken cancellationToken = default);
}

