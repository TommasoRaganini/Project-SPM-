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

public class ExperienceRatingApiContractTests
{
    [Fact]
    public void SwaggerDocument_ShouldDocumentRatingConstraintsAndHeaders()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddControllers().AddApplicationPart(typeof(ItinerariesController).Assembly);
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddSwaggerGen(options =>
        {
            options.SchemaFilter<CancellationDeadlineFilter>();
            options.SchemaFilter<PlannedVisitFilter>();
            options.SchemaFilter<ExperienceRatingFilter>();
            options.OperationFilter<CancellationDeadlineFilter>();
            options.OperationFilter<ExperienceRatingFilter>();
            options.SwaggerDoc("v1", new OpenApiInfo { Title = "Test API", Version = "v1" });
        });

        using var app = builder.Build();
        var document = app.Services.GetRequiredService<ISwaggerProvider>().GetSwagger("v1");

        var createSchema = document.Components.Schemas[nameof(CreateExperienceRatingRequest)];
        createSchema.Required.Should().Contain("score");
        createSchema.Properties["score"].Minimum.Should().Be(1);
        createSchema.Properties["score"].Maximum.Should().Be(5);
        createSchema.Properties["comment"].MaxLength.Should().Be(500);

        var hideSchema = document.Components.Schemas[nameof(HideExperienceRatingCommentRequest)];
        hideSchema.Required.Should().Contain("reason");
        hideSchema.Properties["reason"].MaxLength.Should().Be(500);

        var ratingPath = document.Paths["/api/itineraries/{id}/proposals/{proposalId}/ratings"];
        ratingPath.Operations.Should().ContainKey(OperationType.Post);
        ratingPath.Operations.Should().ContainKey(OperationType.Get);
        ratingPath.Operations.Should().ContainKey(OperationType.Delete);

        ratingPath.Operations[OperationType.Post].Parameters
            .Single(p => p.In == ParameterLocation.Header && p.Name == "X-Session-Id")
            .Required.Should().BeTrue();
        ratingPath.Operations[OperationType.Delete].Parameters
            .Single(p => p.In == ParameterLocation.Header && p.Name == "X-Session-Id")
            .Required.Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void RequireEditorHeaderAttribute_ShouldRejectMissingOrBlankHeaderWith403(string? editorId)
    {
        var filter = new RequireEditorHeaderAttribute("Editor required.");
        var httpContext = new DefaultHttpContext();
        if (editorId != null)
            httpContext.Request.Headers[RequireEditorHeaderAttribute.HeaderName] = editorId;

        var ctx = new AuthorizationFilterContext(
            new ActionContext(httpContext, new RouteData(), new ActionDescriptor()),
            new List<IFilterMetadata>());

        filter.OnAuthorization(ctx);

        ctx.Result.Should().BeOfType<ObjectResult>()
            .Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
    }

    [Fact]
    public async Task RatingController_ShouldMapAllEndpointsAndBlockCrossItineraryIdor()
    {
        var itineraries = new StubItineraryRepository();
        var proposals = new StubProposalRepository();
        var packages = new StubPackageRepository();
        var ratings = new StubRatingRepository();

        var itineraryA = CreatePublishedItinerary("editor-a");
        var itineraryB = CreatePublishedItinerary("editor-b");
        itineraries.Items.AddRange(new[] { itineraryA, itineraryB });

        var proposalA = ExperienceProposal.Create(
            itineraryA.Id, itineraryA.Segments.Single().Id, "op", "Tour A", "Desc", 41, 12).Value!;
        proposalA.Approve();
        proposals.Items.Add(proposalA);

        var controller = new ExperienceProposalsController(
            new ExperienceProposalService(itineraries, proposals, packages),
            new ExperienceRatingService(proposals, ratings, itineraries));

        var sessionId = Guid.NewGuid();

        var created = await controller.CreateRating(
            itineraryA.Id, proposalA.Id, sessionId, new CreateExperienceRatingRequest(4, "Bad text"), CancellationToken.None);
        var rating = created.Should().BeOfType<OkObjectResult>().Which.Value
            .Should().BeOfType<ExperienceRatingResponse>().Subject;

        // Summary on wrong itinerary -> 404
        (await controller.GetRatingSummary(itineraryB.Id, proposalA.Id, CancellationToken.None))
            .Should().BeOfType<NotFoundObjectResult>();

        // Cross-itinerary IDOR hide-comment -> 404
        (await controller.HideRatingComment(
            itineraryB.Id, proposalA.Id, rating.Id, "editor-b", new HideExperienceRatingCommentRequest("IDOR"), CancellationToken.None))
            .Should().BeOfType<NotFoundObjectResult>();

        // Unauthorized editor on right itinerary -> 403
        (await controller.HideRatingComment(
            itineraryA.Id, proposalA.Id, rating.Id, "editor-b", new HideExperienceRatingCommentRequest("Nope"), CancellationToken.None))
            .Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);

