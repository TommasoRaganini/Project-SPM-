using System.Net;
using System.Net.Http.Json;
using Api.IntegrationTests.Fixtures;
using Application.DTOs.Requests;
using Application.DTOs.Responses;
using Domain.Entities;
using Domain.States;
using FluentAssertions;
using Infrastructure.Persistence;
using Infrastructure.Repositories;
using Application.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Api.IntegrationTests;

[Collection("IntegrationTests")]
public class ExperienceProposalIntegrationTests
{
    private readonly HttpClient _client;
    private readonly DbContextOptions<ApplicationDbContext> _options =
        new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(CustomWebApplicationFactory.TestConnectionString).Options;

    public ExperienceProposalIntegrationTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Operator-Id", "operator-us07");
    }

    [Fact]
    public async Task US07_ApprovedSchedule_ShouldBePublicUntilPriceChanges()
    {
        var itinerary = await CreateOpenItineraryAsync();
        var segmentId = itinerary.Segments.Single().Id;
        var path = $"/api/itineraries/{itinerary.Id}/segments/{segmentId}/proposals";
        var detail = $"/api/itineraries/public-catalog/{itinerary.Id}";
        var request = new SubmitExperienceProposalRequest("Kayaking", "Guided trip", 41, 12, "Paid", 25m, 90,
            new[]
            {
                new ExperienceTimeSlotRequest("Monday", new TimeOnly(9, 0), new TimeOnly(12, 0)),
                new ExperienceTimeSlotRequest("Monday", new TimeOnly(14, 0), new TimeOnly(17, 0))
            });

        var response = await _client.PostAsJsonAsync(path, request);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = (await response.Content.ReadFromJsonAsync<ExperienceProposalResponse>())!;
        created.Status.Should().Be("PendingApproval");
        created.TimeSlots.Should().HaveCount(2);
        (await _client.GetFromJsonAsync<PublicItineraryDetailResponse>(detail))!.Experiences.Should().BeEmpty();

        // US14 owns the approval workflow. Seed its outcome to exercise AC09 and AC10.
        await using (var db = new ApplicationDbContext(_options))
        {
            var proposal = await db.ExperienceProposals.SingleAsync(p => p.Id == created.Id);
            proposal.TransitionTo(new ApprovedProposalState());
            await db.SaveChangesAsync();
        }

        var published = (await _client.GetFromJsonAsync<PublicItineraryDetailResponse>(detail))!;
        var experience = published.Experiences.Should().ContainSingle().Which;
        experience.SegmentId.Should().Be(segmentId);
        experience.Price.Should().Be(25m);
        experience.DurationMinutes.Should().Be(90);
        experience.TimeSlots.Should().Equal(created.TimeSlots);

        var pricePath = $"/api/itineraries/{itinerary.Id}/proposals/{created.Id}/price";
        var update = await _client.PutAsJsonAsync(pricePath, new UpdateProposalPriceRequest("Paid", 30m));
        update.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = (await update.Content.ReadFromJsonAsync<ExperienceProposalResponse>())!;
        updated.Status.Should().Be("PendingApproval");
        updated.TimeSlots.Should().Equal(created.TimeSlots);
        (await _client.GetFromJsonAsync<PublicItineraryDetailResponse>(detail))!.Experiences.Should().BeEmpty();

        await using var verify = new ApplicationDbContext(_options);
        var saved = await verify.ExperienceProposals.SingleAsync(p => p.Id == created.Id);
        saved.Price.Should().Be(30m);
        saved.Status.Should().Be(ProposalStatus.PendingApproval);
    }

    [Fact]
    public async Task AC04_AC05_AC07_InvalidFields_ShouldReturnBadRequestAndPersistNothing()
    {
        var itinerary = await CreateOpenItineraryAsync();
        var path = $"/api/itineraries/{itinerary.Id}/segments/{itinerary.Segments.Single().Id}/proposals";
        var request = new SubmitExperienceProposalRequest("Tour", "Museum visit", 41, 12, "Paid", 20m);
        var slot = new ExperienceTimeSlotRequest("Friday", new TimeOnly(10, 0), new TimeOnly(12, 0));

        foreach (var invalid in new object[]
        {
            request with { TimeSlots = new[] { slot, slot } },
            request with { TimeSlots = new[] { slot with { EndTime = null } } },
            request with { DurationMinutes = 0 },
            request with { PricingType = null },
            new { title = "Tour", description = "Museum", latitude = 41, longitude = 12 },
            new { pricingType = "Paid", price = "invalid" }
        })
        {
            var response = await _client.PostAsJsonAsync(path, invalid);
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await response.Content.ReadAsStringAsync()).Should().Contain("errors");
        }

        await using var db = new ApplicationDbContext(_options);
        (await db.ExperienceProposals.AnyAsync(p => p.ItineraryId == itinerary.Id)).Should().BeFalse();
    }

    [Theory]
    [InlineData("09:30", "10:00:00", "09:30:00", "10:00:00")]
    [InlineData("09:30:15", "10:00", "09:30:15", "10:00:00")]
    [InlineData("09:30:15.123456", "10:00:01", "09:30:15.123456", "10:00:01")]
    public async Task AC05_TimeSlots_ShouldAcceptOptionalSeconds(
        string startTime, string endTime, string expectedStart, string expectedEnd)
    {
        var itinerary = await CreateOpenItineraryAsync();
        var path = $"/api/itineraries/{itinerary.Id}/segments/{itinerary.Segments.Single().Id}/proposals";
        var response = await _client.PostAsJsonAsync(path, new
        {
            title = "Tour", description = "Museum visit", latitude = 41, longitude = 12, pricingType = "Free",
            timeSlots = new[] { new { day = "Monday", startTime, endTime } }
        });

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var proposal = (await response.Content.ReadFromJsonAsync<ExperienceProposalResponse>())!;
        var slot = proposal.TimeSlots.Single();
        slot.StartTime.Should().Be(TimeOnly.Parse(expectedStart));
        slot.EndTime.Should().Be(TimeOnly.Parse(expectedEnd));
    }

    [Theory]
    [InlineData("24:00")]
    [InlineData("09:60")]
    [InlineData("09:30:00.")]
    [InlineData("invalid")]
    public async Task AC05_InvalidTime_ShouldExplainAcceptedFormats(string startTime)
    {
        var itinerary = await CreateOpenItineraryAsync();
        var path = $"/api/itineraries/{itinerary.Id}/segments/{itinerary.Segments.Single().Id}/proposals";
        var response = await _client.PostAsJsonAsync(path, new
        {
            title = "Tour", description = "Museum visit", latitude = 41, longitude = 12, pricingType = "Free",
            timeSlots = new[] { new { day = "Monday", startTime, endTime = "11:00" } }
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("startTime").And.Contain("HH:mm or HH:mm:ss");
        await using var db = new ApplicationDbContext(_options);
        (await db.ExperienceProposals.AnyAsync(p => p.ItineraryId == itinerary.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task AC08_ClosureAfterLoading_ShouldPreventStaleSubmission()
    {
        var itinerary = await CreateOpenItineraryAsync();
        await using var operatorDb = new ApplicationDbContext(_options);
        var repository = new ItineraryRepository(operatorDb);
        await repository.GetByIdAsync(itinerary.Id);

        await using var editorDb = new ApplicationDbContext(_options);
        var current = await editorDb.Itineraries.SingleAsync(i => i.Id == itinerary.Id);
        current.CloseParticipation("editor").IsSuccess.Should().BeTrue();
        await editorDb.SaveChangesAsync();

        // The operator's context still tracks the itinerary as open.
        var proposalRepository = new ExperienceProposalRepository(operatorDb);
        var packageRepository = new ExperiencePackageRepository(operatorDb);
        var service = new ExperienceProposalService(repository, proposalRepository, packageRepository);
        var result = await service.SubmitProposalAsync(itinerary.Id, itinerary.Segments.Single().Id,
            new SubmitExperienceProposalRequest("Tour", "Museum visit", 41, 12, "Free"), "operator-us07");

        result.Errors.Should().Contain(ClosedParticipationState.ClosedProposalRejectionMessage);
        (await editorDb.ExperienceProposals.AnyAsync(p => p.ItineraryId == itinerary.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task AC03_AC10_ConcurrentPriceChanges_ShouldPreserveTheFirstCompleteUpdate()
    {
        var itinerary = await CreateOpenItineraryAsync();
        await using var first = new ApplicationDbContext(_options);
        var loaded = await new ItineraryRepository(first).GetByIdAsync(itinerary.Id);
        var proposal = ExperienceProposal.Create(loaded!.Id, itinerary.Segments.Single().Id, "operator-us07",
            "Tour", "Museum visit", 41, 12, ExperiencePricingType.Paid, 25m).Value!;
        proposal.TransitionTo(new ApprovedProposalState());
        first.ExperienceProposals.Add(proposal);
        await first.SaveChangesAsync();

        await using var second = new ApplicationDbContext(_options);
        var stale = await second.ExperienceProposals.SingleAsync(p => p.Id == proposal.Id);
        proposal.UpdatePrice(ExperiencePricingType.Free, null).IsSuccess.Should().BeTrue();
        stale.UpdatePrice(ExperiencePricingType.Paid, 30m).IsSuccess.Should().BeTrue();
        await first.SaveChangesAsync();
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());

        await first.Entry(proposal).ReloadAsync();
        proposal.PricingType.Should().Be(ExperiencePricingType.Free);
        proposal.Price.Should().Be(0m);
        proposal.Status.Should().Be(ProposalStatus.PendingApproval);
    }

    private async Task<Itinerary> CreateOpenItineraryAsync()
    {
        var itinerary = Itinerary.CreateDraft("Trail", "Nature", "Route", "Italy", "editor").Value!;
        itinerary.AddStop("First", "Start", 41, 12);
        itinerary.AddStop("Second", "End", 42, 13);
        itinerary.Publish();
        itinerary.OpenParticipation("editor");
        await using var db = new ApplicationDbContext(_options);
        db.Itineraries.Add(itinerary);
        await db.SaveChangesAsync();
        return itinerary;
    }
}
