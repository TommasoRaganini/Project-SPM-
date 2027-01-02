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
/// Full PostgreSQL integration tests for US13 (AC01-AC08).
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
        _client.DefaultRequestHeaders.Add("X-Operator-Id", "operator-us13");
    }

    [Fact]
    public async Task AC01_AC04_AC05_AC08_CreateUpdateListAndDeleteRating_ShouldPersistCorrectly()
    {
        var (itineraryId, proposal) = await CreateApprovedProposalAsync();
        var session1 = Guid.NewGuid();
        var session2 = Guid.NewGuid();

        // Create rating from session 1 with comment (AC01, AC08)
        var created = await SendRatingAsync(itineraryId, proposal.Id, session1, 3, "Initial review");
        created.StatusCode.Should().Be(HttpStatusCode.OK);
        var createdBody = (await created.Content.ReadFromJsonAsync<ExperienceRatingResponse>())!;
        createdBody.Score.Should().Be(3);
        createdBody.Comment.Should().Be("Initial review");

        // Update rating from same session (AC04)
        var updated = await SendRatingAsync(itineraryId, proposal.Id, session1, 5, "Updated review");
        updated.StatusCode.Should().Be(HttpStatusCode.OK);
        var updatedBody = (await updated.Content.ReadFromJsonAsync<ExperienceRatingResponse>())!;
        updatedBody.Id.Should().Be(createdBody.Id);
        updatedBody.Score.Should().Be(5);
        updatedBody.Comment.Should().Be("Updated review");

        // Second anonymous session creates separate rating (AC04, AC08)
        var second = await SendRatingAsync(itineraryId, proposal.Id, session2, 4, null);
        second.StatusCode.Should().Be(HttpStatusCode.OK);

        // List ratings returns both
        var listResponse = await _client.GetAsync(GetRatingPath(itineraryId, proposal.Id));
        listResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var list = (await listResponse.Content.ReadFromJsonAsync<List<ExperienceRatingResponse>>())!;
        list.Should().HaveCount(2);

        // Summary reflects average 4.5 and count 2 (AC06)
        var summaryBefore = (await _client.GetFromJsonAsync<ExperienceRatingSummaryResponse>(
            GetRatingSummaryPath(itineraryId, proposal.Id)))!;
        summaryBefore.AverageScore.Should().Be(4.5m);
        summaryBefore.RatingCount.Should().Be(2);

        // Delete with unknown session returns 404 (AC05)
        using var unknownDelete = new HttpRequestMessage(HttpMethod.Delete, GetRatingPath(itineraryId, proposal.Id));
        unknownDelete.Headers.Add("X-Session-Id", Guid.NewGuid().ToString());
        (await _client.SendAsync(unknownDelete)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Delete session 1 rating returns 204 (AC05)
        using var deleteReq = new HttpRequestMessage(HttpMethod.Delete, GetRatingPath(itineraryId, proposal.Id));
        deleteReq.Headers.Add("X-Session-Id", session1.ToString());
        (await _client.SendAsync(deleteReq)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Summary now reflects only session 2
        var summaryAfter = (await _client.GetFromJsonAsync<ExperienceRatingSummaryResponse>(
            GetRatingSummaryPath(itineraryId, proposal.Id)))!;
        summaryAfter.AverageScore.Should().Be(4.0m);
        summaryAfter.RatingCount.Should().Be(1);
    }

    [Fact]
    public async Task AC02_AC03_InvalidPayloadAndNonApprovedProposal_ShouldReturnBadRequest()
    {
        var (itineraryId, pendingProposal) = await CreatePendingProposalAsync();

        var missingScore = await SendRawRatingAsync(itineraryId, pendingProposal.Id, Guid.NewGuid(), new { comment = "Nice" });
        missingScore.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var decimalScore = await SendRawRatingAsync(itineraryId, pendingProposal.Id, Guid.NewGuid(), new { score = 3.5, comment = "Nice" });
        decimalScore.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var pending = await SendRatingAsync(itineraryId, pendingProposal.Id, Guid.NewGuid(), 4, "Too early");
        pending.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var (approvedItineraryId, approvedProposal) = await CreateApprovedProposalAsync();
        var outOfRange = await SendRatingAsync(approvedItineraryId, approvedProposal.Id, Guid.NewGuid(), 6, "Invalid");
        outOfRange.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var tooLongComment = await SendRatingAsync(approvedItineraryId, approvedProposal.Id, Guid.NewGuid(), 5, new string('A', 501));
        tooLongComment.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        await using var db = new ApplicationDbContext(_options);
        (await db.ExperienceRatings.AnyAsync(r =>
            r.ExperienceProposalId == pendingProposal.Id || r.ExperienceProposalId == approvedProposal.Id))
            .Should().BeFalse();
    }

    [Fact]
    public async Task AC06_Summary_ShouldReturnNotFoundForUnknownOrMismatchedItinerary()
    {
        var (_, proposal) = await CreateApprovedProposalAsync();

        var mismatched = await _client.GetAsync(GetRatingSummaryPath(Guid.NewGuid(), proposal.Id));
        mismatched.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var missing = await _client.GetAsync(GetRatingSummaryPath(Guid.NewGuid(), Guid.NewGuid()));
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AC06_ExistingRatings_ShouldReturnAverageAndCount_IsolatedPerProposal()
    {
        var (firstItineraryId, firstProposal) = await CreateApprovedProposalAsync();
        var (secondItineraryId, secondProposal) = await CreateApprovedProposalAsync();

        var emptySummary = (await _client.GetFromJsonAsync<ExperienceRatingSummaryResponse>(
            GetRatingSummaryPath(firstItineraryId, firstProposal.Id)))!;
        emptySummary.AverageScore.Should().BeNull();
        emptySummary.RatingCount.Should().Be(0);

        await SendRatingAsync(firstItineraryId, firstProposal.Id, Guid.NewGuid(), 4, null);
        await SendRatingAsync(firstItineraryId, firstProposal.Id, Guid.NewGuid(), 5, null);
        await SendRatingAsync(firstItineraryId, firstProposal.Id, Guid.NewGuid(), 5, null);
        await SendRatingAsync(secondItineraryId, secondProposal.Id, Guid.NewGuid(), 1, null);

        var summary = (await _client.GetFromJsonAsync<ExperienceRatingSummaryResponse>(
            GetRatingSummaryPath(firstItineraryId, firstProposal.Id)))!;
        summary.ExperienceProposalId.Should().Be(firstProposal.Id);
        summary.AverageScore.Should().Be(4.7m);
        summary.RatingCount.Should().Be(3);
    }

    [Fact]
    public async Task AC07_HideComment_ShouldEnforceEditorAuthBlockIdorAndKeepScore()
    {
        var (itineraryA, proposalA) = await CreateApprovedProposalAsync("editor-a");
        var (itineraryB, proposalB) = await CreateApprovedProposalAsync("editor-b");

        var session = Guid.NewGuid();
        var ratingRes = await SendRatingAsync(itineraryA, proposalA.Id, session, 2, "Inappropriate comment");
        ratingRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var rating = (await ratingRes.Content.ReadFromJsonAsync<ExperienceRatingResponse>())!;

        var hidePath = $"{GetRatingPath(itineraryA, proposalA.Id)}/{rating.Id}/hide-comment";

        // Missing editor header -> 403
        var noAuth = await _client.PutAsJsonAsync(hidePath, new HideExperienceRatingCommentRequest("Reason"));
        noAuth.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Wrong editor -> 403
        using var wrongEditor = new HttpRequestMessage(HttpMethod.Put, hidePath);
        wrongEditor.Headers.Add("X-Editor-Id", "editor-b");
        wrongEditor.Content = JsonContent.Create(new HideExperienceRatingCommentRequest("Reason"));
        (await _client.SendAsync(wrongEditor)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Cross-itinerary IDOR attempt: editor-b uses itineraryB with proposalA -> 404
        using var idor = new HttpRequestMessage(
            HttpMethod.Put,
            $"{GetRatingPath(itineraryB, proposalA.Id)}/{rating.Id}/hide-comment");
        idor.Headers.Add("X-Editor-Id", "editor-b");
        idor.Content = JsonContent.Create(new HideExperienceRatingCommentRequest("IDOR"));
        (await _client.SendAsync(idor)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Responsible editor hides comment -> 200
        using var validHide = new HttpRequestMessage(HttpMethod.Put, hidePath);
        validHide.Headers.Add("X-Editor-Id", "editor-a");
        validHide.Content = JsonContent.Create(new HideExperienceRatingCommentRequest("Offensive language"));
        var hiddenRes = await _client.SendAsync(validHide);
        hiddenRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var hiddenBody = (await hiddenRes.Content.ReadFromJsonAsync<ExperienceRatingResponse>())!;
        hiddenBody.IsCommentHidden.Should().BeTrue();
        hiddenBody.Comment.Should().BeNull();
        hiddenBody.CommentModerationReason.Should().Be("Offensive language");

        // Resubmitting same comment keeps moderation active
        var resubmit = await SendRatingAsync(itineraryA, proposalA.Id, session, 3, "inappropriate comment");
        resubmit.StatusCode.Should().Be(HttpStatusCode.OK);
        var resubmittedBody = (await resubmit.Content.ReadFromJsonAsync<ExperienceRatingResponse>())!;
        resubmittedBody.IsCommentHidden.Should().BeTrue();
        resubmittedBody.Comment.Should().BeNull();
        resubmittedBody.Score.Should().Be(3);

        // GET ratings masks comment, summary still includes score
        var listed = (await _client.GetFromJsonAsync<List<ExperienceRatingResponse>>(GetRatingPath(itineraryA, proposalA.Id)))!;
        listed.Single().Comment.Should().BeNull();
        listed.Single().IsCommentHidden.Should().BeTrue();

        var summary = (await _client.GetFromJsonAsync<ExperienceRatingSummaryResponse>(GetRatingSummaryPath(itineraryA, proposalA.Id)))!;
        summary.AverageScore.Should().Be(3.0m);
        summary.RatingCount.Should().Be(1);

        // Ensure proposalB was untouched
        var summaryB = (await _client.GetFromJsonAsync<ExperienceRatingSummaryResponse>(GetRatingSummaryPath(itineraryB, proposalB.Id)))!;
        summaryB.RatingCount.Should().Be(0);
    }

    private async Task<(Guid ItineraryId, ExperienceProposalResponse Proposal)> CreatePendingProposalAsync(
        string editorId = "editor-us13")
    {
        var itinerary = Itinerary.CreateDraft(
            "US13 Test Trail",
            "Nature",
            "Test route",
            "Italy",
            editorId).Value!;

        itinerary.AddStop("First stop", "Start", 41, 12);
        itinerary.AddStop("Second stop", "End", 42, 13);
        itinerary.Publish();
        itinerary.OpenParticipation(editorId);

        await using (var db = new ApplicationDbContext(_options))
        {
            db.Itineraries.Add(itinerary);
            await db.SaveChangesAsync();
        }

        var path = $"/api/itineraries/{itinerary.Id}/segments/{itinerary.Segments.Single().Id}/proposals";
        var response = await _client.PostAsJsonAsync(path, new SubmitExperienceProposalRequest(
            "US13 Test Experience",
            "Experience created for rating integration tests",
            41,
            12,
            "Free"));

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var proposal = (await response.Content.ReadFromJsonAsync<ExperienceProposalResponse>())!;
        return (itinerary.Id, proposal);
    }

    private async Task<(Guid ItineraryId, ExperienceProposalResponse Proposal)> CreateApprovedProposalAsync(
        string editorId = "editor-us13")
    {
        var (itineraryId, proposal) = await CreatePendingProposalAsync(editorId);

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/itineraries/{itineraryId}/proposals/{proposal.Id}/approve");
        request.Headers.Add("X-Editor-Id", editorId);

        var response = await _client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var approvedProposal = (await response.Content.ReadFromJsonAsync<ExperienceProposalResponse>())!;
        return (itineraryId, approvedProposal);
    }

    private async Task<HttpResponseMessage> SendRatingAsync(
        Guid itineraryId, Guid proposalId, Guid sessionId, int score, string? comment)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, GetRatingPath(itineraryId, proposalId));
        request.Headers.Add("X-Session-Id", sessionId.ToString());
        request.Content = JsonContent.Create(new CreateExperienceRatingRequest(score, comment));
        return await _client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> SendRawRatingAsync(
        Guid itineraryId, Guid proposalId, Guid sessionId, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, GetRatingPath(itineraryId, proposalId));
        request.Headers.Add("X-Session-Id", sessionId.ToString());
        request.Content = JsonContent.Create(body);
        return await _client.SendAsync(request);
    }

    private static string GetRatingPath(Guid itineraryId, Guid proposalId)
        => $"/api/itineraries/{itineraryId}/proposals/{proposalId}/ratings";

    private static string GetRatingSummaryPath(Guid itineraryId, Guid proposalId)
        => $"/api/itineraries/{itineraryId}/proposals/{proposalId}/ratings/summary";
}