        // Responsible editor hides comment -> 200
        var hidden = await controller.HideRatingComment(
            itineraryA.Id, proposalA.Id, rating.Id, "editor-a", new HideExperienceRatingCommentRequest("Abuse"), CancellationToken.None);
        hidden.Should().BeOfType<OkObjectResult>().Which.Value
            .Should().BeOfType<ExperienceRatingResponse>().Which.Comment.Should().BeNull();

        // GET ratings masks hidden comment -> 200
        var list = (await controller.GetRatings(itineraryA.Id, proposalA.Id, CancellationToken.None))
            .Should().BeOfType<OkObjectResult>().Which.Value
            .Should().BeAssignableTo<IReadOnlyList<ExperienceRatingResponse>>().Subject;
        list.Should().ContainSingle();
        list[0].IsCommentHidden.Should().BeTrue();
        list[0].Comment.Should().BeNull();

        // DELETE missing session -> 400
        (await controller.DeleteRating(itineraryA.Id, proposalA.Id, null, CancellationToken.None))
            .Should().BeOfType<BadRequestObjectResult>();

        // DELETE valid session -> 204
        (await controller.DeleteRating(itineraryA.Id, proposalA.Id, sessionId, CancellationToken.None))
            .Should().BeOfType<NoContentResult>();

