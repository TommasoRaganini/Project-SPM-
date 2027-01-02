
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
    /// </summary>
    Task<Result<IReadOnlyList<ItinerarySegmentDetailResponse>>> GetDetailedSegmentsAsync(
        Guid itineraryId,
        string? authenticatedEditorId = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Enables experience ranking for an itinerary segment (US14 AC01).
    /// Only the responsible editor can perform this operation (US14 AC08).
    /// </summary>
    Task<Result<ItinerarySegmentDetailResponse>> EnableSegmentRankingAsync(
        Guid itineraryId,
        Guid segmentId,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Disables experience ranking for an itinerary segment (US14 AC01).
    /// Only the responsible editor can perform this operation (US14 AC08).
    /// </summary>
    Task<Result<ItinerarySegmentDetailResponse>> DisableSegmentRankingAsync(
        Guid itineraryId,
        Guid segmentId,
        string authenticatedEditorId,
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
}
