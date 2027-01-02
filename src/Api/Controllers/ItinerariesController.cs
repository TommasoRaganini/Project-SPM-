
using Api.Filters;
using Application.DTOs.Requests;
using Application.DTOs.Responses;
using Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ItinerariesController : ApiControllerBase
{
    private readonly IItineraryService _itineraryService;

    public ItinerariesController(IItineraryService itineraryService)
    {
        _itineraryService = itineraryService;
    }

    /// <summary>
    /// Creates a new thematic itinerary in draft status.
    /// The authenticated editor identity is provided via the 'X-Editor-Id' HTTP header.
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(ItineraryResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(IDictionary<string, string[]>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateDraft(
        [FromBody] CreateItineraryRequest request,
        [FromHeader(Name = "X-Editor-Id")] string? headerEditorId,
        CancellationToken cancellationToken)
    {
        var result = await _itineraryService.CreateDraftAsync(
            request, headerEditorId ?? string.Empty, cancellationToken);

        return result.IsSuccess
            ? CreatedAtAction(nameof(GetById), new { id = result.Value!.Id }, result.Value)
            : ToErrorResult(result);
    }

    /// <summary>
    /// Retrieves a draft itinerary by its identifier.
    /// </summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(ItineraryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetById(
        [FromRoute] Guid id,
        [FromHeader(Name = "X-Editor-Id")] string? editorId,
        CancellationToken cancellationToken)
    {
        var result = await _itineraryService.GetDraftByIdAsync(
            id, editorId ?? string.Empty, cancellationToken);

        return ToActionResult(result);
    }

    /// <summary>
    /// Publishes a draft itinerary once all prerequisites are satisfied.
    /// </summary>
    [HttpPost("{id:guid}/publish")]
    [ProducesResponseType(typeof(ItineraryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Publish(
        [FromRoute] Guid id,
        [FromHeader(Name = "X-Editor-Id")] string? editorId,
        CancellationToken cancellationToken)
    {
        var result = await _itineraryService.PublishItineraryAsync(
            id, editorId ?? string.Empty, cancellationToken);

        return ToActionResult(result);
    }

    /// <summary>
    /// Adds a new geolocated fixed stop to a draft itinerary.
    /// </summary>
    [HttpPost("{id:guid}/stops")]
    [ProducesResponseType(typeof(ItineraryStopResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> AddStop(
        [FromRoute] Guid id,
        [FromBody] CreateItineraryStopRequest request,
        [FromHeader(Name = "X-Editor-Id")] string? editorId,
        CancellationToken cancellationToken)
    {
        var result = await _itineraryService.AddStopAsync(
            id, request, editorId ?? string.Empty, cancellationToken);

        return result.IsSuccess
            ? CreatedAtAction(nameof(GetStops), new { id }, result.Value)
            : ToErrorResult(result);
    }

    /// <summary>
    /// Updates an existing geolocated fixed stop in a draft itinerary.
    /// </summary>
    [HttpPut("{id:guid}/stops/{stopId:guid}")]
    [ProducesResponseType(typeof(ItineraryStopResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateStop(
        [FromRoute] Guid id,
        [FromRoute] Guid stopId,
        [FromBody] UpdateItineraryStopRequest request,
        [FromHeader(Name = "X-Editor-Id")] string? editorId,
        CancellationToken cancellationToken)
    {
        var result = await _itineraryService.UpdateStopAsync(
            id, stopId, request, editorId ?? string.Empty, cancellationToken);

        return ToActionResult(result);
    }

    /// <summary>
    /// Retrieves all fixed stops belonging to an itinerary.
    /// </summary>
    [HttpGet("{id:guid}/stops")]
    [ProducesResponseType(typeof(IEnumerable<ItineraryStopResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetStops(
        [FromRoute] Guid id,
        [FromHeader(Name = "X-Editor-Id")] string? editorId,
        CancellationToken cancellationToken)
    {
        var result = await _itineraryService.GetStopsAsync(id, editorId, cancellationToken);
        return ToActionResult(result);
    }

    /// <summary>
    /// Replaces the order of all fixed stops in a draft itinerary.
    /// </summary>
    [HttpPut("{id:guid}/stops/order")]
    [ProducesResponseType(typeof(IReadOnlyList<ItineraryStopResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ReorderStops(
        [FromRoute] Guid id,
        [FromBody] ReorderItineraryStopsRequest request,
        [FromHeader(Name = "X-Editor-Id")] string? editorId,
        CancellationToken cancellationToken)
    {
        var result = await _itineraryService.ReorderStopsAsync(
            id, request, editorId ?? string.Empty, cancellationToken);

        return ToActionResult(result);
    }

    /// <summary>
    /// Retrieves the consecutive segments connecting stops in the saved order.
    /// </summary>
    [HttpGet("{id:guid}/segments")]
    [ProducesResponseType(typeof(IReadOnlyList<ItinerarySegmentResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetSegments(
        [FromRoute] Guid id,
        [FromHeader(Name = "X-Editor-Id")] string? editorId,
        CancellationToken cancellationToken)
    {
        var result = await _itineraryService.GetSegmentsAsync(id, editorId, cancellationToken);
        return ToActionResult(result);
    }

    /// <summary>
    /// Retrieves detailed consecutive segments including segment identifiers and stop names.
    /// </summary>
    [HttpGet("{id:guid}/segments/details")]
    [ProducesResponseType(typeof(IReadOnlyList<ItinerarySegmentDetailResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetDetailedSegments(
        [FromRoute] Guid id,
        [FromHeader(Name = "X-Editor-Id")] string? editorId,
        CancellationToken cancellationToken)
    {
        var result = await _itineraryService.GetDetailedSegmentsAsync(id, editorId, cancellationToken);
        return ToActionResult(result);
    }

    /// <summary>
    /// Enables rating-based ranking for a specific itinerary segment (US14 AC01).
    /// Only the responsible editor can enable ranking (US14 AC08).
    /// </summary>
    [HttpPut("{id:guid}/segments/{segmentId:guid}/ranking/enable")]
    [RequireEditorHeader("You are not authorized to manage ranking for this itinerary.")]
    [ProducesResponseType(typeof(ItinerarySegmentDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> EnableSegmentRanking(
        [FromRoute] Guid id,
        [FromRoute] Guid segmentId,
        [FromHeader(Name = "X-Editor-Id")] string? editorId,
        CancellationToken cancellationToken)
    {
        var result = await _itineraryService.EnableSegmentRankingAsync(
            id,
            segmentId,
            editorId ?? string.Empty,
            cancellationToken);

        return ToActionResult(result);
    }

    /// <summary>
    /// Disables rating-based ranking for a specific itinerary segment (US14 AC01).
    /// Only the responsible editor can disable ranking (US14 AC08).
    /// </summary>
    [HttpPut("{id:guid}/segments/{segmentId:guid}/ranking/disable")]
    [RequireEditorHeader("You are not authorized to manage ranking for this itinerary.")]
    [ProducesResponseType(typeof(ItinerarySegmentDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DisableSegmentRanking(
        [FromRoute] Guid id,
        [FromRoute] Guid segmentId,
        [FromHeader(Name = "X-Editor-Id")] string? editorId,
        CancellationToken cancellationToken)
    {
        var result = await _itineraryService.DisableSegmentRankingAsync(
            id,
            segmentId,
            editorId ?? string.Empty,
            cancellationToken);

        return ToActionResult(result);
    }

    /// <summary>
    /// Opens a published itinerary to participation by economic operators (US06).
    /// </summary>
    [HttpPost("{id:guid}/participation/open")]
    [ProducesResponseType(typeof(ItineraryParticipationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> OpenParticipation(
        [FromRoute] Guid id,
        [FromHeader(Name = "X-Editor-Id")] string? editorId,
        CancellationToken cancellationToken)
    {
        var result = await _itineraryService.OpenParticipationAsync(
            id, editorId ?? string.Empty, cancellationToken);

        return ToActionResult(result);
    }

    /// <summary>
    /// Closes a published itinerary to new operator experience proposals (US06).
    /// </summary>
    [HttpPost("{id:guid}/participation/close")]
    [ProducesResponseType(typeof(ItineraryParticipationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CloseParticipation(
        [FromRoute] Guid id,
        [FromHeader(Name = "X-Editor-Id")] string? editorId,
        CancellationToken cancellationToken)
    {
        var result = await _itineraryService.CloseParticipationAsync(
            id, editorId ?? string.Empty, cancellationToken);

        return ToActionResult(result);
    }

    /// <summary>
    /// Updates the participation status (Open or Closed) of a published itinerary (US06).
    /// </summary>
    [HttpPut("{id:guid}/participation")]
    [ProducesResponseType(typeof(ItineraryParticipationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateParticipation(
        [FromRoute] Guid id,
        [FromBody] UpdateParticipationStatusRequest? request,
        [FromHeader(Name = "X-Editor-Id")] string? editorId,
        CancellationToken cancellationToken)
    {
        var result = await _itineraryService.UpdateParticipationStatusAsync(
            id,
            request ?? new UpdateParticipationStatusRequest(null),
            editorId ?? string.Empty,
            cancellationToken);

        return ToActionResult(result);
    }

    /// <summary>
    /// Retrieves participation status, segments available for proposals, and (for the authorized editor) history.
    /// </summary>
    [HttpGet("{id:guid}/participation")]
    [ProducesResponseType(typeof(ItineraryParticipationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetParticipation(
        [FromRoute] Guid id,
        [FromHeader(Name = "X-Editor-Id")] string? editorId,
        CancellationToken cancellationToken)
    {
        var result = await _itineraryService.GetParticipationAsync(id, editorId, cancellationToken);
        return ToActionResult(result);
    }

    /// <summary>
    /// Retrieves the audit history of participation status changes for the authorized editor (US06 AC06).
    /// </summary>
    [HttpGet("{id:guid}/participation/history")]
    [ProducesResponseType(typeof(IReadOnlyList<ParticipationHistoryEntryResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetParticipationHistory(
        [FromRoute] Guid id,
        [FromHeader(Name = "X-Editor-Id")] string? editorId,
        CancellationToken cancellationToken)
    {
        var result = await _itineraryService.GetParticipationHistoryAsync(
            id, editorId ?? string.Empty, cancellationToken);

        return ToActionResult(result);
    }

    /// <summary>
    /// Retrieves published itineraries currently open for participation by authenticated economic operators.
    /// </summary>
    [HttpGet("open-for-participation")]
    [ProducesResponseType(typeof(IReadOnlyList<ItineraryResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetOpenForParticipation(
        [FromHeader(Name = "X-Operator-Id")] string? operatorId,
        CancellationToken cancellationToken)
    {
        var result = await _itineraryService.GetOpenItinerariesForOperatorsAsync(
            operatorId ?? string.Empty, cancellationToken);

        return ToActionResult(result);
    }
}
