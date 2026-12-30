using Api.Filters;
using Application.DTOs.Requests;
using Application.DTOs.Responses;
using Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ItinerariesController : ControllerBase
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
        var editorId = headerEditorId ?? string.Empty;

        var result = await _itineraryService.CreateDraftAsync(
            request, editorId, cancellationToken);

        if (result.IsFailure)
        {
            return BadRequest(new { errors = result.Errors });
        }

        return CreatedAtAction(
            nameof(GetById),
            new { id = result.Value!.Id },
            result.Value
        );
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

        if (result.IsFailure)
        {
            var error = result.Errors.FirstOrDefault();

            if (error == "Itinerary not found.")
                return NotFound(new { error });

            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { error });
        }

        return Ok(result.Value);
    }

    /// <summary>
    /// Retrieves the public catalog of published itineraries.
    /// </summary>
    [HttpGet("public-catalog")]
    [ProducesResponseType(typeof(PublicCatalogResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPublicCatalog(
        CancellationToken cancellationToken)
    {
        var catalog = await _itineraryService.GetPublicCatalogAsync(
            cancellationToken);

        return Ok(catalog);
    }

    /// <summary>
    /// Retrieves details of a published itinerary and its ordered stops for public viewing.
    /// </summary>
    [HttpGet("public-catalog/{id:guid}")]
    [ProducesResponseType(typeof(PublicItineraryDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPublishedById(
        [FromRoute] Guid id,
        CancellationToken cancellationToken)
    {
        var result = await _itineraryService.GetPublishedItineraryByIdAsync(
            id, cancellationToken);

        if (result.IsFailure)
        {
            return NotFound(new { error = result.Errors.FirstOrDefault() });
        }

        return Ok(result.Value);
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
            id,
            editorId ?? string.Empty,
            cancellationToken);

        if (result.IsFailure)
        {
            var error = result.Errors.FirstOrDefault();

            if (error == "Itinerary not found.")
                return NotFound(new { error });

            if (error == "You are not authorized to publish this itinerary.")
                return StatusCode(StatusCodes.Status403Forbidden, new { error });

            return BadRequest(new { errors = result.Errors });
        }

        return Ok(result.Value);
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
            id,
            request,
            editorId ?? string.Empty,
            cancellationToken);

        if (result.IsFailure)
        {
            var error = result.Errors.FirstOrDefault();

            if (error == "Itinerary not found.")
                return NotFound(new { error });

            if (error == "You are not authorized to modify this itinerary.")
                return StatusCode(
                    StatusCodes.Status403Forbidden,
                    new { error });

            return BadRequest(new { errors = result.Errors });
        }

        return CreatedAtAction(
            nameof(GetStops),
            new { id },
            result.Value);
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
            id,
            stopId,
            request,
            editorId ?? string.Empty,
            cancellationToken);

        if (result.IsFailure)
        {
            var error = result.Errors.FirstOrDefault();

            if (error == "Itinerary not found.")
                return NotFound(new { error });

            if (error == "You are not authorized to modify this itinerary.")
                return StatusCode(
                    StatusCodes.Status403Forbidden,
                    new { error });

            if (error == "Stop not found.")
                return NotFound(new { error });

            return BadRequest(new { errors = result.Errors });
        }

        return Ok(result.Value);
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
        var result = await _itineraryService.GetStopsAsync(
            id, editorId, cancellationToken);

        if (result.IsFailure)
        {
            var error = result.Errors.FirstOrDefault();

            if (error == "Itinerary not found.")
                return NotFound(new { error });

            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { error });
        }

        return Ok(result.Value);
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

        if (result.IsSuccess)
            return Ok(result.Value);

        var error = result.Errors.FirstOrDefault();
        if (error == "Itinerary not found.")
            return NotFound(new { error });

        if (error == "You are not authorized to modify this itinerary.")
            return StatusCode(StatusCodes.Status403Forbidden, new { error });

        return BadRequest(new { errors = result.Errors });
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
        if (result.IsFailure)
        {
            var error = result.Errors.FirstOrDefault();

            if (error == "Itinerary not found.")
                return NotFound(new { error });

            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { error });
        }

        return Ok(result.Value);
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
        if (result.IsFailure)
        {
            var error = result.Errors.FirstOrDefault();

            if (error == "Itinerary not found.")
                return NotFound(new { error });

            return StatusCode(StatusCodes.Status403Forbidden, new { error });
        }

        return Ok(result.Value);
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
            id,
            editorId ?? string.Empty,
            cancellationToken);

        if (result.IsFailure)
        {
            var error = result.Errors.FirstOrDefault();

            if (error == "Itinerary not found.")
                return NotFound(new { error });

            if (error == "You are not authorized to modify participation for this itinerary.")
                return StatusCode(StatusCodes.Status403Forbidden, new { error });

            return BadRequest(new { errors = result.Errors });
        }

        return Ok(result.Value);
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
            id,
            editorId ?? string.Empty,
            cancellationToken);

        if (result.IsFailure)
        {
            var error = result.Errors.FirstOrDefault();

            if (error == "Itinerary not found.")
                return NotFound(new { error });

            if (error == "You are not authorized to modify participation for this itinerary.")
                return StatusCode(StatusCodes.Status403Forbidden, new { error });

            return BadRequest(new { errors = result.Errors });
        }

        return Ok(result.Value);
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

        if (result.IsFailure)
        {
            var error = result.Errors.FirstOrDefault();

            if (error == "Itinerary not found.")
                return NotFound(new { error });

            if (error == "You are not authorized to modify participation for this itinerary.")
                return StatusCode(StatusCodes.Status403Forbidden, new { error });

            return BadRequest(new { errors = result.Errors });
        }

        return Ok(result.Value);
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
        var result = await _itineraryService.GetParticipationAsync(
            id,
            editorId,
            cancellationToken);

        if (result.IsFailure)
        {
            var error = result.Errors.FirstOrDefault();

            if (error == "Itinerary not found.")
                return NotFound(new { error });

            return StatusCode(StatusCodes.Status403Forbidden, new { error });
        }

        return Ok(result.Value);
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
            id,
            editorId ?? string.Empty,
            cancellationToken);

        if (result.IsFailure)
        {
            var error = result.Errors.FirstOrDefault();

            if (error == "Itinerary not found.")
                return NotFound(new { error });

            return StatusCode(StatusCodes.Status403Forbidden, new { error });
        }

        return Ok(result.Value);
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
            operatorId ?? string.Empty,
            cancellationToken);

        if (result.IsFailure)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { error = result.Errors.FirstOrDefault() });
        }

        return Ok(result.Value);
    }

    /// <summary>
    /// Submits a new experience proposal associated with an existing segment of an itinerary open to participation (US06 AC02, AC03).
    /// </summary>
    [HttpPost("{id:guid}/segments/{segmentId:guid}/proposals")]
    [ProducesResponseType(typeof(ExperienceProposalResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> SubmitProposal(
        [FromRoute] Guid id,
        [FromRoute] Guid segmentId,
        [FromBody] SubmitExperienceProposalRequest? request,
        [FromHeader(Name = "X-Operator-Id")] string? operatorId,
        CancellationToken cancellationToken)
    {
        var result = await _itineraryService.SubmitProposalAsync(
            id,
            segmentId,
            request!,
            operatorId ?? string.Empty,
            cancellationToken);

        if (result.IsFailure)
        {
            var error = result.Errors.FirstOrDefault();

            if (error == "Itinerary not found.")
                return NotFound(new { error });

            if (error == "Authentication as an economic operator is required to submit proposals.")
                return StatusCode(StatusCodes.Status403Forbidden, new { error });

            return BadRequest(new { errors = result.Errors });
        }

        return CreatedAtAction(
            nameof(GetParticipation),
            new { id },
            result.Value);
    }

    /// <summary>
    /// US07: Updates the price of an experience owned by the operator.
    /// AC10: Changing an approved price returns the proposal to pending approval.
    /// </summary>
    [HttpPut("{id:guid}/proposals/{proposalId:guid}/price")]
    [ProducesResponseType(typeof(ExperienceProposalResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateProposalPrice(
        [FromRoute] Guid id,
        [FromRoute] Guid proposalId,
        [FromBody] UpdateProposalPriceRequest request,
        [FromHeader(Name = "X-Operator-Id")] string? operatorId,
        CancellationToken cancellationToken)
    {
        var result = await _itineraryService.UpdateProposalPriceAsync(
            id, proposalId, request, operatorId ?? string.Empty, cancellationToken);

        if (result.IsSuccess)
            return Ok(result.Value);

        var error = result.Errors.FirstOrDefault();
        if (error == "Proposal not found.")
            return NotFound(new { error });
        if (error == "Only the proposal owner can change its price.")
            return StatusCode(StatusCodes.Status403Forbidden, new { error });

        return BadRequest(new { errors = result.Errors });
    }

    /// <summary>
    /// US11 AC01-AC04, AC07: Set the hours before the experience starts or send null to clear the deadline.
    /// </summary>
    [HttpPut("{id:guid}/proposals/{proposalId:guid}/cancellation-deadline")]
    [RequireOperatorHeader]
    [ProducesResponseType(typeof(ExperienceProposalResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateCancellationDeadline(
        [FromRoute] Guid id,
        [FromRoute] Guid proposalId,
        [FromBody] UpdateCancellationDeadlineRequest request,
        [FromHeader(Name = "X-Operator-Id")] string? operatorId,
        CancellationToken cancellationToken)
    {
        var result = await _itineraryService.UpdateCancellationDeadlineAsync(
            id, proposalId, request, operatorId ?? string.Empty, cancellationToken);

        if (result.IsSuccess)
            return Ok(result.Value);

        var error = result.Errors.FirstOrDefault();
        if (error is "Itinerary not found." or "Proposal not found.")
            return NotFound(new { error });
        if (error is "Authenticated operator is required." or "Only the proposal owner can change its cancellation deadline.")
            return StatusCode(StatusCodes.Status403Forbidden, new { error });

        return BadRequest(new { errors = result.Errors });
    }

    /// <summary>
    /// Approves a PendingApproval experience proposal as the responsible editor (US19 prerequisite for US09).
    /// </summary>
    [HttpPost("{id:guid}/proposals/{proposalId:guid}/approve")]
    [ProducesResponseType(typeof(ExperienceProposalResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ApproveProposal(
        [FromRoute] Guid id,
        [FromRoute] Guid proposalId,
        [FromHeader(Name = "X-Editor-Id")] string? editorId,
        CancellationToken cancellationToken)
    {
        var result = await _itineraryService.ApproveProposalAsync(
            id, proposalId, editorId ?? string.Empty, cancellationToken);

        if (result.IsSuccess)
            return Ok(result.Value);

        var error = result.Errors.FirstOrDefault();
        if (error is "Itinerary not found." or "Proposal not found.")
            return NotFound(new { error });
        if (error == "You are not authorized to moderate proposals for this itinerary.")
            return StatusCode(StatusCodes.Status403Forbidden, new { error });

        return BadRequest(new { errors = result.Errors });
    }

    /// <summary>
    /// Withdraws an operator's own experience proposal and flags affected approved packages as requiring update (US10 AC07).
    /// </summary>
    [HttpPost("{id:guid}/proposals/{proposalId:guid}/withdraw")]
    [ProducesResponseType(typeof(ExperienceProposalResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> WithdrawProposal(
        [FromRoute] Guid id,
        [FromRoute] Guid proposalId,
        [FromHeader(Name = "X-Operator-Id")] string? operatorId,
        CancellationToken cancellationToken)
    {
        var result = await _itineraryService.WithdrawProposalAsync(
            id, proposalId, operatorId ?? string.Empty, cancellationToken);

        if (result.IsSuccess)
            return Ok(result.Value);

        var error = result.Errors.FirstOrDefault();
        if (error is "Itinerary not found." or "Proposal not found.")
            return NotFound(new { error });
        if (error == "Only the proposal owner can withdraw it.")
            return StatusCode(StatusCodes.Status403Forbidden, new { error });

        return BadRequest(new { errors = result.Errors });
    }

    /// <summary>
    /// Evaluates a stateless tourist personalization summary including modified package migration and cost (US10 AC04, AC05).
    /// </summary>
    [HttpPost("public-catalog/{id:guid}/personalization/summary")]
    [ProducesResponseType(typeof(TouristPersonalizationSummaryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> EvaluatePersonalizationSummary(
        [FromRoute] Guid id,
        [FromBody] EvaluatePersonalizationSummaryRequest? request,
        CancellationToken cancellationToken)
    {
        var result = await _itineraryService.EvaluatePersonalizationSummaryAsync(
            id, request, cancellationToken);

        if (result.IsSuccess)
            return Ok(result.Value);

        var error = result.Errors.FirstOrDefault();
        if (error == "Itinerary not found.")
            return NotFound(new { error });

        return BadRequest(new { errors = result.Errors });
    }

    /// <summary>
    /// US08 AC02: Return the editable fields of the owner's proposal before copying it.
    /// </summary>
    [HttpGet("{sourceItineraryId:guid}/proposals/{proposalId:guid}/copy")]
    [ProducesResponseType(typeof(SubmitExperienceProposalRequest), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetProposalForCopy(
        [FromRoute] Guid sourceItineraryId,
        [FromRoute] Guid proposalId,
        [FromHeader(Name = "X-Operator-Id")] string? operatorId,
        CancellationToken cancellationToken)
    {
        var result = await _itineraryService.GetProposalForCopyAsync(
            sourceItineraryId, proposalId, operatorId ?? string.Empty, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : CopyProposalError(result.Errors);
    }

    /// <summary>
    /// US08 AC01-AC03: Copy an operator's own proposal with optional edits to another segment.
    /// </summary>
    /// <remarks>
    /// Send {} to copy unchanged, or supply only the fields to edit.
    /// Set durationMinutes to null or timeSlots to [] to remove them.
    /// </remarks>
    [HttpPost("{sourceItineraryId:guid}/proposals/{proposalId:guid}/copy/{targetItineraryId:guid}/segments/{targetSegmentId:guid}")]
    [ProducesResponseType(typeof(ExperienceProposalResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CopyProposal(
        [FromRoute] Guid sourceItineraryId,
        [FromRoute] Guid proposalId,
        [FromRoute] Guid targetItineraryId,
        [FromRoute] Guid targetSegmentId,
        [FromBody] CopyExperienceProposalRequest? request,
        [FromHeader(Name = "X-Operator-Id")] string? operatorId,
        CancellationToken cancellationToken)
    {
        var result = await _itineraryService.CopyProposalAsync(
            sourceItineraryId,
            proposalId,
            targetItineraryId,
            targetSegmentId,
            request,
            operatorId ?? string.Empty,
            cancellationToken);

        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : CopyProposalError(result.Errors);
    }

    private IActionResult CopyProposalError(IReadOnlyList<string> errors)
    {
        var error = errors.FirstOrDefault();
        if (error is "Source proposal not found." or "Target itinerary not found.")
            return NotFound(new { error });
        if (error is "Authenticated operator is required." or "Only the proposal owner can copy it.")
            return StatusCode(StatusCodes.Status403Forbidden, new { error });

        return BadRequest(new { errors });
    }
}
