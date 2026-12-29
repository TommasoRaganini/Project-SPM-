using Application.DTOs.Requests;
using Application.DTOs.Responses;
using Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers;

[ApiController]
[Route("api/itineraries/{itineraryId:guid}")]
public class ExperiencePackagesController : ControllerBase
{
    private readonly IExperiencePackageService _packageService;

    public ExperiencePackagesController(IExperiencePackageService packageService)
    {
        _packageService = packageService;
    }

    /// <summary>
    /// Creates a new experience package grouping two or more approved experiences owned by the operator
    /// on the specified segment (US09 AC01-AC03, AC07).
    /// </summary>
    [HttpPost("segments/{segmentId:guid}/packages")]
    [ProducesResponseType(typeof(ExperiencePackageResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreatePackage(
        [FromRoute] Guid itineraryId,
        [FromRoute] Guid segmentId,
        [FromBody] CreateExperiencePackageRequest? request,
        [FromHeader(Name = "X-Operator-Id")] string? operatorId,
        CancellationToken cancellationToken)
    {
        var result = await _packageService.CreatePackageAsync(
            itineraryId,
            segmentId,
            request,
            operatorId ?? string.Empty,
            cancellationToken);

        if (result.IsFailure)
            return MapError(result.Errors);

        return CreatedAtAction(
            nameof(GetPackageById),
            new { itineraryId, packageId = result.Value!.Id },
            result.Value);
    }

    /// <summary>
    /// Lists all experience packages owned by the authenticated operator on the specified itinerary.
    /// </summary>
    [HttpGet("packages")]
    [ProducesResponseType(typeof(IReadOnlyList<ExperiencePackageResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPackages(
        [FromRoute] Guid itineraryId,
        [FromHeader(Name = "X-Operator-Id")] string? operatorId,
        CancellationToken cancellationToken)
    {
        var result = await _packageService.GetOperatorPackagesAsync(
            itineraryId,
            operatorId ?? string.Empty,
            cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : MapError(result.Errors);
    }

    /// <summary>
    /// Retrieves a specific experience package owned by the authenticated operator, including version history.
    /// </summary>
    [HttpGet("packages/{packageId:guid}")]
    [ProducesResponseType(typeof(ExperiencePackageResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPackageById(
        [FromRoute] Guid itineraryId,
        [FromRoute] Guid packageId,
        [FromHeader(Name = "X-Operator-Id")] string? operatorId,
        CancellationToken cancellationToken)
    {
        var result = await _packageService.GetOperatorPackageByIdAsync(
            itineraryId,
            packageId,
            operatorId ?? string.Empty,
            cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : MapError(result.Errors);
    }

    /// <summary>
    /// Updates a PendingApproval experience package in place (US09 AC07).
    /// Approved packages require the versioned modification workflow (US10).
    /// </summary>
    [HttpPut("packages/{packageId:guid}")]
    [ProducesResponseType(typeof(ExperiencePackageResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdatePackage(
        [FromRoute] Guid itineraryId,
        [FromRoute] Guid packageId,
        [FromBody] UpdateExperiencePackageRequest? request,
        [FromHeader(Name = "X-Operator-Id")] string? operatorId,
        CancellationToken cancellationToken)
    {
        var result = await _packageService.UpdatePendingPackageAsync(
            itineraryId,
            packageId,
            request,
            operatorId ?? string.Empty,
            cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : MapError(result.Errors);
    }

    /// <summary>
    /// Soft-deletes (withdraws) an experience package owned by the authenticated operator (US09 AC07).
    /// Allowed even when participation is Closed.
    /// </summary>
    [HttpDelete("packages/{packageId:guid}")]
    [ProducesResponseType(typeof(ExperiencePackageResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeletePackage(
        [FromRoute] Guid itineraryId,
        [FromRoute] Guid packageId,
        [FromHeader(Name = "X-Operator-Id")] string? operatorId,
        CancellationToken cancellationToken)
    {
        var result = await _packageService.DeletePackageAsync(
            itineraryId,
            packageId,
            operatorId ?? string.Empty,
            cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : MapError(result.Errors);
    }

    /// <summary>
    /// Creates a new PendingApproval version to modify an already Approved experience package (US10 AC01, AC02, AC06, AC08).
    /// Supports partial updates: omitted fields inherit from the active Approved version.
    /// </summary>
    [HttpPost("packages/{packageId:guid}/modifications")]
    [ProducesResponseType(typeof(ExperiencePackageResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RequestModification(
        [FromRoute] Guid itineraryId,
        [FromRoute] Guid packageId,
        [FromBody] ModifyExperiencePackageRequest? request,
        [FromHeader(Name = "X-Operator-Id")] string? operatorId,
        CancellationToken cancellationToken)
    {
        var result = await _packageService.RequestModificationAsync(
            itineraryId,
            packageId,
            request,
            operatorId ?? string.Empty,
            cancellationToken);

        if (result.IsFailure)
            return MapError(result.Errors);

        return CreatedAtAction(
            nameof(GetPackageById),
            new { itineraryId, packageId },
            result.Value);
    }

    /// <summary>
    /// Lists all experience packages and version histories on the itinerary for the responsible editor (US18 minimal for US10).
    /// </summary>
    [HttpGet("packages/moderation")]
    [ProducesResponseType(typeof(IReadOnlyList<ExperiencePackageResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPackagesForModeration(
        [FromRoute] Guid itineraryId,
        [FromHeader(Name = "X-Editor-Id")] string? editorId,
        CancellationToken cancellationToken)
    {
        var result = await _packageService.GetPackagesForModerationAsync(
            itineraryId,
            editorId ?? string.Empty,
            cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : MapError(result.Errors);
    }

    /// <summary>
    /// Approves a PendingApproval package version as the responsible editor (US19 minimal for US10 AC03, AC07, AC08).
    /// </summary>
    [HttpPost("packages/{packageId:guid}/versions/{versionId:guid}/approve")]
    [ProducesResponseType(typeof(ExperiencePackageResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ApprovePackageVersion(
        [FromRoute] Guid itineraryId,
        [FromRoute] Guid packageId,
        [FromRoute] Guid versionId,
        [FromHeader(Name = "X-Editor-Id")] string? editorId,
        CancellationToken cancellationToken)
    {
        var result = await _packageService.ApprovePackageVersionAsync(
            itineraryId,
            packageId,
            versionId,
            editorId ?? string.Empty,
            cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : MapError(result.Errors);
    }

    /// <summary>
    /// Rejects a PendingApproval package version with a reason as the responsible editor (US19 minimal for US10 AC03, AC08).
    /// </summary>
    [HttpPost("packages/{packageId:guid}/versions/{versionId:guid}/reject")]
    [ProducesResponseType(typeof(ExperiencePackageResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RejectPackageVersion(
        [FromRoute] Guid itineraryId,
        [FromRoute] Guid packageId,
        [FromRoute] Guid versionId,
        [FromBody] RejectPackageVersionRequest? request,
        [FromHeader(Name = "X-Editor-Id")] string? editorId,
        CancellationToken cancellationToken)
    {
        var result = await _packageService.RejectPackageVersionAsync(
            itineraryId,
            packageId,
            versionId,
            request,
            editorId ?? string.Empty,
            cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : MapError(result.Errors);
    }

    private IActionResult MapError(IReadOnlyList<string> errors)
    {
        var error = errors.FirstOrDefault();

        if (error is "Itinerary not found." or "Package not found." or "Package version not found.")
            return NotFound(new { error });

        if (error is "Authentication as an economic operator is required."
            or "Only the owning operator can access this package."
            or "Only the owning operator can modify this package."
            or "Only the owning operator can delete this package."
            or "An operator can only include their own experiences in a package."
            or "You are not authorized to moderate packages for this itinerary.")
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { error });
        }

        if (error is "One or more included experiences changed status or price. Reload and try again."
            or "Package changed during this request. Reload the package and try again."
            or "A modification is already pending approval for this package. Only one modification can be pending at a time.")
        {
            return StatusCode(StatusCodes.Status409Conflict, new { error });
        }

        return BadRequest(new { errors });
    }
}

