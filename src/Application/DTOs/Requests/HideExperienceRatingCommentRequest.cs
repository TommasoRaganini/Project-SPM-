
namespace Application.DTOs.Requests;

/// <summary>
/// Request for hiding an inappropriate comment on an experience rating.
/// US13 AC07.
/// </summary>
public record HideExperienceRatingCommentRequest(
    string Reason);
