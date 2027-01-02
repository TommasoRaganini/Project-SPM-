
using System.Text.Json;
using Api.Controllers;
using Api.Swagger;
using Application.DTOs.Requests;
using Application.DTOs.Responses;
using Application.Interfaces;
using Application.Services;
using Domain.Common;
using Domain.Entities;
using Domain.States;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.Swagger;
using Xunit;

namespace Api.IntegrationTests;

public class PlannedVisitApiContractTests
{
    private static readonly JsonSerializerOptions WebJson =
        new(JsonSerializerDefaults.Web);

    [Fact]
    public void SwaggerDocument_ShouldRequireVisitFieldsAndDescribeSummaryCollections()
    {
        var builder = WebApplication.CreateBuilder();

        builder.Services
            .AddControllers()
            .AddApplicationPart(typeof(ItinerariesController).Assembly);

        builder.Services.AddEndpointsApiExplorer();

        builder.Services.AddSwaggerGen(options =>
        {
            options.SchemaFilter<CancellationDeadlineFilter>();
            options.SchemaFilter<PlannedVisitFilter>();
            options.OperationFilter<CancellationDeadlineFilter>();

            options.SwaggerDoc(
                "v1",
                new OpenApiInfo
                {
                    Title = "Test API",
                    Version = "v1"
                });
        });

        using var app = builder.Build();

        var document = app.Services
            .GetRequiredService<ISwaggerProvider>()
            .GetSwagger("v1");

        var visitSchema =
            document.Components.Schemas[nameof(PlannedVisitRequest)];

        visitSchema.Required.Should().Contain("experienceId");
        visitSchema.Required.Should().Contain("plannedDateTime");

        visitSchema.Properties["plannedDateTime"]
            .Description.Should().NotBeNullOrWhiteSpace();

        var summarySchema =
            document.Components.Schemas[nameof(EvaluatePersonalizationSummaryRequest)];

        summarySchema.Properties["plannedVisits"]
            .Description.Should().NotBeNullOrWhiteSpace();

        summarySchema.Properties["deselectedVisits"]
            .Description.Should().NotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData("2030-06-15T15:00:00+02:00", 120)]
    [InlineData("2030-06-15T15:00:00-05:00", -300)]
    [InlineData("2030-06-15T15:00:00Z", 0)]
    [InlineData("2030-06-15T15:00:00z", 0)]
    public void PlannedDateTimeConverter_ShouldAcceptExplicitOffsetsAndPreserveOffset(
        string rawDate,
        int offsetMinutes)
    {
        var id = Guid.NewGuid();

        var json =
            $$"""{"experienceId":"{{id}}","plannedDateTime":"{{rawDate}}"}""";

        var result = JsonSerializer.Deserialize<PlannedVisitRequest>(
            json,
            WebJson);

        result.Should().NotBeNull();
        result!.ExperienceId.Should().Be(id);

        result.PlannedDateTime.Offset.Should()
            .Be(TimeSpan.FromMinutes(offsetMinutes));
    }

    [Theory]
    [InlineData("""{"experienceId":"11111111-1111-1111-1111-111111111111","plannedDateTime":"2030-06-15"}""")]
    [InlineData("""{"experienceId":"11111111-1111-1111-1111-111111111111","plannedDateTime":"2030-06-15Z"}""")]
    [InlineData("""{"experienceId":"11111111-1111-1111-1111-111111111111","plannedDateTime":"2030-06-15T09:00:00"}""")]
    [InlineData("""{"plannedDateTime":"2030-06-15T09:00:00Z"}""")]
    [InlineData("""{"experienceId":"11111111-1111-1111-1111-111111111111"}""")]
    public void PlannedDateTimeConverter_ShouldRejectAmbiguousDateOnlyOrIncompletePayloads(
        string json)
    {
        var act = () =>
            JsonSerializer.Deserialize<PlannedVisitRequest>(json, WebJson);

        act.Should().Throw<JsonException>();
    }