        // DELETE again -> 404
        (await controller.DeleteRating(itineraryA.Id, proposalA.Id, sessionId, CancellationToken.None))
            .Should().BeOfType<NotFoundObjectResult>();
    }

    private static Itinerary CreatePublishedItinerary(string editorId)
    {
        var itinerary = Itinerary.CreateDraft("Trail", "Nature", "Desc", "Italy", editorId).Value!;
        itinerary.AddStop("A", "Start", 41, 12);
        itinerary.AddStop("B", "End", 42, 13);
        itinerary.Publish();
        itinerary.OpenParticipation(editorId);
        return itinerary;
    }

    private sealed class StubItineraryRepository : IItineraryRepository
    {
        public List<Itinerary> Items { get; } = new();
        public Task AddAsync(Itinerary itinerary, CancellationToken cancellationToken = default) { Items.Add(itinerary); return Task.CompletedTask; }
        public Task<Itinerary?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(Items.FirstOrDefault(i => i.Id == id));
        public Task<Itinerary?> GetByIdWithSegmentsAsync(Guid id, CancellationToken cancellationToken = default) => GetByIdAsync(id, cancellationToken);
        public Task<IReadOnlyList<Itinerary>> GetPublicCatalogAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Itinerary>>(Items.Where(i => i.State.IsVisibleInPublicCatalog).ToList());
        public Task<IReadOnlyList<Itinerary>> GetOpenForParticipationAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Itinerary>>(Items.Where(i => i.ParticipationStatus == ParticipationStatus.Open).ToList());
        public Task SaveChangesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class StubProposalRepository : IExperienceProposalRepository
    {
        public List<ExperienceProposal> Items { get; } = new();
        public Task AddAsync(ExperienceProposal proposal, CancellationToken cancellationToken = default) { Items.Add(proposal); return Task.CompletedTask; }
        public Task<ExperienceProposal?> GetByIdAsync(Guid itineraryId, Guid proposalId, CancellationToken cancellationToken = default) => Task.FromResult(Items.FirstOrDefault(p => p.ItineraryId == itineraryId && p.Id == proposalId));
        public Task<IReadOnlyList<ExperienceProposal>> GetByItineraryAsync(Guid itineraryId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ExperienceProposal>>(Items.Where(p => p.ItineraryId == itineraryId).ToList());
        public Task<IReadOnlyList<ExperienceProposal>> GetByIdsAsync(Guid itineraryId, IReadOnlyCollection<Guid> proposalIds, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ExperienceProposal>>(Items.Where(p => p.ItineraryId == itineraryId && proposalIds.Contains(p.Id)).ToList());
        public Task<bool> TrySaveWithOpenParticipationAsync(Guid itineraryId, CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task SaveChangesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class StubPackageRepository : IExperiencePackageRepository
    {
        public Task AddAsync(ExperiencePackage package, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<ExperiencePackage?> GetByIdAsync(Guid itineraryId, Guid packageId, CancellationToken cancellationToken = default) => Task.FromResult<ExperiencePackage?>(null);
        public Task<IReadOnlyList<ExperiencePackage>> GetByItineraryAsync(Guid itineraryId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ExperiencePackage>>(Array.Empty<ExperiencePackage>());
        public Task<IReadOnlyList<ExperiencePackage>> GetByOperatorAsync(Guid itineraryId, string operatorId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ExperiencePackage>>(Array.Empty<ExperiencePackage>());
        public Task<IReadOnlyList<ExperiencePackage>> GetActiveContainingProposalAsync(Guid itineraryId, Guid proposalId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ExperiencePackage>>(Array.Empty<ExperiencePackage>());
        public Task<PackageSaveOutcome> TrySaveAsync(Guid itineraryId, Guid segmentId, string operatorId, IReadOnlyCollection<Guid> includedProposalIds, decimal packagePrice, CancellationToken cancellationToken = default) => Task.FromResult(PackageSaveOutcome.Saved);
        public Task<PackageSaveOutcome> TrySaveModificationAsync(Guid itineraryId, Guid packageId, int newVersionNumber, Guid segmentId, string operatorId, IReadOnlyCollection<Guid> includedProposalIds, decimal packagePrice, CancellationToken cancellationToken = default) => Task.FromResult(PackageSaveOutcome.Saved);
        public Task<PackageSaveOutcome> TryApproveVersionAsync(Guid itineraryId, Guid packageId, Guid segmentId, string operatorId, IReadOnlyCollection<Guid> includedProposalIds, decimal packagePrice, ExperiencePackage package, ExperiencePackageVersion pendingVersion, ExperiencePackageVersion? previousApproved, string editorId, CancellationToken cancellationToken = default) => Task.FromResult(PackageSaveOutcome.Saved);
        public Task SaveChangesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class StubRatingRepository : IExperienceRatingRepository
    {
        public List<ExperienceRating> Items { get; } = new();
        public Task AddAsync(ExperienceRating rating, CancellationToken cancellationToken = default) { Items.Add(rating); return Task.CompletedTask; }
        public Task<ExperienceRating?> GetBySessionAsync(Guid experienceProposalId, Guid sessionId, CancellationToken cancellationToken = default) => Task.FromResult(Items.FirstOrDefault(r => r.ExperienceProposalId == experienceProposalId && r.SessionId == sessionId));
        public Task<ExperienceRating?> GetByIdAsync(Guid experienceProposalId, Guid ratingId, CancellationToken cancellationToken = default) => Task.FromResult(Items.FirstOrDefault(r => r.ExperienceProposalId == experienceProposalId && r.Id == ratingId));
        public Task<IReadOnlyList<ExperienceRating>> GetByExperienceProposalAsync(Guid experienceProposalId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ExperienceRating>>(Items.Where(r => r.ExperienceProposalId == experienceProposalId).ToList());
        public Task DeleteAsync(ExperienceRating rating, CancellationToken cancellationToken = default) { Items.Remove(rating); return Task.CompletedTask; }
        public Task SaveChangesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<IReadOnlyDictionary<Guid, ExperienceRatingSummaryResponse>> GetSummariesByProposalIdsAsync(IReadOnlyCollection<Guid> experienceProposalIds, CancellationToken cancellationToken = default)
        {
            IReadOnlyDictionary<Guid, ExperienceRatingSummaryResponse> result = Items
                .Where(r => experienceProposalIds.Contains(r.ExperienceProposalId))
                .GroupBy(r => r.ExperienceProposalId)
                .ToDictionary(g => g.Key, g => new ExperienceRatingSummaryResponse(g.Key, Math.Round((decimal)g.Sum(x => x.Score) / g.Count(), 1, MidpointRounding.AwayFromZero), g.Count()));
            return Task.FromResult(result);
        }
    }
}

