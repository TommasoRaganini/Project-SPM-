using Api.Controllers;
using Application.DTOs.Responses;
using Application.Interfaces;
using Application.Services;
using Domain.Entities;
using Domain.States;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace Api.IntegrationTests;

public class ExperienceRankingApiContractTests
{
    [Fact]
    public async Task SegmentRankingEndpoints_ShouldReturnDetailedSegmentAndEnforceEditorAuth()
    {
        var itineraries = new StubItineraryRepository();
        var itinerary = Itinerary.CreateDraft("Trail", "Culture", "Desc", "Italy", "editor-owner").Value!;
        itinerary.AddStop("Stop A", "Start", 41, 12);
        itinerary.AddStop("Stop B", "End", 42, 13);
        itinerary.Publish();
        itineraries.Items.Add(itinerary);
        var segment = itinerary.GetOrderedSegments().Single();

        var controller = new ItinerariesController(new ItineraryService(itineraries));

        (await controller.EnableSegmentRanking(itinerary.Id, segment.Id, "other", CancellationToken.None))
            .Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);

        (await controller.EnableSegmentRanking(itinerary.Id, Guid.NewGuid(), "editor-owner", CancellationToken.None))
            .Should().BeOfType<NotFoundObjectResult>();

        var enabled = (await controller.EnableSegmentRanking(itinerary.Id, segment.Id, "editor-owner", CancellationToken.None))
            .Should().BeOfType<OkObjectResult>().Which.Value
            .Should().BeOfType<ItinerarySegmentDetailResponse>().Subject;
        enabled.Id.Should().Be(segment.Id);
        enabled.IsRankingEnabled.Should().BeTrue();

        var disabled = (await controller.DisableSegmentRanking(itinerary.Id, segment.Id, "editor-owner", CancellationToken.None))
            .Should().BeOfType<OkObjectResult>().Which.Value
            .Should().BeOfType<ItinerarySegmentDetailResponse>().Subject;
        disabled.Id.Should().Be(segment.Id);
        disabled.IsRankingEnabled.Should().BeFalse();
    }

    [Fact]
    public async Task PublicCatalogController_ShouldToggleRankingAndExcludeWithdrawnImmediately()
    {
        var itineraries = new StubItineraryRepository();
        var proposals = new StubProposalRepository();
        var packages = new StubPackageRepository();
        var ratings = new StubRatingRepository();

        var itinerary = Itinerary.CreateDraft("Trail", "Culture", "Desc", "Italy", "editor").Value!;
        itinerary.AddStop("Stop A", "Start", 41, 12);
        itinerary.AddStop("Stop B", "End", 42, 13);
        itinerary.Publish();
        itineraries.Items.Add(itinerary);
        var segment = itinerary.GetOrderedSegments().Single();

        var baseTime = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
        var low = CreateApproved(itinerary.Id, segment.Id, "Low", baseTime, baseTime);
        var high = CreateApproved(itinerary.Id, segment.Id, "High", baseTime.AddMinutes(5), baseTime.AddMinutes(5));
        var unrated = CreateApproved(itinerary.Id, segment.Id, "Unrated", baseTime.AddMinutes(10), baseTime.AddMinutes(10));
        proposals.Items.AddRange(new[] { low, high, unrated });

        ratings.Items.Add(ExperienceRating.Create(low.Id, Guid.NewGuid(), 2, null, DateTimeOffset.UtcNow).Value!);
        ratings.Items.Add(ExperienceRating.Create(high.Id, Guid.NewGuid(), 5, null, DateTimeOffset.UtcNow).Value!);

        var rankingService = new ExperienceRankingService(itineraries, proposals, ratings);
        var catalogController = new PublicCatalogController(
            new PublicCatalogService(itineraries, proposals, packages, ratings, rankingService));

        // Ranking disabled -> US21 order, position null
        var disabledDetail = (await catalogController.GetPublishedById(itinerary.Id, CancellationToken.None))
            .Should().BeOfType<OkObjectResult>().Which.Value
            .Should().BeOfType<PublicItineraryDetailResponse>().Subject;
        disabledDetail.Experiences.Select(e => e.Id).Should().Equal(low.Id, high.Id, unrated.Id);
        disabledDetail.Experiences.Should().OnlyContain(e => e.Position == null);

        // Ranking enabled -> sorted by score desc, unrated last
        segment.SetRankingEnabled(true);
        var enabledDetail = (await catalogController.GetPublishedById(itinerary.Id, CancellationToken.None))
            .Should().BeOfType<OkObjectResult>().Which.Value
            .Should().BeOfType<PublicItineraryDetailResponse>().Subject;
        enabledDetail.Experiences.Select(e => e.Id).Should().Equal(high.Id, low.Id, unrated.Id);
        enabledDetail.Experiences.Select(e => e.Position).Should().Equal(1, 2, 3);
        enabledDetail.Experiences[2].AverageScore.Should().BeNull();

        // Withdraw top -> immediately excluded
        high.Withdraw().IsSuccess.Should().BeTrue();
        var afterWithdraw = (await catalogController.GetPublishedById(itinerary.Id, CancellationToken.None))
            .Should().BeOfType<OkObjectResult>().Which.Value
            .Should().BeOfType<PublicItineraryDetailResponse>().Subject;
        afterWithdraw.Experiences.Select(e => e.Id).Should().Equal(low.Id, unrated.Id);
        afterWithdraw.Experiences.Select(e => e.Position).Should().Equal(1, 2);
    }

    private static ExperienceProposal CreateApproved(
        Guid itineraryId, Guid segmentId, string title, DateTime createdAt, DateTime approvedAt)
    {
        var p = ExperienceProposal.Create(
            itineraryId, segmentId, "op", title, "Desc", 41, 12, createdAtUtc: createdAt).Value!;
        p.Approve(approvedAt).IsSuccess.Should().BeTrue();
        return p;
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
        public Task<IReadOnlyList<ExperienceProposal>> GetByItineraryAsync(Guid itineraryId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ExperienceProposal>>(Items.Where(p => p.ItineraryId == itineraryId).OrderBy(p => p.CreatedAtUtc).ThenBy(p => p.Id).ToList());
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

