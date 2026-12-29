using Application.DTOs.Requests;
using Application.DTOs.Responses;
using Domain.Common;

namespace Application.Interfaces;

public interface IExperiencePackageService
{
    Task<Result<ExperiencePackageResponse>> CreatePackageAsync(
        Guid itineraryId,
        Guid segmentId,
        CreateExperiencePackageRequest? request,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<ExperiencePackageResponse>>> GetOperatorPackagesAsync(
        Guid itineraryId,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default);

    Task<Result<ExperiencePackageResponse>> GetOperatorPackageByIdAsync(
        Guid itineraryId,
        Guid packageId,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default);

    Task<Result<ExperiencePackageResponse>> UpdatePendingPackageAsync(
        Guid itineraryId,
        Guid packageId,
        UpdateExperiencePackageRequest? request,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default);

    Task<Result<ExperiencePackageResponse>> DeletePackageAsync(
        Guid itineraryId,
        Guid packageId,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default);

    Task<Result<ExperiencePackageResponse>> RequestModificationAsync(
        Guid itineraryId,
        Guid packageId,
        ModifyExperiencePackageRequest? request,
        string authenticatedOperatorId,
        CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<ExperiencePackageResponse>>> GetPackagesForModerationAsync(
        Guid itineraryId,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default);

    Task<Result<ExperiencePackageResponse>> ApprovePackageVersionAsync(
        Guid itineraryId,
        Guid packageId,
        Guid versionId,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default);

    Task<Result<ExperiencePackageResponse>> RejectPackageVersionAsync(
        Guid itineraryId,
        Guid packageId,
        Guid versionId,
        RejectPackageVersionRequest? request,
        string authenticatedEditorId,
        CancellationToken cancellationToken = default);
}

