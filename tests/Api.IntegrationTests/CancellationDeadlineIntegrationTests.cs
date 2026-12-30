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
using Npgsql;
using Xunit;

namespace Api.IntegrationTests;

[Collection("IntegrationTests")]
public class CancellationDeadlineIntegrationTests
{
    private readonly HttpClient _client;
    private readonly DbContextOptions<ApplicationDbContext> _options =
        new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(CustomWebApplicationFactory.TestConnectionString).Options;

    public CancellationDeadlineIntegrationTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Operator-Id", "owner");
    }

    [Fact]
    public async Task AC01_AC03_CreateUpdateAndClear_ShouldDistinguishZeroFromNoDeadline()
    {
        var (itinerary, original) = await SeedAsync();
        var path = $"/api/itineraries/{itinerary.Id}/segments/{original.SegmentId}/proposals";
        var legacy = await _client.PostAsJsonAsync(path, new
        {
            title = "Walk", description = "City walk", latitude = 43, longitude = 11, pricingType = "Free"
        });
        legacy.StatusCode.Should().Be(HttpStatusCode.Created);
        (await legacy.Content.ReadFromJsonAsync<ExperienceProposalResponse>())!.CancellationDeadlineHours.Should().BeNull();

        var response = await _client.PostAsJsonAsync(path,
            new SubmitExperienceProposalRequest("Tour", "Museum visit", 43, 11, "Free", CancellationDeadlineHours: 24));
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = (await response.Content.ReadFromJsonAsync<ExperienceProposalResponse>())!;
        created.CancellationDeadlineHours.Should().Be(24);

        foreach (var hours in new int?[] { 0, null, 48 })
        {
            var update = await _client.PutAsJsonAsync(DeadlinePath(itinerary.Id, created.Id),
                new UpdateCancellationDeadlineRequest(hours));
            update.StatusCode.Should().Be(HttpStatusCode.OK);
            var result = (await update.Content.ReadFromJsonAsync<ExperienceProposalResponse>())!;
            result.CancellationDeadlineHours.Should().Be(hours);
            result.Status.Should().Be("PendingApproval");

            await using var db = new ApplicationDbContext(_options);
            var saved = await db.ExperienceProposals.SingleAsync(p => p.Id == created.Id);
            saved.CancellationDeadlineHours.Should().Be(hours);
        }
    }

    [Fact]
    public async Task AC02_InvalidValues_ShouldNotCreateOrChangeProposals()
    {
        var (itinerary, original) = await SeedAsync();
        var createPath = $"/api/itineraries/{itinerary.Id}/segments/{original.SegmentId}/proposals";
        var updatePath = DeadlinePath(itinerary.Id, original.Id);
        foreach (var value in new object[] { -1, 1.5, "invalid", "12", true, 2147483648L })
        {
            var create = await _client.PostAsJsonAsync(createPath, new
            {
                title = "Tour", description = "Museum visit", latitude = 43, longitude = 11,
                pricingType = "Free", cancellationDeadlineHours = value
            });
            create.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var update = await _client.PutAsJsonAsync(updatePath, new { cancellationDeadlineHours = value });
            update.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        var missing = await _client.PutAsJsonAsync(updatePath, new { });
        missing.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await using var db = new ApplicationDbContext(_options);
        var saved = await db.ExperienceProposals.SingleAsync(p => p.ItineraryId == itinerary.Id);
        saved.CancellationDeadlineHours.Should().Be(24);
        saved.Status.Should().Be(ProposalStatus.Approved);
    }

    [Fact]
    public async Task AC04_AC05_AC06_CatalogAndSummary_ShouldShowChangesWithoutAffectingSelectionOrCost()
    {
        var (itinerary, proposal) = await SeedAsync(withPackage: true);
        await using var db = new ApplicationDbContext(_options);
        var package = await db.ExperiencePackages.SingleAsync(p => p.ItineraryId == itinerary.Id);
        var detailPath = $"/api/itineraries/public-catalog/{itinerary.Id}";
        var summaryPath = $"{detailPath}/personalization/summary";

        foreach (var hours in new int?[] { 12, 0, null })
        {
            var response = await _client.PutAsJsonAsync(DeadlinePath(itinerary.Id, proposal.Id),
                new UpdateCancellationDeadlineRequest(hours));
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var updated = (await response.Content.ReadFromJsonAsync<ExperienceProposalResponse>())!;
            updated.Status.Should().Be("Approved");
            updated.Price.Should().Be(20m);

            var detail = (await _client.GetFromJsonAsync<PublicItineraryDetailResponse>(detailPath))!;
            detail.Experiences.Single(p => p.Id == proposal.Id).CancellationDeadlineHours.Should().Be(hours);
            detail.Packages.Single().IncludedExperiences.Single(p => p.Id == proposal.Id)
                .CancellationDeadlineHours.Should().Be(hours);

            var ownerPackage = (await _client.GetFromJsonAsync<ExperiencePackageResponse>(
                $"/api/itineraries/{itinerary.Id}/packages/{package.Id}"))!;
            ownerPackage.IncludedExperiences.Single(i => i.ProposalId == proposal.Id)
                .CancellationDeadlineHours.Should().Be(hours);

            var single = await GetSummaryAsync(summaryPath, new(new[] { proposal.Id }));
            single.SelectedExperiences.Single().CancellationDeadlineHours.Should().Be(hours);
            single.TotalCostPerPerson.Should().Be(20m);

            var combined = await GetSummaryAsync(summaryPath,
                new(SelectedPackages: new[] { new SelectedPackageItemRequest(package.Id, 1) }));
            combined.SelectedPackages.Single().IncludedExperiences.Single(p => p.Id == proposal.Id)
                .CancellationDeadlineHours.Should().Be(hours);
            combined.TotalCostPerPerson.Should().Be(35m);
            combined.UnavailablePackages.Should().BeEmpty();
        }

        var empty = await GetSummaryAsync(summaryPath, new());
        empty.SelectedPackages.Should().BeEmpty();
        empty.TotalCostPerPerson.Should().Be(0);
    }

    [Fact]
    public async Task AC07_OnlyOwnerCanChangeOrRemoveTheDeadline()
    {
        var (itinerary, proposal) = await SeedAsync();
        var path = DeadlinePath(itinerary.Id, proposal.Id);
        var missing = await _client.PutAsJsonAsync(DeadlinePath(itinerary.Id, Guid.NewGuid()), new UpdateCancellationDeadlineRequest(4));
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var missingItinerary = await _client.PutAsJsonAsync(DeadlinePath(Guid.NewGuid(), proposal.Id), new UpdateCancellationDeadlineRequest(4));
        missingItinerary.StatusCode.Should().Be(HttpStatusCode.NotFound);

        _client.DefaultRequestHeaders.Remove("X-Operator-Id");
        var anonymous = await _client.PutAsJsonAsync(path, new UpdateCancellationDeadlineRequest(4));
        anonymous.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var anonymousMalformed = await _client.PutAsJsonAsync(path, new { });
        anonymousMalformed.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        _client.DefaultRequestHeaders.Add("X-Operator-Id", "other");
        var other = await _client.PutAsJsonAsync(path, new UpdateCancellationDeadlineRequest(null));
        other.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await using var db = new ApplicationDbContext(_options);
        (await db.ExperienceProposals.SingleAsync(p => p.Id == proposal.Id)).CancellationDeadlineHours.Should().Be(24);
    }

    [Fact]
    public async Task AC01_AC03_Copy_ShouldInheritOrExplicitlyClearDeadline()
    {
        var (itinerary, proposal) = await SeedAsync();
        var segment = itinerary.Segments.Single(s => s.Id != proposal.SegmentId);
        var path = $"/api/itineraries/{itinerary.Id}/proposals/{proposal.Id}/copy/{itinerary.Id}/segments/{segment.Id}";
        var copy = await _client.PostAsJsonAsync(path, new { });
        copy.StatusCode.Should().Be(HttpStatusCode.Created);
        (await copy.Content.ReadFromJsonAsync<ExperienceProposalResponse>())!.CancellationDeadlineHours.Should().Be(24);

        var cleared = await _client.PostAsJsonAsync(path, new { cancellationDeadlineHours = (int?)null });
        cleared.StatusCode.Should().Be(HttpStatusCode.Created);
        (await cleared.Content.ReadFromJsonAsync<ExperienceProposalResponse>())!.CancellationDeadlineHours.Should().BeNull();

        var overridden = await _client.PostAsJsonAsync(path, new { cancellationDeadlineHours = 6 });
        overridden.StatusCode.Should().Be(HttpStatusCode.Created);
        (await overridden.Content.ReadFromJsonAsync<ExperienceProposalResponse>())!.CancellationDeadlineHours.Should().Be(6);

        foreach (var invalid in new object[] { -1, 1.5, "12" })
        {
            var rejected = await _client.PostAsJsonAsync(path, new { cancellationDeadlineHours = invalid });
            rejected.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }
    }

    [Fact]
    public async Task AC04_WithdrawnProposal_ShouldRejectDeadlineChanges()
    {
        var (itinerary, proposal) = await SeedAsync();
        var withdraw = await _client.PostAsync($"/api/itineraries/{itinerary.Id}/proposals/{proposal.Id}/withdraw", null);
        withdraw.StatusCode.Should().Be(HttpStatusCode.OK);

        var update = await _client.PutAsJsonAsync(DeadlinePath(itinerary.Id, proposal.Id),
            new UpdateCancellationDeadlineRequest(12));
        update.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        await using var db = new ApplicationDbContext(_options);
        var saved = await db.ExperienceProposals.SingleAsync(p => p.Id == proposal.Id);
        saved.CancellationDeadlineHours.Should().Be(24);
        saved.Status.Should().Be(ProposalStatus.Withdrawn);
    }

    [Fact]
    public async Task AC02_Database_ShouldRejectNegativeHours()
    {
        var (_, proposal) = await SeedAsync();
        await using var db = new ApplicationDbContext(_options);
        var ex = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE experience_proposals SET "CancellationDeadlineHours" = -1 WHERE "Id" = {proposal.Id}"""));
        ex.SqlState.Should().Be(PostgresErrorCodes.CheckViolation);
    }

    [Fact]
    public async Task AC04_ConcurrentDeadlineUpdates_ShouldPreserveTheFirstChange()
    {
        var (itinerary, proposal) = await SeedAsync();
        await using var db = new ApplicationDbContext(_options);
        var stale = await db.ExperienceProposals.SingleAsync(p => p.Id == proposal.Id);
        var update = await _client.PutAsJsonAsync(DeadlinePath(itinerary.Id, proposal.Id),
            new UpdateCancellationDeadlineRequest(36));
        update.StatusCode.Should().Be(HttpStatusCode.OK);

        stale.UpdateCancellationDeadline(null).IsSuccess.Should().BeTrue();
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db.SaveChangesAsync());
        await db.Entry(stale).ReloadAsync();
        stale.CancellationDeadlineHours.Should().Be(36);
        stale.Status.Should().Be(ProposalStatus.Approved);
    }

    private static string DeadlinePath(Guid itineraryId, Guid proposalId) =>
        $"/api/itineraries/{itineraryId}/proposals/{proposalId}/cancellation-deadline";

    private async Task<TouristPersonalizationSummaryResponse> GetSummaryAsync(
        string path, EvaluatePersonalizationSummaryRequest request)
    {
        var response = await _client.PostAsJsonAsync(path, request);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<TouristPersonalizationSummaryResponse>())!;
    }

    private async Task<(Itinerary, ExperienceProposal)> SeedAsync(bool withPackage = false)
    {
        var itinerary = Itinerary.CreateDraft("Trail", "Nature", "Route", "Italy", "editor").Value!;
        itinerary.AddStop("First", "Start", 41, 12);
        itinerary.AddStop("Second", "Middle", 42, 13);
        itinerary.AddStop("Third", "End", 43, 14);
        itinerary.Publish();
        itinerary.OpenParticipation("editor");
        var segment = itinerary.Segments.First();
        var proposal = ExperienceProposal.Create(itinerary.Id, segment.Id, "owner", "Tour", "Museum visit", 43, 11,
            ExperiencePricingType.Paid, 20m, cancellationDeadlineHours: 24).Value!;
        proposal.Approve();

        await using var db = new ApplicationDbContext(_options);
        db.Itineraries.Add(itinerary);
        db.ExperienceProposals.Add(proposal);
        if (withPackage)
        {
            var second = ExperienceProposal.Create(itinerary.Id, segment.Id, "owner", "Lunch", "Local cuisine",
                43, 11, ExperiencePricingType.Paid, 25m).Value!;
            second.Approve();
            var package = ExperiencePackage.Create(itinerary.Id, segment.Id, "owner", "Tour and lunch", 35m,
                new[] { proposal, second }).Value!;
            package.CurrentVersion.Approve("editor");
            db.ExperienceProposals.Add(second);
            db.ExperiencePackages.Add(package);
        }

        await db.SaveChangesAsync();
        return (itinerary, proposal);
    }
}
