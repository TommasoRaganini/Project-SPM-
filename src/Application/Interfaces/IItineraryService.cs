using Application.DTOs.Requests;
using Application.DTOs.Responses;
using Domain.Common;

namespace Application.Interfaces;

public interface IItineraryService
{
    /// <summary>
    /// Creates a new draft itinerary associated with the authenticated editor.
    /// </summary>
    Task<Result<ItineraryResponse>> CreateDraftAsync(
        CreateItineraryRequest request,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves a draft itinerary by its identifier, verifying editor authorization.
    /// </summary>
    Task<Result<ItineraryResponse>> GetDraftByIdAsync(
        Guid id,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default);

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
    /// Adds a new geolocated fixed stop to an existing draft itinerary.
    /// </summary>
    Task<Result<ItineraryStopResponse>> AddStopAsync(
        Guid itineraryId,
        CreateItineraryStopRequest request,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates an existing geolocated fixed stop in a draft itinerary.
    /// </summary>
    Task<Result<ItineraryStopResponse>> UpdateStopAsync(
        Guid itineraryId,
        Guid stopId,
        UpdateItineraryStopRequest request,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves all fixed stops for the specified itinerary.
    /// Draft itineraries require responsible editor authorization.
    /// </summary>
    Task<Result<IEnumerable<ItineraryStopResponse>>> GetStopsAsync(
        Guid itineraryId,
        string? authenticatedEditorId = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reorders the fixed stops of a draft itinerary.
    /// </summary>
    Task<Result<IReadOnlyList<ItineraryStopResponse>>> ReorderStopsAsync(
        Guid itineraryId,
        ReorderItineraryStopsRequest request,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves the consecutive segments formed by the ordered stops.
    /// Draft itineraries require responsible editor authorization.
    /// </summary>
    Task<Result<IReadOnlyList<ItinerarySegmentResponse>>> GetSegmentsAsync(
        Guid itineraryId,
        string? authenticatedEditorId = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves detailed consecutive segments including segment identifiers and stop names.
    /// Draft itineraries require responsible editor authorization.
    /// </summary>
    Task<Result<IReadOnlyList<ItinerarySegmentDetailResponse>>> GetDetailedSegmentsAsync(
        Guid itineraryId,
        string? authenticatedEditorId = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Publishes a draft itinerary once prerequisites are satisfied.
    /// </summary>
    Task<Result<ItineraryResponse>> PublishItineraryAsync(
        Guid id,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens a published itinerary to participation by economic operators (US06).
    /// </summary>
    Task<Result<ItineraryParticipationResponse>> OpenParticipationAsync(
        Guid id,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Closes a published itinerary to new operator experience proposals (US06).
    /// </summary>
    Task<Result<ItineraryParticipationResponse>> CloseParticipationAsync(
        Guid id,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates the participation status (Open or Closed) of a published itinerary (US06).
    /// </summary>
    Task<Result<ItineraryParticipationResponse>> UpdateParticipationStatusAsync(
        Guid id,
        UpdateParticipationStatusRequest request,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves the participation state, available segments, and (for the authorized editor) change history.
    /// </summary>
    Task<Result<ItineraryParticipationResponse>> GetParticipationAsync(
        Guid id,
        string? authenticatedEditorId = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves the audit trail of participation status changes for the authorized editor (US06 AC06).
    /// </summary>
    Task<Result<IReadOnlyList<ParticipationHistoryEntryResponse>>> GetParticipationHistoryAsync(
        Guid id,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves published itineraries currently open for participation by authenticated economic operators.
    /// </summary>
    Task<Result<IReadOnlyList<ItineraryResponse>>> GetOpenItinerariesForOperatorsAsync(
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default);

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
    /// Evaluates a stateless tourist personalization summary including modified packages, cost, planned visits, cancellation expiry, and deselection warnings (US10 AC04, AC05; US12 AC01-AC07).
    /// </summary>
    Task<Result<TouristPersonalizationSummaryResponse>> EvaluatePersonalizationSummaryAsync(
        Guid itineraryId,
        EvaluatePersonalizationSummaryRequest? request,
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
