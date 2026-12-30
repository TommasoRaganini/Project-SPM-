using Application.DTOs.Requests;
using Application.DTOs.Responses;
using Domain.Common;

namespace Application.Interfaces;

public interface IExperienceProposalService
{
    /// <summary>
    /// Submits a new experience proposal associated with an existing segment of an itinerary open to participation (US06 AC02, AC03).
    /// </summary>
    Task<Result<ExperienceProposalResponse>> SubmitProposalAsync(
        Guid itineraryId,
        Guid segmentId,
        SubmitExperienceProposalRequest request,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// US07 AC10: Only the proposal owner can change its price.
    /// </summary>
    Task<Result<ExperienceProposalResponse>> UpdateProposalPriceAsync(
        Guid itineraryId,
        Guid proposalId,
        UpdateProposalPriceRequest request,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// US11 AC04, AC07: Only the owner can change the deadline without triggering another review.
    /// </summary>
    Task<Result<ExperienceProposalResponse>> UpdateCancellationDeadlineAsync(
        Guid itineraryId,
        Guid proposalId,
        UpdateCancellationDeadlineRequest? request,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Approves a PendingApproval experience proposal as the responsible editor (US19 prerequisite for US09).
    /// </summary>
    Task<Result<ExperienceProposalResponse>> ApproveProposalAsync(
        Guid itineraryId,
        Guid proposalId,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Withdraws an operator's own proposal and marks affected approved packages as requiring update (US10 AC07).
    /// </summary>
    Task<Result<ExperienceProposalResponse>> WithdrawProposalAsync(
        Guid itineraryId,
        Guid proposalId,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// US08 AC02: Return the editable fields of the owner's proposal before copying it.
    /// </summary>
    Task<Result<SubmitExperienceProposalRequest>> GetProposalForCopyAsync(
        Guid sourceItineraryId,
        Guid proposalId,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// US08 AC01-AC03: Copy an operator's own proposal with optional edits to another segment.
    /// </summary>
    Task<Result<ExperienceProposalResponse>> CopyProposalAsync(
        Guid sourceItineraryId,
        Guid proposalId,
        Guid targetItineraryId,
        Guid targetSegmentId,
        CopyExperienceProposalRequest? request,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default);
}

