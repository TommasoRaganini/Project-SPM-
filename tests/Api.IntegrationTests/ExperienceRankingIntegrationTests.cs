using System.Net;
using System.Net.Http.Json;
using Api.IntegrationTests.Fixtures;
using Application.DTOs.Requests;
using Application.DTOs.Responses;
using Domain.Entities;
using FluentAssertions;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Api.IntegrationTests;

/// <summary>
/// Full PostgreSQL integration tests for US14 (AC01-AC08).
/// </summary>
[Collection("IntegrationTests")]
public class ExperienceRankingIntegrationTests
{
    private readonly HttpClient _client;

    private readonly DbContextOptions<ApplicationDbContext> _options =
        new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(CustomWebApplicationFactory.TestConnectionString)
            .Options;

    public ExperienceRankingIntegrationTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task AC01_AC08_EnableAndDisableRanking_ShouldPersistAndEnforceEditorAuth()
    {
        var (itineraryId, segmentId) = await SeedPublishedItineraryAsync("editor-us14");

        // Disabled by default
        var initialSegments = (await _client.GetFromJsonAsync<List<ItinerarySegmentDetailResponse>>(
            $"/api/itineraries/{itineraryId}/segments/details"))!;
        initialSegments.Single().IsRankingEnabled.Should().BeFalse();

        // Missing header -> 403
        (await _client.PutAsync($"/api/itineraries/{itineraryId}/segments/{segmentId}/ranking/enable", null))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Unauthorized editor -> 403
        using var unauth = new HttpRequestMessage(
            HttpMethod.Put, $"/api/itineraries/{itineraryId}/segments/{segmentId}/ranking/enable");
        unauth.Headers.Add("X-Editor-Id", "other-editor");
        (await _client.SendAsync(unauth)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Owner enables -> 200
        using var enable = new HttpRequestMessage(
            HttpMethod.Put, $"/api/itineraries/{itineraryId}/segments/{segmentId}/ranking/enable");
        enable.Headers.Add("X-Editor-Id", "editor-us14");
        var enableRes = await _client.SendAsync(enable);
        enableRes.StatusCode.Should().Be(HttpStatusCode.OK);
        (await enableRes.Content.ReadFromJsonAsync<ItinerarySegmentDetailResponse>())!.IsRankingEnabled.Should().BeTrue();

        // Owner disables -> 200
        using var disable = new HttpRequestMessage(
            HttpMethod.Put, $"/api/itineraries/{itineraryId}/segments/{segmentId}/ranking/disable");
        disable.Headers.Add("X-Editor-Id", "editor-us14");
        var disableRes = await _client.SendAsync(disable);
        disableRes.StatusCode.Should().Be(HttpStatusCode.OK);
        (await disableRes.Content.ReadFromJsonAsync<ItinerarySegmentDetailResponse>())!.IsRankingEnabled.Should().BeFalse();
    }

    [Fact]
    public async Task AC02_AC03_AC04_AC05_AC06_AC07_PublicCatalogRanking_EndToEnd()
    {
        var (itineraryId, segmentId) = await SeedPublishedItineraryAsync("editor-rank");

        var expLow = await CreateAndApproveProposalAsync(itineraryId, segmentId, "Low Score", "editor-rank", "op-1");
        var expTieFewer = await CreateAndApproveProposalAsync(itineraryId, segmentId, "Tie Fewer", "editor-rank", "op-1");
        var expTieMore = await CreateAndApproveProposalAsync(itineraryId, segmentId, "Tie More", "editor-rank", "op-1");
        var expUnrated = await CreateAndApproveProposalAsync(itineraryId, segmentId, "Unrated Exp", "editor-rank", "op-1");

        await AddRatingAsync(itineraryId, expLow.Id, 2);
        await AddRatingAsync(itineraryId, expTieFewer.Id, 4);
        await AddRatingAsync(itineraryId, expTieMore.Id, 4);
        await AddRatingAsync(itineraryId, expTieMore.Id, 4);

        var detailPath = $"/api/itineraries/public-catalog/{itineraryId}";

        // Disabled -> creation order, null position, real stats (AC06, AC07)
        var disabledDetail = (await _client.GetFromJsonAsync<PublicItineraryDetailResponse>(detailPath))!;
        disabledDetail.Experiences.Select(e => e.Id).Should().Equal(expLow.Id, expTieFewer.Id, expTieMore.Id, expUnrated.Id);
        disabledDetail.Experiences.Should().OnlyContain(e => e.Position == null);
        disabledDetail.Experiences.Single(e => e.Id == expTieMore.Id).RatingCount.Should().Be(2);

        // Enable ranking
        using var enable = new HttpRequestMessage(
            HttpMethod.Put, $"/api/itineraries/{itineraryId}/segments/{segmentId}/ranking/enable");
        enable.Headers.Add("X-Editor-Id", "editor-rank");
        (await _client.SendAsync(enable)).StatusCode.Should().Be(HttpStatusCode.OK);

        // Enabled -> score desc, rating count tie-break, unrated at bottom (AC02, AC03, AC04, AC06)
        var enabledDetail = (await _client.GetFromJsonAsync<PublicItineraryDetailResponse>(detailPath))!;
        enabledDetail.Experiences.Select(e => e.Id).Should().Equal(expTieMore.Id, expTieFewer.Id, expLow.Id, expUnrated.Id);
        enabledDetail.Experiences.Select(e => e.Position).Should().Equal(1, 2, 3, 4);
        enabledDetail.Experiences[3].AverageScore.Should().BeNull();
        enabledDetail.Experiences[3].RatingCount.Should().Be(0);

        // Withdraw #1 -> immediately removed (AC05)
        using var withdraw = new HttpRequestMessage(
            HttpMethod.Post, $"/api/itineraries/{itineraryId}/proposals/{expTieMore.Id}/withdraw");
        withdraw.Headers.Add("X-Operator-Id", "op-1");
        (await _client.SendAsync(withdraw)).StatusCode.Should().Be(HttpStatusCode.OK);

        var afterWithdraw = (await _client.GetFromJsonAsync<PublicItineraryDetailResponse>(detailPath))!;
        afterWithdraw.Experiences.Select(e => e.Id).Should().Equal(expTieFewer.Id, expLow.Id, expUnrated.Id);
        afterWithdraw.Experiences.Select(e => e.Position).Should().Equal(1, 2, 3);
    }

    private async Task<(Guid ItineraryId, Guid SegmentId)> SeedPublishedItineraryAsync(string editorId)
    {
        var itinerary = Itinerary.CreateDraft("US14 Trail", "Culture", "Desc", "Italy", editorId).Value!;
        itinerary.AddStop("First", "Start", 41, 12);
        itinerary.AddStop("Second", "End", 42, 13);
        itinerary.Publish();
        itinerary.OpenParticipation(editorId);

        await using var db = new ApplicationDbContext(_options);
        db.Itineraries.Add(itinerary);
        await db.SaveChangesAsync();

        return (itinerary.Id, itinerary.Segments.Single().Id);
    }

    private async Task<ExperienceProposalResponse> CreateAndApproveProposalAsync(
        Guid itineraryId, Guid segmentId, string title, string editorId, string operatorId)
    {
        using var submit = new HttpRequestMessage(
            HttpMethod.Post, $"/api/itineraries/{itineraryId}/segments/{segmentId}/proposals");
        submit.Headers.Add("X-Operator-Id", operatorId);
        submit.Content = JsonContent.Create(new SubmitExperienceProposalRequest(
            title, $"{title} desc", 41, 12, "Free"));
        var submitRes = await _client.SendAsync(submit);
        submitRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = (await submitRes.Content.ReadFromJsonAsync<ExperienceProposalResponse>())!;

        using var approve = new HttpRequestMessage(
            HttpMethod.Post, $"/api/itineraries/{itineraryId}/proposals/{created.Id}/approve");
        approve.Headers.Add("X-Editor-Id", editorId);
        var approveRes = await _client.SendAsync(approve);
        approveRes.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await approveRes.Content.ReadFromJsonAsync<ExperienceProposalResponse>())!;
    }

    private async Task AddRatingAsync(Guid itineraryId, Guid proposalId, int score)
    {
        using var req = new HttpRequestMessage(
            HttpMethod.Post, $"/api/itineraries/{itineraryId}/proposals/{proposalId}/ratings");
        req.Headers.Add("X-Session-Id", Guid.NewGuid().ToString());
        req.Content = JsonContent.Create(new CreateExperienceRatingRequest(score, null));
        (await _client.SendAsync(req)).StatusCode.Should().Be(HttpStatusCode.OK);
    }
}

