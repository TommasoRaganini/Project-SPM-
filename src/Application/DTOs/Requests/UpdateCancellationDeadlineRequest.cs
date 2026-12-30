using System.Text.Json.Serialization;

namespace Application.DTOs.Requests;

/// <summary>
/// US11 AC03: An explicit null clears the deadline. An omitted field is invalid.
/// </summary>
public record UpdateCancellationDeadlineRequest(
    [property: JsonRequired, JsonNumberHandling(JsonNumberHandling.Strict)]
    int? CancellationDeadlineHours);
