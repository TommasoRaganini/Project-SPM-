using System.Net;
using System.Net.Http.Json;
using Api.IntegrationTests.Fixtures;
using Application.DTOs.Requests;
using Application.DTOs.Responses;
using Domain.Entities;
using Domain.States;
using FluentAssertions;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Api.IntegrationTests;

[Collection("IntegrationTests")]
public class OperatorParticipationIntegrationTests
{
    private readonly HttpClient _client;

    public OperatorParticipationIntegrationTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task AC06_ConcurrentOpen_ShouldPersistOnlyOneHistoryEntry()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(CustomWebApplicationFactory.TestConnectionString).Options;
        await using var first = new ApplicationDbContext(options);
        await using var second = new ApplicationDbContext(options);
        var itinerary = Itinerary.CreateDraft("Trail", "Nature", "Test route", "Italy", "owner").Value!;
        itinerary.AddStop("First", "Start", 41, 12);
        itinerary.AddStop("Second", "End", 42, 13);
        itinerary.Publish().IsSuccess.Should().BeTrue();
        first.Itineraries.Add(itinerary);
        await first.SaveChangesAsync();

        // Both editors read Closed before either request saves its transition.
        var stale = await second.Itineraries.SingleAsync(i => i.Id == itinerary.Id);
        stale.RestoreState();
        itinerary.OpenParticipation("owner").IsSuccess.Should().BeTrue();
        stale.OpenParticipation("owner").IsSuccess.Should().BeTrue();
        await first.SaveChangesAsync();
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());

        var history = await first.ItineraryParticipationHistory
            .Where(entry => entry.ItineraryId == itinerary.Id).ToListAsync();
        history.Should().ContainSingle();
    }

    [Fact]
    public async Task US06_CompleteParticipationAndSegmentProposalWorkflow_ShouldEnforceAllAcceptanceCriteria()
    {
        var editorId = "editor-us06-owner";
        var otherEditorId = "editor-us06-intruder";
        var operatorId = "operator-us06-winery";

        // 1. Create a draft itinerary and add 3 stops, then reorder them to verify persisted segment recalculation
        using var createMsg = new HttpRequestMessage(HttpMethod.Post, "/api/itineraries");
        createMsg.Headers.Add("X-Editor-Id", editorId);
        createMsg.Content = JsonContent.Create(new CreateItineraryRequest(
            "Chianti Classico Wine & Castles",
            "Food & Heritage",
            "Route through medieval castles and vineyards",
            "Chianti, Tuscany"));

        var createResponse = await _client.SendAsync(createMsg);
        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = (await createResponse.Content.ReadFromJsonAsync<ItineraryResponse>())!;
        var itineraryId = created.Id;

        var stop1 = await AddStopAsync(itineraryId, editorId, "Castellina in Chianti", "Etruscan fortress town", 43.4691, 11.2882);
        var stop2 = await AddStopAsync(itineraryId, editorId, "Radda in Chianti", "Medieval hilltop village", 43.4867, 11.3731);
        var stop3 = await AddStopAsync(itineraryId, editorId, "Gaiole in Chianti", "Valley of castles", 43.4678, 11.4339);

        using var reorderMsg = new HttpRequestMessage(HttpMethod.Put, $"/api/itineraries/{itineraryId}/stops/order");
        reorderMsg.Headers.Add("X-Editor-Id", editorId);
        reorderMsg.Content = JsonContent.Create(new ReorderItineraryStopsRequest(new[] { stop1.Id, stop3.Id, stop2.Id }));
        var reorderResponse = await _client.SendAsync(reorderMsg);
        reorderResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // 2. AC01: Attempting to open participation on a Draft itinerary must fail (400 Bad Request)
        using var draftOpenMsg = new HttpRequestMessage(HttpMethod.Post, $"/api/itineraries/{itineraryId}/participation/open");
        draftOpenMsg.Headers.Add("X-Editor-Id", editorId);
        var draftOpenResponse = await _client.SendAsync(draftOpenMsg);
        draftOpenResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // 3. Publish the itinerary (initially Closed to participation)
        using var publishMsg = new HttpRequestMessage(HttpMethod.Post, $"/api/itineraries/{itineraryId}/publish");
        publishMsg.Headers.Add("X-Editor-Id", editorId);
        var publishResponse = await _client.SendAsync(publishMsg);
        publishResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var published = (await publishResponse.Content.ReadFromJsonAsync<ItineraryResponse>())!;
        published.Status.Should().Be("Published");
        published.ParticipationStatus.Should().Be("Closed");

        // Retrieve persisted detailed segments (Stop1 -> Stop3, Stop3 -> Stop2)
        var segmentsResponse = await _client.GetAsync($"/api/itineraries/{itineraryId}/segments/details");
        segmentsResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var segments = (await segmentsResponse.Content.ReadFromJsonAsync<List<ItinerarySegmentDetailResponse>>())!;
        segments.Should().HaveCount(2);
        segments[0].FromStopId.Should().Be(stop1.Id);
        segments[0].ToStopId.Should().Be(stop3.Id);
        segments[0].Position.Should().Be(1);
        segments[1].FromStopId.Should().Be(stop3.Id);
        segments[1].ToStopId.Should().Be(stop2.Id);
        segments[1].Position.Should().Be(2);
        var firstSegmentId = segments[0].Id;

        // 4. AC05: Unauthorized or unauthenticated editor cannot change participation status or read audit history
        using var unauthOpenMsg = new HttpRequestMessage(HttpMethod.Post, $"/api/itineraries/{itineraryId}/participation/open");
        unauthOpenMsg.Headers.Add("X-Editor-Id", otherEditorId);
        var unauthOpenResponse = await _client.SendAsync(unauthOpenMsg);
        unauthOpenResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var noHeaderOpenResponse = await _client.PostAsync($"/api/itineraries/{itineraryId}/participation/open", null);
        noHeaderOpenResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        using var unauthHistoryMsg = new HttpRequestMessage(HttpMethod.Get, $"/api/itineraries/{itineraryId}/participation/history");
        unauthHistoryMsg.Headers.Add("X-Editor-Id", otherEditorId);
        var unauthHistoryResponse = await _client.SendAsync(unauthHistoryMsg);
        unauthHistoryResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 5. AC03: While participation is Closed, operator proposal submission is rejected with explanatory message
        var proposalRequest = new SubmitExperienceProposalRequest(
            "Castle Cellar Tasting",
            "Tasting of Chianti Classico Riserva with local cheeses",
            43.4700,
            11.3600,
            PricingType: "Paid",
            Price: 28.50m,
            DurationMinutes: 75);

        using var closedProposalMsg = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/itineraries/{itineraryId}/segments/{firstSegmentId}/proposals");
        closedProposalMsg.Headers.Add("X-Operator-Id", operatorId);
        closedProposalMsg.Content = JsonContent.Create(proposalRequest);
        var closedProposalResponse = await _client.SendAsync(closedProposalMsg);
        closedProposalResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var closedBody = await closedProposalResponse.Content.ReadAsStringAsync();
        closedBody.Should().Contain(ClosedParticipationState.ClosedProposalRejectionMessage);

        // AC03 precedence: even with incomplete/missing payload fields, Closed participation returns the explanatory message
        using var closedEmptyProposalMsg = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/itineraries/{itineraryId}/segments/{firstSegmentId}/proposals");
        closedEmptyProposalMsg.Headers.Add("X-Operator-Id", operatorId);
        closedEmptyProposalMsg.Content = JsonContent.Create(new SubmitExperienceProposalRequest("", "", null, null));
        var closedEmptyProposalResponse = await _client.SendAsync(closedEmptyProposalMsg);
        closedEmptyProposalResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await closedEmptyProposalResponse.Content.ReadAsStringAsync())
            .Should().Contain(ClosedParticipationState.ClosedProposalRejectionMessage);

        // 6. AC01 & AC04: Authorized editor sets participation to Open; Published status remains intact
        var beforeTransitionsUtc = DateTime.UtcNow.AddSeconds(-2);
        using var openMsg = new HttpRequestMessage(HttpMethod.Post, $"/api/itineraries/{itineraryId}/participation/open");
        openMsg.Headers.Add("X-Editor-Id", editorId);
        var openResponse = await _client.SendAsync(openMsg);
        openResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var openedState = (await openResponse.Content.ReadFromJsonAsync<ItineraryParticipationResponse>())!;
        openedState.ParticipationStatus.Should().Be("Open");
        openedState.CanAcceptProposals.Should().BeTrue();
        openedState.ItineraryStatus.Should().Be("Published");
        openedState.Segments.Should().HaveCount(2);

        // Open itinerary appears in operator discovery endpoint
        using var discoverMsg = new HttpRequestMessage(HttpMethod.Get, "/api/itineraries/open-for-participation");
        discoverMsg.Headers.Add("X-Operator-Id", operatorId);
        var discoverResponse = await _client.SendAsync(discoverMsg);
        discoverResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var openList = (await discoverResponse.Content.ReadFromJsonAsync<List<ItineraryResponse>>())!;
        openList.Should().Contain(i => i.Id == itineraryId);

        // 7. AC02: While participation is Open, operator submits proposal referring to itinerary segment
        using var openProposalMsg = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/itineraries/{itineraryId}/segments/{firstSegmentId}/proposals");
        openProposalMsg.Headers.Add("X-Operator-Id", operatorId);
        openProposalMsg.Content = JsonContent.Create(proposalRequest);
        var openProposalResponse = await _client.SendAsync(openProposalMsg);
        openProposalResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var savedProposal = (await openProposalResponse.Content.ReadFromJsonAsync<ExperienceProposalResponse>())!;
        savedProposal.ItineraryId.Should().Be(itineraryId);
        savedProposal.SegmentId.Should().Be(firstSegmentId);
        savedProposal.OperatorId.Should().Be(operatorId);
        savedProposal.Status.Should().Be("PendingApproval");
        savedProposal.Price.Should().Be(28.50m);

        // 7b. AC05: While Open, unauthorized editor cannot close participation or update with empty status (must return 403)
        using var unauthCloseMsg = new HttpRequestMessage(HttpMethod.Post, $"/api/itineraries/{itineraryId}/participation/close");
        unauthCloseMsg.Headers.Add("X-Editor-Id", otherEditorId);
        var unauthCloseResponse = await _client.SendAsync(unauthCloseMsg);
        unauthCloseResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        using var unauthPutMsg = new HttpRequestMessage(HttpMethod.Put, $"/api/itineraries/{itineraryId}/participation");
        unauthPutMsg.Headers.Add("X-Editor-Id", otherEditorId);
        unauthPutMsg.Content = JsonContent.Create(new UpdateParticipationStatusRequest(""));
        var unauthPutResponse = await _client.SendAsync(unauthPutMsg);
        unauthPutResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 8. AC03 & AC04: Authorized editor closes participation; itinerary stays Published, new proposals are rejected
        using var closeMsg = new HttpRequestMessage(HttpMethod.Post, $"/api/itineraries/{itineraryId}/participation/close");
        closeMsg.Headers.Add("X-Editor-Id", editorId);
        var closeResponse = await _client.SendAsync(closeMsg);
        closeResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var closedState = (await closeResponse.Content.ReadFromJsonAsync<ItineraryParticipationResponse>())!;
        closedState.ParticipationStatus.Should().Be("Closed");
        closedState.CanAcceptProposals.Should().BeFalse();
        closedState.ItineraryStatus.Should().Be("Published");

        // A combined status must leave participation closed and history unchanged.
        using var invalidStatus = new HttpRequestMessage(HttpMethod.Put, $"/api/itineraries/{itineraryId}/participation");
        invalidStatus.Headers.Add("X-Editor-Id", editorId);
        invalidStatus.Content = JsonContent.Create(new UpdateParticipationStatusRequest("Closed, Open"));
        var invalidResponse = await _client.SendAsync(invalidStatus);
        invalidResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var publicDetailResponse = await _client.GetAsync($"/api/itineraries/public-catalog/{itineraryId}");
        publicDetailResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        using var postCloseProposalMsg = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/itineraries/{itineraryId}/segments/{segments[1].Id}/proposals");
        postCloseProposalMsg.Headers.Add("X-Operator-Id", operatorId);
        postCloseProposalMsg.Content = JsonContent.Create(proposalRequest);
        var postCloseProposalResponse = await _client.SendAsync(postCloseProposalMsg);
        postCloseProposalResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await postCloseProposalResponse.Content.ReadAsStringAsync())
            .Should().Contain(ClosedParticipationState.ClosedProposalRejectionMessage);

        // 9. AC06: Reopen via PUT /participation and verify chronological audit trail of editor, date, and time
        using var putOpenMsg = new HttpRequestMessage(HttpMethod.Put, $"/api/itineraries/{itineraryId}/participation");
        putOpenMsg.Headers.Add("X-Editor-Id", editorId);
        putOpenMsg.Content = JsonContent.Create(new UpdateParticipationStatusRequest("Open"));
        var putOpenResponse = await _client.SendAsync(putOpenMsg);
        putOpenResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        using var historyMsg = new HttpRequestMessage(HttpMethod.Get, $"/api/itineraries/{itineraryId}/participation/history");
        historyMsg.Headers.Add("X-Editor-Id", editorId);
        var historyResponse = await _client.SendAsync(historyMsg);
        historyResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var history = (await historyResponse.Content.ReadFromJsonAsync<List<ParticipationHistoryEntryResponse>>())!;
        history.Should().HaveCount(3);

        history[0].EditorId.Should().Be(editorId);
        history[0].PreviousStatus.Should().Be("Closed");
        history[0].NewStatus.Should().Be("Open");
        history[0].ChangedAtUtc.Should().BeAfter(beforeTransitionsUtc);

        history[1].EditorId.Should().Be(editorId);
        history[1].PreviousStatus.Should().Be("Open");
        history[1].NewStatus.Should().Be("Closed");
        history[1].ChangedAtUtc.Should().BeOnOrAfter(history[0].ChangedAtUtc);

        history[2].EditorId.Should().Be(editorId);
        history[2].PreviousStatus.Should().Be("Closed");
        history[2].NewStatus.Should().Be("Open");
        history[2].ChangedAtUtc.Should().BeOnOrAfter(history[1].ChangedAtUtc);
    }

    private async Task<ItineraryStopResponse> AddStopAsync(
        Guid itineraryId,
        string editorId,
        string name,
        string description,
        double latitude,
        double longitude)
    {
        using var msg = new HttpRequestMessage(HttpMethod.Post, $"/api/itineraries/{itineraryId}/stops");
        msg.Headers.Add("X-Editor-Id", editorId);
        msg.Content = JsonContent.Create(new CreateItineraryStopRequest(name, description, latitude, longitude));
        var response = await _client.SendAsync(msg);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<ItineraryStopResponse>())!;
    }
}

