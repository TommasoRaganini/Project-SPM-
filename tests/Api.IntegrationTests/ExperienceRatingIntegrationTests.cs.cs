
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
/// Integration tests for US13 AC02 and AC06.
/// </summary>
[Collection("IntegrationTests")]
public class ExperienceRatingIntegrationTests
{
    private readonly HttpClient _client;

    private readonly DbContextOptions<ApplicationDbContext> _options =
        new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(CustomWebApplicationFactory.TestConnectionString)
            .Options;

    public ExperienceRatingIntegrationTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();

        _client.DefaultRequestHeaders.Add(
            "X-Operator-Id",
            "operator-us13");
    }

    // ---------------------------------------------------------
    // AC02 - Validation
    // ---------------------------------------------------------

    [Fact]
    public async Task AC02_MissingScore_ShouldReturnBadRequest()
    {
        var (itineraryId, proposal) = await CreatePendingProposalAsync();

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            GetRatingPath(itineraryId, proposal.Id));

        request.Headers.Add("X-Session-Id", Guid.NewGuid().ToString());
        request.Content = JsonContent.Create(new
        {
            comment = "A nice experience"
        });

        var response = await _client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        await using var db = new ApplicationDbContext(_options);

        (await db.ExperienceRatings.AnyAsync(
            rating => rating.ExperienceProposalId == proposal.Id))
            .Should().BeFalse();
    }

    [Fact]
    public async Task AC02_NonIntegerScore_ShouldReturnBadRequest()
    {
        var (itineraryId, proposal) = await CreatePendingProposalAsync();

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            GetRatingPath(itineraryId, proposal.Id));

        request.Headers.Add("X-Session-Id", Guid.NewGuid().ToString());
        request.Content = JsonContent.Create(new
        {
            score = 3.5,
            comment = "A nice experience"
        });

        var response = await _client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        await using var db = new ApplicationDbContext(_options);

        (await db.ExperienceRatings.AnyAsync(
            rating => rating.ExperienceProposalId == proposal.Id))
            .Should().BeFalse();
    }

    [Fact]
    public async Task AC02_NonApprovedExperience_ShouldReturnBadRequest()
    {
        var (itineraryId, proposal) = await CreatePendingProposalAsync();

        proposal.Status.Should().Be("PendingApproval");

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            GetRatingPath(itineraryId, proposal.Id));

        request.Headers.Add("X-Session-Id", Guid.NewGuid().ToString());
        request.Content = JsonContent.Create(
            new CreateExperienceRatingRequest(4, "A nice experience"));

        var response = await _client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        await using var db = new ApplicationDbContext(_options);

        (await db.ExperienceRatings.AnyAsync(
            rating => rating.ExperienceProposalId == proposal.Id))
            .Should().BeFalse();
    }

    // ---------------------------------------------------------
    // AC06 - Rating summary
    // ---------------------------------------------------------

    [Fact]
    public async Task AC06_NoRatings_ShouldReturnNullAverageAndZeroCount()
    {
        var (itineraryId, proposal) = await CreateApprovedProposalAsync();

        var response = await _client.GetAsync(
            GetRatingSummaryPath(itineraryId, proposal.Id));

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var summary =
            await response.Content.ReadFromJsonAsync<ExperienceRatingSummaryResponse>();

        summary.Should().NotBeNull();
        summary!.ExperienceProposalId.Should().Be(proposal.Id);
        summary.AverageScore.Should().BeNull();
        summary.RatingCount.Should().Be(0);
    }

    [Fact]
    public async Task AC06_ExistingRatings_ShouldReturnAverageAndCount()
    {
        var (itineraryId, proposal) = await CreateApprovedProposalAsync();

        await CreateRatingAsync(itineraryId, proposal.Id, 4);
        await CreateRatingAsync(itineraryId, proposal.Id, 5);
        await CreateRatingAsync(itineraryId, proposal.Id, 5);

        var response = await _client.GetAsync(
            GetRatingSummaryPath(itineraryId, proposal.Id));

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var summary =
            await response.Content.ReadFromJsonAsync<ExperienceRatingSummaryResponse>();

        summary.Should().NotBeNull();
        summary!.ExperienceProposalId.Should().Be(proposal.Id);
        summary.AverageScore.Should().Be(4.7m);
        summary.RatingCount.Should().Be(3);
    }

    [Fact]
    public async Task AC06_OtherProposalRatings_ShouldNotBeIncluded()
    {
        var (firstItineraryId, firstProposal) =
            await CreateApprovedProposalAsync();

        var (secondItineraryId, secondProposal) =
            await CreateApprovedProposalAsync();

        await CreateRatingAsync(firstItineraryId, firstProposal.Id, 4);
        await CreateRatingAsync(firstItineraryId, firstProposal.Id, 5);

        // La seconda valutazione appartiene a un altro itinerario
        // e a un'altra proposal.
        await CreateRatingAsync(secondItineraryId, secondProposal.Id, 1);

        var response = await _client.GetAsync(
            GetRatingSummaryPath(firstItineraryId, firstProposal.Id));

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var summary =
            await response.Content.ReadFromJsonAsync<ExperienceRatingSummaryResponse>();

        summary.Should().NotBeNull();
        summary!.ExperienceProposalId.Should().Be(firstProposal.Id);
        summary.AverageScore.Should().Be(4.5m);
        summary.RatingCount.Should().Be(2);
    }

    // ---------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------

    private async Task<(Guid ItineraryId, ExperienceProposalResponse Proposal)>
        CreatePendingProposalAsync()
    {
        var itinerary = Itinerary.CreateDraft(
            "US13 Test Trail",
            "Nature",
            "Test route",
            "Italy",
            "editor-us13").Value!;

        itinerary.AddStop("First stop", "Start", 41, 12);
        itinerary.AddStop("Second stop", "End", 42, 13);

        itinerary.Publish();
        itinerary.OpenParticipation("editor-us13");

        await using (var db = new ApplicationDbContext(_options))
        {
            db.Itineraries.Add(itinerary);
            await db.SaveChangesAsync();
        }

        var path =
            $"/api/itineraries/{itinerary.Id}/segments/{itinerary.Segments.Single().Id}/proposals";

        var proposalRequest = new SubmitExperienceProposalRequest(
            "US13 Test Experience",
            "Experience created for rating integration tests",
            41,
            12,
            "Free");

        var response = await _client.PostAsJsonAsync(path, proposalRequest);

        response.StatusCode.Should().Be(HttpStatusCode.Created);

        var proposal =
            (await response.Content.ReadFromJsonAsync<ExperienceProposalResponse>())!;

        proposal.Status.Should().Be("PendingApproval");

        return (itinerary.Id, proposal);
    }

    private async Task<(Guid ItineraryId, ExperienceProposalResponse Proposal)>
        CreateApprovedProposalAsync()
    {
        var (itineraryId, proposal) = await CreatePendingProposalAsync();

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/itineraries/{itineraryId}/proposals/{proposal.Id}/approve");

        request.Headers.Add("X-Editor-Id", "editor-us13");

        var response = await _client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var approvedProposal =
            (await response.Content.ReadFromJsonAsync<ExperienceProposalResponse>())!;

        approvedProposal.Status.Should().Be("Approved");

        return (itineraryId, approvedProposal);
    }

    private async Task CreateRatingAsync(
        Guid itineraryId,
        Guid proposalId,
        int score)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            GetRatingPath(itineraryId, proposalId));

        request.Headers.Add("X-Session-Id", Guid.NewGuid().ToString());

        request.Content = JsonContent.Create(
            new CreateExperienceRatingRequest(score, null));

        var response = await _client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private static string GetRatingPath(Guid itineraryId, Guid proposalId)
        => $"/api/itineraries/{itineraryId}/proposals/{proposalId}/ratings";

    private static string GetRatingSummaryPath(Guid itineraryId, Guid proposalId)
        => $"/api/itineraries/{itineraryId}/proposals/{proposalId}/ratings/summary";
}