    [Fact]
    public async Task EvaluatePersonalizationSummaryController_ShouldMapStatusCodesCorrectly()
    {
        var now = new DateTimeOffset(
            2030, 1, 1, 12, 0, 0, TimeSpan.Zero);

        var repository = new StubItineraryRepository();
        var proposalRepository = new StubProposalRepository();
        var packageRepository = new StubPackageRepository();

        var draft = Itinerary.CreateDraft(
            "Draft Trail",
            "Nature",
            "Route",
            "Italy",
            "editor").Value!;

        var published = Itinerary.CreateDraft(
            "Trail",
            "Nature",
            "Route",
            "Italy",
            "editor").Value!;

        published.AddStop("First", "Start", 41, 12);
        published.AddStop("Second", "End", 42, 13);

        published.Publish();
        published.OpenParticipation("editor");

        var slot = ExperienceTimeSlot.Create(
            "Wednesday",
            new TimeOnly(9, 0),
            new TimeOnly(11, 0)).Value!;

        var proposal = ExperienceProposal.Create(
            published.Id,
            published.Segments.Single().Id,
            "owner",
            "Tour",
            "Museum visit",
            43,
            11,
            ExperiencePricingType.Paid,
            20m,
            timeSlots: new[] { slot },
            cancellationDeadlineHours: 24).Value!;

        proposal.Approve();

        repository.Items.Add(draft);
        repository.Items.Add(published);
        proposalRepository.Items.Add(proposal);

        var ratingService = new TestRatingService();
        var rankingService = new TestRankingService();

        var publicCatalogService = new PublicCatalogService(
            repository,
            proposalRepository,
            packageRepository,
            ratingService,
            rankingService,
            new FixedClock(now));

        var controller = new PublicCatalogController(publicCatalogService);

        // Itinerary inesistente: 404.
        var missing = await controller.EvaluatePersonalizationSummary(
            Guid.NewGuid(),
            new EvaluatePersonalizationSummaryRequest(),
            CancellationToken.None);

        missing.Should().BeOfType<NotFoundObjectResult>();

        // Itinerary non pubblicato: 404.
        var draftResult = await controller.EvaluatePersonalizationSummary(
            draft.Id,
            new EvaluatePersonalizationSummaryRequest(),
            CancellationToken.None);

        draftResult.Should().BeOfType<NotFoundObjectResult>();

        // Visita nel passato: 400.
        var pastVisit = await controller.EvaluatePersonalizationSummary(
            published.Id,
            new EvaluatePersonalizationSummaryRequest(
                new[] { proposal.Id },
                PlannedVisits: new[]
                {
                    new PlannedVisitRequest(
                        proposal.Id,
                        now.AddHours(-1))
                }),
            CancellationToken.None);

        pastVisit.Should().BeOfType<BadRequestObjectResult>();

        // Giorno non compatibile con la fascia oraria: 400.
        var wrongDay = await controller.EvaluatePersonalizationSummary(
            published.Id,
            new EvaluatePersonalizationSummaryRequest(
                new[] { proposal.Id },
                PlannedVisits: new[]
                {
                    new PlannedVisitRequest(
                        proposal.Id,
                        new DateTimeOffset(
                            2030, 1, 3, 9, 30, 0, TimeSpan.Zero))
                }),
            CancellationToken.None);

        wrongDay.Should().BeOfType<BadRequestObjectResult>();

        // Visita valida: 200.
        var validStart = new DateTimeOffset(
            2030, 1, 9, 9, 30, 0, TimeSpan.Zero); // Wednesday

        var ok = await controller.EvaluatePersonalizationSummary(
            published.Id,
            new EvaluatePersonalizationSummaryRequest(
                new[] { proposal.Id },
                PlannedVisits: new[]
                {
                    new PlannedVisitRequest(proposal.Id, validStart)
                }),
            CancellationToken.None);

        var summary = ok
            .Should()
            .BeOfType<OkObjectResult>()
            .Which.Value
            .Should()
            .BeOfType<TouristPersonalizationSummaryResponse>()
            .Subject;

        var experience = summary.SelectedExperiences.Single();

        experience.PlannedDateTime.Should().Be(validStart);

        experience.CancellationExpiry.Should()
            .Be(validStart.AddHours(-24));

        experience.CancellationStatus.Should()
            .Be("Cancellation still possible");

        // Deselezione con scadenza superata: viene restituito l'avviso.
        var expiredDeselect = await controller.EvaluatePersonalizationSummary(
            published.Id,
            new EvaluatePersonalizationSummaryRequest(
                DeselectedVisits: new[]
                {
                    new PlannedVisitRequest(
                        proposal.Id,
                        now.AddHours(12))
                }),
            CancellationToken.None);

        var deselectedSummary = expiredDeselect
            .Should()
            .BeOfType<OkObjectResult>()
            .Which.Value
            .Should()
            .BeOfType<TouristPersonalizationSummaryResponse>()
            .Subject;

        deselectedSummary.TotalCostPerPerson.Should().Be(0m);

        deselectedSummary.CancellationWarnings.Should()
            .ContainSingle(w =>
                w.ExperienceId == proposal.Id &&
                w.Message == "Cancellation deadline expired");
    }

