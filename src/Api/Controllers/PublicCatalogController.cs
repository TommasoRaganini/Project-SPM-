using Application.DTOs.Requests;
using Application.DTOs.Responses;
using Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers;

[ApiController]
[Route("api/itineraries/public-catalog")]
public class PublicCatalogController : ApiControllerBase
{
    private readonly IPublicCatalogService _publicCatalogService;

    public PublicCatalogController(IPublicCatalogService publicCatalogService)
    {
        _publicCatalogService = publicCatalogService;
    }

    /// <summary>
    /// Retrieves the public catalog of published itineraries.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(PublicCatalogResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPublicCatalog(
        CancellationToken cancellationToken)
    {
        var catalog = await _publicCatalogService.GetPublicCatalogAsync(cancellationToken);
        return Ok(catalog);
    }

    /// <summary>
    /// Retrieves details of a published itinerary and its ordered stops for public viewing.
    /// </summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(PublicItineraryDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPublishedById(
        [FromRoute] Guid id,
        CancellationToken cancellationToken)
    {
        var result = await _publicCatalogService.GetPublishedItineraryByIdAsync(id, cancellationToken);
        return ToActionResult(result);
    }

    /// <summary>
    /// Evaluates the current selection, package changes, cost and planned visits (US10, US12).
    /// </summary>
    [HttpPost("{id:guid}/personalization/summary")]
    [ProducesResponseType(typeof(TouristPersonalizationSummaryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> EvaluatePersonalizationSummary(
        [FromRoute] Guid id,
        [FromBody] EvaluatePersonalizationSummaryRequest? request,
        CancellationToken cancellationToken)
    {
        var result = await _publicCatalogService.EvaluatePersonalizationSummaryAsync(
            id, request, cancellationToken);

        return ToActionResult(result);
    }
}

