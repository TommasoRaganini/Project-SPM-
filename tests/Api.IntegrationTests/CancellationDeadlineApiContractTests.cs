
using Api.Controllers;
using Api.Filters;
using Api.Swagger;
using Application.DTOs.Requests;
using Application.DTOs.Responses;
using Application.Interfaces;
using Application.Services;
using Domain.Entities;
using Domain.States;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.Swagger;
using Xunit;

namespace Api.IntegrationTests;

public class CancellationDeadlineApiContractTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void RequireOperatorHeader_MissingOrWhitespace_ShouldShortCircuitWith403(string? headerValue)
    {
        var context = CreateAuthorizationContext(headerValue);
        var filter = new RequireOperatorHeaderAttribute();

        filter.OnAuthorization(context);

        var result = context.Result.Should().BeOfType<ObjectResult>().Subject;
        result.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        result.Value.Should().BeEquivalentTo(new { error = RequireOperatorHeaderAttribute.MissingOperatorError });
    }

    [Fact]
    public void RequireOperatorHeader_WithValue_ShouldAllowRequest()
    {
        var context = CreateAuthorizationContext("owner");
        var filter = new RequireOperatorHeaderAttribute();

        filter.OnAuthorization(context);

        context.Result.Should().BeNull();
    }

    [Fact]
    public void SwaggerDocument_ShouldDocumentDeadlineConstraintsAndRequireOperatorHeader()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddControllers().AddApplicationPart(typeof(ItinerariesController).Assembly);
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddSwaggerGen(options =>
        {
            options.SchemaFilter<CancellationDeadlineFilter>();
            options.OperationFilter<CancellationDeadlineFilter>();
            options.SwaggerDoc("v1", new OpenApiInfo { Title = "Test API", Version = "v1" });
        });

        using var app = builder.Build();
        var document = app.Services.GetRequiredService<ISwaggerProvider>().GetSwagger("v1");

        var updateSchema = document.Components.Schemas[nameof(UpdateCancellationDeadlineRequest)];
        updateSchema.Required.Should().Contain("cancellationDeadlineHours");
        updateSchema.Properties["cancellationDeadlineHours"].Minimum.Should().Be(0);
        updateSchema.Properties["cancellationDeadlineHours"].Nullable.Should().BeTrue();

        foreach (var schemaName in new[] { nameof(SubmitExperienceProposalRequest), nameof(CopyExperienceProposalRequest) })
        {
            var schema = document.Components.Schemas[schemaName];
            schema.Required.Should().NotContain("cancellationDeadlineHours");
            schema.Properties["cancellationDeadlineHours"].Minimum.Should().Be(0);
            schema.Properties["cancellationDeadlineHours"].Nullable.Should().BeTrue();
        }

        var operatorParameters = document.Paths.Values
            .SelectMany(path => path.Operations.Values)
            .SelectMany(operation => operation.Parameters)
            .Where(parameter => parameter.In == ParameterLocation.Header && parameter.Name == "X-Operator-Id")
            .ToList();

        operatorParameters.Should().NotBeEmpty();
        operatorParameters.Should().OnlyContain(parameter => parameter.Required);
    }

    [Fact]
    public async Task UpdateCancellationDeadlineController_ShouldMapStatusCodesCorrectly()
    {
        var repository = new StubItineraryRepository();
        var proposalRepository = new StubProposalRepository();
        var packageRepository = new StubPackageRepository();
        var ratingRepository = new StubRatingRepository();

        var itinerary = Itinerary.CreateDraft("Trail", "Nature", "Route", "Italy", "editor").Value!;
        itinerary.AddStop("First", "Start", 41, 12);
        itinerary.AddStop("Second", "End", 42, 13);
        itinerary.Publish();
        itinerary.OpenParticipation("editor");

        var proposal = ExperienceProposal.Create(
            itinerary.Id,
            itinerary.Segments.First().Id,
            "owner",
            "Tour",
            "Museum visit",
            43,
            11,
            ExperiencePricingType.Paid,
            20m,
            cancellationDeadlineHours: 12).Value!;

        proposal.Approve();

        repository.Items.Add(itinerary);
        proposalRepository.Items.Add(proposal);

        var controller = new ExperienceProposalsController(
            new ExperienceProposalService(repository, proposalRepository, packageRepository),
            new ExperienceRatingService(
                proposalRepository,
                ratingRepository,
                repository));

        var missingItinerary = await controller.UpdateCancellationDeadline(
            Guid.NewGuid(), proposal.Id, new UpdateCancellationDeadlineRequest(6), "owner", CancellationToken.None);

        missingItinerary.Should().BeOfType<NotFoundObjectResult>();

        var missingProposal = await controller.UpdateCancellationDeadline(
            itinerary.Id, Guid.NewGuid(), new UpdateCancellationDeadlineRequest(6), "owner", CancellationToken.None);

        missingProposal.Should().BeOfType<NotFoundObjectResult>();

        var missingOperator = await controller.UpdateCancellationDeadline(
            itinerary.Id, proposal.Id, new UpdateCancellationDeadlineRequest(6), "", CancellationToken.None);

        missingOperator.Should().BeOfType<ObjectResult>()
            .Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);

        var otherOperator = await controller.UpdateCancellationDeadline(
            itinerary.Id, proposal.Id, new UpdateCancellationDeadlineRequest(6), "other", CancellationToken.None);

        otherOperator.Should().BeOfType<ObjectResult>()
            .Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);

        var invalidDeadline = await controller.UpdateCancellationDeadline(
            itinerary.Id, proposal.Id, new UpdateCancellationDeadlineRequest(-1), "owner", CancellationToken.None);

        invalidDeadline.Should().BeOfType<BadRequestObjectResult>();

        var updated = await controller.UpdateCancellationDeadline(
            itinerary.Id, proposal.Id, new UpdateCancellationDeadlineRequest(6), "owner", CancellationToken.None);

        var updatedResponse = updated.Should().BeOfType<OkObjectResult>().Which.Value
            .Should().BeOfType<ExperienceProposalResponse>().Subject;

        updatedResponse.CancellationDeadlineHours.Should().Be(6);
        updatedResponse.Status.Should().Be("Approved");

        var cleared = await controller.UpdateCancellationDeadline(
            itinerary.Id, proposal.Id, new UpdateCancellationDeadlineRequest(null), "owner", CancellationToken.None);

        var clearedResponse = cleared.Should().BeOfType<OkObjectResult>().Which.Value
            .Should().BeOfType<ExperienceProposalResponse>().Subject;

        clearedResponse.CancellationDeadlineHours.Should().BeNull();
        clearedResponse.Status.Should().Be("Approved");

        proposal.TransitionTo(new WithdrawnProposalState());

        var withdrawn = await controller.UpdateCancellationDeadline(
            itinerary.Id, proposal.Id, new UpdateCancellationDeadlineRequest(24), "owner", CancellationToken.None);

        withdrawn.Should().BeOfType<BadRequestObjectResult>();
    }

    private static AuthorizationFilterContext CreateAuthorizationContext(string? operatorId)
    {
        var httpContext = new DefaultHttpContext();

        if (operatorId != null)
            httpContext.Request.Headers[RequireOperatorHeaderAttribute.HeaderName] = operatorId;

        var actionContext = new ActionContext(
            httpContext,
            new RouteData(),
            new ActionDescriptor());

        return new AuthorizationFilterContext(actionContext, new List<IFilterMetadata>());
    }

    private sealed class StubItineraryRepository : IItineraryRepository
    {
        public List<Itinerary> Items { get; } = new();

        public Task AddAsync(Itinerary itinerary, CancellationToken cancellationToken = default)
        {
            Items.Add(itinerary);
            return Task.CompletedTask;
        }

        public Task<Itinerary?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.FirstOrDefault(i => i.Id == id));

        public Task<Itinerary?> GetByIdWithSegmentsAsync(Guid id, CancellationToken cancellationToken = default) =>
            GetByIdAsync(id, cancellationToken);

        public Task<IReadOnlyList<Itinerary>> GetPublicCatalogAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Itinerary>>(
                Items.Where(i => i.State.IsVisibleInPublicCatalog).ToList());

        public Task<IReadOnlyList<Itinerary>> GetOpenForParticipationAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Itinerary>>(
                Items.Where(i => i.ParticipationStatus == ParticipationStatus.Open).ToList());

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private sealed class StubProposalRepository : IExperienceProposalRepository
    {
        public List<ExperienceProposal> Items { get; } = new();

        public Task AddAsync(ExperienceProposal proposal, CancellationToken cancellationToken = default)
        {
            Items.Add(proposal);
            return Task.CompletedTask;
        }

        public Task<ExperienceProposal?> GetByIdAsync(
            Guid itineraryId,
            Guid proposalId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(
                Items.FirstOrDefault(p => p.ItineraryId == itineraryId && p.Id == proposalId));

        public Task<IReadOnlyList<ExperienceProposal>> GetByItineraryAsync(
            Guid itineraryId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ExperienceProposal>>(
                Items.Where(p => p.ItineraryId == itineraryId).ToList());

        public Task<IReadOnlyList<ExperienceProposal>> GetByIdsAsync(
            Guid itineraryId,
            IReadOnlyCollection<Guid> proposalIds,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ExperienceProposal>>(
                Items.Where(p => p.ItineraryId == itineraryId && proposalIds.Contains(p.Id)).ToList());

        public Task<bool> TrySaveWithOpenParticipationAsync(
            Guid itineraryId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(true);

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private sealed class StubPackageRepository : IExperiencePackageRepository
    {
        public List<ExperiencePackage> Items { get; } = new();

        public Task AddAsync(ExperiencePackage package, CancellationToken cancellationToken = default)
        {
            Items.Add(package);
            return Task.CompletedTask;
        }

        public Task<ExperiencePackage?> GetByIdAsync(
            Guid itineraryId,
            Guid packageId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(
                Items.FirstOrDefault(p => p.ItineraryId == itineraryId && p.Id == packageId));

        public Task<IReadOnlyList<ExperiencePackage>> GetByItineraryAsync(
            Guid itineraryId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ExperiencePackage>>(
                Items.Where(p => p.ItineraryId == itineraryId).ToList());

        public Task<IReadOnlyList<ExperiencePackage>> GetByOperatorAsync(
            Guid itineraryId,
            string operatorId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ExperiencePackage>>(
                Items.Where(p => p.ItineraryId == itineraryId && p.OperatorId == operatorId).ToList());

        public Task<IReadOnlyList<ExperiencePackage>> GetActiveContainingProposalAsync(
            Guid itineraryId,
            Guid proposalId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ExperiencePackage>>(
                Items.Where(p => p.ItineraryId == itineraryId && !p.IsWithdrawn && p.ContainsExperience(proposalId)).ToList());

        public Task<PackageSaveOutcome> TrySaveAsync(
            Guid itineraryId,
            Guid segmentId,
            string operatorId,
            IReadOnlyCollection<Guid> includedProposalIds,
            decimal packagePrice,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(PackageSaveOutcome.Saved);

        public Task<PackageSaveOutcome> TrySaveModificationAsync(
            Guid itineraryId,
            Guid packageId,
            int newVersionNumber,
            Guid segmentId,
            string operatorId,
            IReadOnlyCollection<Guid> includedProposalIds,
            decimal packagePrice,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(PackageSaveOutcome.Saved);

        public Task<PackageSaveOutcome> TryApproveVersionAsync(
            Guid itineraryId,
            Guid packageId,
            Guid segmentId,
            string operatorId,
            IReadOnlyCollection<Guid> includedProposalIds,
            decimal packagePrice,
            ExperiencePackage package,
            ExperiencePackageVersion pendingVersion,
            ExperiencePackageVersion? previousApproved,
            string editorId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(PackageSaveOutcome.Saved);

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private sealed class StubRatingRepository : IExperienceRatingRepository
    {
        public Task AddAsync(
            ExperienceRating rating,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<ExperienceRating?> GetBySessionAsync(
            Guid experienceProposalId,
            Guid sessionId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<ExperienceRating?>(null);

        public Task<ExperienceRating?> GetByIdAsync(
            Guid experienceProposalId,
            Guid ratingId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<ExperienceRating?>(null);

        public Task<IReadOnlyList<ExperienceRating>> GetByExperienceProposalAsync(
            Guid experienceProposalId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ExperienceRating>>(
                Array.Empty<ExperienceRating>());

        public Task<IReadOnlyDictionary<Guid, ExperienceRatingSummaryResponse>> GetSummariesByProposalIdsAsync(
            IReadOnlyCollection<Guid> experienceProposalIds,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, ExperienceRatingSummaryResponse>>(
                new Dictionary<Guid, ExperienceRatingSummaryResponse>());

        public Task DeleteAsync(
            ExperienceRating rating,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