    /// <summary>
    /// Clock controllabile utilizzato nei test.
    /// </summary>
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    /// <summary>
    /// Servizio rating di supporto.
    /// I test di questo file non verificano le operazioni di valutazione.
    /// </summary>
    private sealed class TestRatingService : IExperienceRatingService
    {
        public Task<Result<ExperienceRatingResponse>> CreateOrUpdateRatingAsync(
            Guid itineraryId,
            Guid experienceProposalId,
            Guid sessionId,
            CreateExperienceRatingRequest request,
            CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<Result<bool>> DeleteRatingAsync(
            Guid experienceProposalId,
            Guid sessionId,
            CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<Result<ExperienceRatingSummaryResponse>> GetRatingSummaryAsync(
            Guid experienceProposalId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Result<ExperienceRatingSummaryResponse>.Success(
                    new ExperienceRatingSummaryResponse(
                        experienceProposalId,
                        null,
                        0)));
        }

        public Task<Result<ExperienceRatingResponse>> HideCommentAsync(
            Guid itineraryId,
            Guid experienceProposalId,
            Guid ratingId,
            string authenticatedEditorId,
            string reason,
            CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }

    /// <summary>
    /// Servizio ranking di supporto.
    /// In questi test il ranking non viene consultato.
    /// </summary>
    private sealed class TestRankingService : IExperienceRankingService
    {
        public Task<Result<IReadOnlyList<ExperienceRankingItemResponse>>> GetSegmentRankingAsync(
            Guid itineraryId,
            Guid segmentId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Result<IReadOnlyList<ExperienceRankingItemResponse>>.Success(
                    Array.Empty<ExperienceRankingItemResponse>()));
        }
    }

    private sealed class StubItineraryRepository : IItineraryRepository
    {
        public List<Itinerary> Items { get; } = new();

        public Task AddAsync(
            Itinerary itinerary,
            CancellationToken cancellationToken = default)
        {
            Items.Add(itinerary);
            return Task.CompletedTask;
        }

        public Task<Itinerary?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Items.FirstOrDefault(i => i.Id == id));
        }

        public Task<Itinerary?> GetByIdWithSegmentsAsync(
            Guid id,
            CancellationToken cancellationToken = default)
        {
            return GetByIdAsync(id, cancellationToken);
        }

