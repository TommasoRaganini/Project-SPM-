using System.Net;
using System.Net.Http.Json;
using Api.IntegrationTests.Fixtures;
using Application.DTOs.Requests;
using Application.DTOs.Responses;
using Application.Services;
using Domain.Entities;
using Domain.States;
using FluentAssertions;
using Infrastructure.Persistence;
using Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Api.IntegrationTests;

[Collection("IntegrationTests")]
public class ProposalCopyIntegrationTests
{
    private readonly HttpClient _client;
    private readonly DbContextOptions<ApplicationDbContext> _options =
        new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(CustomWebApplicationFactory.TestConnectionString).Options;

    public ProposalCopyIntegrationTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Operator-Id", "owner");
    }

    [Fact]
    public async Task AC02_OnlyOwnerCanPreviewUnpublishedProposalWithoutSubmitting()
    {
        var (original, target, _) = await SeedAsync();
        await using var db = new ApplicationDbContext(_options);
        var source = await db.ExperienceProposals.SingleAsync(p => p.Id == original.Id);
        source.TransitionTo(new WithdrawnProposalState());
        await db.SaveChangesAsync();

        var path = $"/api/itineraries/{original.ItineraryId}/proposals/{original.Id}/copy";
        var preview = (await _client.GetFromJsonAsync<SubmitExperienceProposalRequest>(path))!;
        preview.Title.Should().Be(original.Title);
        preview.Price.Should().Be(original.Price);
        preview.DurationMinutes.Should().Be(original.DurationMinutes);
        preview.TimeSlots.Should().HaveCount(2);

        _client.DefaultRequestHeaders.Remove("X-Operator-Id");
        (await _client.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        _client.DefaultRequestHeaders.Add("X-Operator-Id", "other");
        (await _client.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await db.ExperienceProposals.AnyAsync(p => p.ItineraryId == target.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task AC01_AC03_AC06_UneditedCopy_ShouldPersistIndependentScheduleAndSource()
    {
        var (original, target, path) = await SeedAsync();
        var response = await _client.PostAsJsonAsync(path, new { });
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var copy = (await response.Content.ReadFromJsonAsync<ExperienceProposalResponse>())!;
        copy.Id.Should().NotBe(original.Id);
        copy.SourceProposalId.Should().Be(original.Id);
        copy.ItineraryId.Should().Be(target.Id);
        copy.SegmentId.Should().Be(target.Segments.Single().Id);
        copy.OperatorId.Should().Be("owner");
        copy.Price.Should().Be(20m);
        copy.DurationMinutes.Should().Be(60);
        copy.TimeSlots.Should().HaveCount(2);
        copy.Status.Should().Be("PendingApproval");

        var update = await _client.PutAsJsonAsync(
            $"/api/itineraries/{target.Id}/proposals/{copy.Id}/price", new { pricingType = "Paid", price = 35 });
        update.StatusCode.Should().Be(HttpStatusCode.OK);

        await using var db = new ApplicationDbContext(_options);
        var proposals = db.ExperienceProposals.Include(p => p.TimeSlots);
        var saved = await proposals.SingleAsync(p => p.Id == copy.Id);
        var source = await proposals.SingleAsync(p => p.Id == original.Id);
        saved.SourceProposalId.Should().Be(source.Id);
        saved.CopiedAtUtc!.Value.Should().BeCloseTo(copy.CopiedAtUtc!.Value, TimeSpan.FromMilliseconds(1));
        saved.Price.Should().Be(35m);
        saved.Status.Should().Be(ProposalStatus.PendingApproval);
        source.Status.Should().Be(ProposalStatus.Approved);
        source.Price.Should().Be(20m);
        source.TimeSlots.Should().HaveCount(2);
        saved.TimeSlots.Should().BeEquivalentTo(source.TimeSlots, o => o.Excluding(s => s.Id).Excluding(s => s.ProposalId));
        saved.TimeSlots.Should().OnlyContain(s => s.ProposalId == copy.Id);
    }

    [Fact]
    public async Task AC02_OnlyExplicitEdits_ShouldReplaceOriginalValues()
    {
        var (_, _, path) = await SeedAsync();
        var response = await _client.PostAsJsonAsync(path, new { title = "Evening tour" });
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var edited = (await response.Content.ReadFromJsonAsync<ExperienceProposalResponse>())!;
        edited.Title.Should().Be("Evening tour");
        edited.Price.Should().Be(20m);
        edited.DurationMinutes.Should().Be(60);
        edited.TimeSlots.Should().HaveCount(2);

        var clear = await _client.PostAsJsonAsync(path, new
        {
            pricingType = "Free", durationMinutes = (int?)null, timeSlots = Array.Empty<object>()
        });
        clear.StatusCode.Should().Be(HttpStatusCode.Created);
        var cleared = (await clear.Content.ReadFromJsonAsync<ExperienceProposalResponse>())!;
        cleared.Title.Should().Be("Museum tour");
        cleared.Price.Should().Be(0m);
        cleared.DurationMinutes.Should().BeNull();
        cleared.TimeSlots.Should().BeEmpty();
    }

    [Fact]
    public async Task AC02_AC05_InvalidOrUnauthorizedCopies_ShouldPersistNothing()
    {
        var (_, target, path) = await SeedAsync();
        foreach (var invalid in new object[]
        {
            new { title = (string?)null }, new { price = (decimal?)null }, new { price = "invalid" },
            new { durationMinutes = 0 }, new { longitude = 181 }
        })
        {
            var response = await _client.PostAsJsonAsync(path, invalid);
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        _client.DefaultRequestHeaders.Remove("X-Operator-Id");
        var anonymous = await _client.PostAsJsonAsync(path, new { });
        anonymous.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        _client.DefaultRequestHeaders.Add("X-Operator-Id", "other");
        var other = await _client.PostAsJsonAsync(path, new { });
        other.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await using var db = new ApplicationDbContext(_options);
        (await db.ExperienceProposals.AnyAsync(p => p.ItineraryId == target.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task AC05_ClosureAfterLoading_ShouldPreventStaleCopy()
    {
        var (original, target, _) = await SeedAsync();
        await using var operatorDb = new ApplicationDbContext(_options);
        var repository = new ItineraryRepository(operatorDb);
        await repository.GetByIdAsync(target.Id);

        await using var editorDb = new ApplicationDbContext(_options);
        var current = await editorDb.Itineraries.SingleAsync(i => i.Id == target.Id);
        current.CloseParticipation("editor").IsSuccess.Should().BeTrue();
        await editorDb.SaveChangesAsync();

        var proposalRepository = new ExperienceProposalRepository(operatorDb);
        var packageRepository = new ExperiencePackageRepository(operatorDb);
        var service = new ExperienceProposalService(repository, proposalRepository, packageRepository);
        var result = await service.CopyProposalAsync(original.ItineraryId, original.Id,
            target.Id, target.Segments.Single().Id, new(), "owner");

        result.Errors.Should().Contain(ClosedParticipationState.ClosedProposalRejectionMessage);
        (await editorDb.ExperienceProposals.AnyAsync(p => p.ItineraryId == target.Id)).Should().BeFalse();
    }

    private async Task<(ExperienceProposal Original, Itinerary Target, string Path)> SeedAsync()
    {
        var source = CreateOpenItinerary("Source");
        var target = CreateOpenItinerary("Target");
        var slots = new[]
        {
            ExperienceTimeSlot.Create("Monday", new TimeOnly(9, 0), new TimeOnly(11, 0)).Value!,
            ExperienceTimeSlot.Create("Friday", new TimeOnly(15, 0), new TimeOnly(16, 0)).Value!
        };
        var original = ExperienceProposal.Create(source.Id, source.Segments.Single().Id, "owner",
            "Museum tour", "Guided visit", 43, 11, ExperiencePricingType.Paid, 20m, 60, timeSlots: slots).Value!;
        original.TransitionTo(new ApprovedProposalState());

        await using var db = new ApplicationDbContext(_options);
        db.Itineraries.AddRange(source, target);
        db.ExperienceProposals.Add(original);
        await db.SaveChangesAsync();
        var path = $"/api/itineraries/{source.Id}/proposals/{original.Id}/copy/{target.Id}/segments/{target.Segments.Single().Id}";
        return (original, target, path);
    }

    private static Itinerary CreateOpenItinerary(string title)
    {
        var itinerary = Itinerary.CreateDraft(title, "Nature", "Route", "Italy", "editor").Value!;
        itinerary.AddStop("First", "Start", 41, 12);
        itinerary.AddStop("Second", "End", 42, 13);
        itinerary.Publish();
        itinerary.OpenParticipation("editor");
        return itinerary;
    }
}
