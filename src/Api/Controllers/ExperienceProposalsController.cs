
using Api.Filters;
using Application.DTOs.Requests;
using Application.DTOs.Responses;
using Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers;

[ApiController]
[Route("api/itineraries")]
public class ExperienceProposalsController : ApiControllerBase
{
    private readonly IExperienceProposalService _proposalService;
    private readonly IExperienceRatingService _ratingService;

    public ExperienceProposalsController(
        IExperienceProposalService proposalService,
        IExperienceRatingService ratingService)
    {
        _proposalService = proposalService;
        _ratingService = ratingService;
    }

    /// <summary>
    /// Submits a new experience proposal associated with an existing segment of an itinerary open to participation (US06 AC02, AC03).
    /// </summary>
    [HttpPost("{id:guid}/segments/{segmentId:guid}/proposals")]
    [RequireOperatorHeader("Authentication as an economic operator is required to submit proposals.")]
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
        var result = await _proposalService.SubmitProposalAsync(
            id,
            segmentId,
            request!,
            operatorId ?? string.Empty,
            cancellationToken);

        return result.IsSuccess
            ? CreatedAtAction(nameof(ItinerariesController.GetParticipation), "Itineraries", new { id }, result.Value)
            : ToErrorResult(result);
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
        var result = await _proposalService.UpdateProposalPriceAsync(
            id, proposalId, request, operatorId ?? string.Empty, cancellationToken);

        return ToActionResult(result);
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
        var result = await _proposalService.UpdateCancellationDeadlineAsync(
            id, proposalId, request, operatorId ?? string.Empty, cancellationToken);

        return ToActionResult(result);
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
        var result = await _proposalService.ApproveProposalAsync(
            id, proposalId, editorId ?? string.Empty, cancellationToken);

        return ToActionResult(result);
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
        var result = await _proposalService.WithdrawProposalAsync(
            id, proposalId, operatorId ?? string.Empty, cancellationToken);

        return ToActionResult(result);
    }

    /// <summary>
    /// US08 AC02: Return the editable fields of the owner's proposal before copying it.
    /// </summary>
    [HttpGet("{sourceItineraryId:guid}/proposals/{proposalId:guid}/copy")]
    [RequireOperatorHeader]
    [ProducesResponseType(typeof(SubmitExperienceProposalRequest), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetProposalForCopy(
        [FromRoute] Guid sourceItineraryId,
        [FromRoute] Guid proposalId,
        [FromHeader(Name = "X-Operator-Id")] string? operatorId,
        CancellationToken cancellationToken)
    {
        var result = await _proposalService.GetProposalForCopyAsync(
            sourceItineraryId, proposalId, operatorId ?? string.Empty, cancellationToken);

        return ToActionResult(result);
    }

    /// <summary>
    /// US08 AC01-AC03: Copy an operator's own proposal with optional edits to another segment.
    /// </summary>
    /// <remarks>
    /// Send {} to copy unchanged, or supply only the fields to edit.
    /// Set durationMinutes to null or timeSlots to [] to remove them.
    /// </remarks>
    [HttpPost("{sourceItineraryId:guid}/proposals/{proposalId:guid}/copy/{targetItineraryId:guid}/segments/{targetSegmentId:guid}")]
    [RequireOperatorHeader]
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
        var result = await _proposalService.CopyProposalAsync(
            sourceItineraryId,
            proposalId,
            targetItineraryId,
            targetSegmentId,
            request,
            operatorId ?? string.Empty,
            cancellationToken);

        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : ToErrorResult(result);
    }

    /// <summary>
    /// US13 AC01, AC02, AC03, AC04, AC08: Creates or updates an anonymous rating for an approved experience.
    /// </summary>
    [HttpPost("{id:guid}/proposals/{proposalId:guid}/ratings")]
    [ProducesResponseType(typeof(ExperienceRatingResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateRating(
        [FromRoute] Guid id,
        [FromRoute] Guid proposalId,
        [FromHeader(Name = "X-Session-Id")] Guid? sessionId,
        [FromBody] CreateExperienceRatingRequest? request,
        CancellationToken cancellationToken)
    {
        var result = await _ratingService.CreateOrUpdateRatingAsync(
            id,
            proposalId,
            sessionId ?? Guid.Empty,
            request!,
            cancellationToken);

        return ToActionResult(result);
    }

    /// <summary>
    /// US13 AC01, AC07: Retrieves all ratings for an experience belonging to an itinerary.
    /// Hidden comments are returned as null.
    /// </summary>
    [HttpGet("{id:guid}/proposals/{proposalId:guid}/ratings")]
    [ProducesResponseType(typeof(IReadOnlyList<ExperienceRatingResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetRatings(
        [FromRoute] Guid id,
        [FromRoute] Guid proposalId,
        CancellationToken cancellationToken)
    {
        var result = await _ratingService.GetRatingsAsync(
            id,
            proposalId,
            cancellationToken);

        return ToActionResult(result);
    }

    /// <summary>
    /// US13 AC05: Deletes the rating submitted from the caller's anonymous session.
    /// </summary>
    [HttpDelete("{id:guid}/proposals/{proposalId:guid}/ratings")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteRating(
        [FromRoute] Guid id,
        [FromRoute] Guid proposalId,
        [FromHeader(Name = "X-Session-Id")] Guid? sessionId,
        CancellationToken cancellationToken)
    {
        var result = await _ratingService.DeleteRatingAsync(
            id,
            proposalId,
            sessionId ?? Guid.Empty,
            cancellationToken);

        return result.IsSuccess ? NoContent() : ToErrorResult(result);
    }

    /// <summary>
    /// US13 AC06:
    /// Retrieves the average score and total number of ratings
    /// associated with an experience proposal.
    ///
    /// If no ratings exist, the average score is null
    /// and the rating count is zero.
    /// </summary>
    [HttpGet("{id:guid}/proposals/{proposalId:guid}/ratings/summary")]
    [ProducesResponseType(typeof(ExperienceRatingSummaryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetRatingSummary(
        [FromRoute] Guid id,
        [FromRoute] Guid proposalId,
        CancellationToken cancellationToken)
    {
        var result = await _ratingService.GetRatingSummaryAsync(
            id,
            proposalId,
            cancellationToken);

        return ToActionResult(result);
    }

    /// <summary>
    /// US13 AC07: Hides an inappropriate rating comment
    /// as the responsible editor, providing a moderation reason.
    /// The rating score remains unchanged.
    /// </summary>
    [HttpPut("{id:guid}/proposals/{proposalId:guid}/ratings/{ratingId:guid}/hide-comment")]
    [RequireEditorHeader("You are not authorized to moderate ratings for this itinerary.")]
    [ProducesResponseType(typeof(ExperienceRatingResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> HideRatingComment(
        [FromRoute] Guid id,
        [FromRoute] Guid proposalId,
        [FromRoute] Guid ratingId,
        [FromHeader(Name = "X-Editor-Id")] string? editorId,
        [FromBody] HideExperienceRatingCommentRequest? request,
        CancellationToken cancellationToken)
    {
        var result = await _ratingService.HideCommentAsync(
            id,
            proposalId,
            ratingId,
            editorId ?? string.Empty,
            request?.Reason ?? string.Empty,
            cancellationToken);

        return ToActionResult(result);
    }

}