        public Task<IReadOnlyList<Itinerary>> GetPublicCatalogAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyList<Itinerary>>(
                Items.Where(i => i.State.IsVisibleInPublicCatalog).ToList());
        }

        public Task<IReadOnlyList<Itinerary>> GetOpenForParticipationAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyList<Itinerary>>(
                Items.Where(i =>
                    i.ParticipationStatus == ParticipationStatus.Open).ToList());
        }

        public Task SaveChangesAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }
    }

    private sealed class StubProposalRepository : IExperienceProposalRepository
    {
        public List<ExperienceProposal> Items { get; } = new();

        public Task AddAsync(
            ExperienceProposal proposal,
            CancellationToken cancellationToken = default)
        {
            Items.Add(proposal);
            return Task.CompletedTask;
        }

        public Task<ExperienceProposal?> GetByIdAsync(
            Guid itineraryId,
            Guid proposalId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Items.FirstOrDefault(p =>
                    p.ItineraryId == itineraryId &&
                    p.Id == proposalId));
        }

        /// <summary>
        /// US13: Retrieves an experience proposal using only its identifier.
        /// </summary>
        public Task<ExperienceProposal?> GetByIdAsync(
            Guid proposalId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Items.FirstOrDefault(p => p.Id == proposalId));
        }

        public Task<IReadOnlyList<ExperienceProposal>> GetByItineraryAsync(
            Guid itineraryId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyList<ExperienceProposal>>(
                Items.Where(p => p.ItineraryId == itineraryId).ToList());
        }

        public Task<IReadOnlyList<ExperienceProposal>> GetByIdsAsync(
            Guid itineraryId,
            IReadOnlyCollection<Guid> proposalIds,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyList<ExperienceProposal>>(
                Items.Where(p =>
                    p.ItineraryId == itineraryId &&
                    proposalIds.Contains(p.Id)).ToList());
        }

        public Task<bool> TrySaveWithOpenParticipationAsync(
            Guid itineraryId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(true);
        }

        public Task SaveChangesAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }
    }

    private sealed class StubPackageRepository : IExperiencePackageRepository
    {
        public List<ExperiencePackage> Items { get; } = new();

        public Task AddAsync(
            ExperiencePackage package,
            CancellationToken cancellationToken = default)
        {
            Items.Add(package);
            return Task.CompletedTask;
        }

        public Task<ExperiencePackage?> GetByIdAsync(
            Guid itineraryId,
            Guid packageId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Items.FirstOrDefault(p =>
                    p.ItineraryId == itineraryId &&
                    p.Id == packageId));
        }

        public Task<IReadOnlyList<ExperiencePackage>> GetByItineraryAsync(
            Guid itineraryId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyList<ExperiencePackage>>(
                Items.Where(p => p.ItineraryId == itineraryId).ToList());
        }

        public Task<IReadOnlyList<ExperiencePackage>> GetByOperatorAsync(
            Guid itineraryId,
            string operatorId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyList<ExperiencePackage>>(
                Items.Where(p =>
                    p.ItineraryId == itineraryId &&
                    p.OperatorId == operatorId).ToList());
        }

        public Task<IReadOnlyList<ExperiencePackage>> GetActiveContainingProposalAsync(
            Guid itineraryId,
            Guid proposalId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyList<ExperiencePackage>>(
                Items.Where(p =>
                    p.ItineraryId == itineraryId &&
                    !p.IsWithdrawn &&
                    p.ContainsExperience(proposalId)).ToList());
        }

        public Task<PackageSaveOutcome> TrySaveAsync(
            Guid itineraryId,
            Guid segmentId,
            string operatorId,
            IReadOnlyCollection<Guid> includedProposalIds,
            decimal packagePrice,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(PackageSaveOutcome.Saved);
        }

        public Task<PackageSaveOutcome> TrySaveModificationAsync(
            Guid itineraryId,
            Guid packageId,
            int newVersionNumber,
            Guid segmentId,
            string operatorId,
            IReadOnlyCollection<Guid> includedProposalIds,
            decimal packagePrice,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(PackageSaveOutcome.Saved);
        }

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
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(PackageSaveOutcome.Saved);
        }

        public Task SaveChangesAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }
    }
}
