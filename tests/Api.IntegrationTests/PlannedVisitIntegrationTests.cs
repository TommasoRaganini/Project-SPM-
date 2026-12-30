using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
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
public class PlannedVisitIntegrationTests
{
    private readonly HttpClient _client;
    private static readonly DateTimeOffset Start = new(
        DateTime.UtcNow.Date.AddDays(10).AddHours(9), TimeSpan.Zero);

    public PlannedVisitIntegrationTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task AC01_AC02_AC04_Summary_ShouldRespectLocalSlotsAndPreserveOffset()
    {
        var (path, tour, _, _) = await SeedAsync();
        var local = new DateTimeOffset(Start.DateTime, TimeSpan.FromHours(2));
        var result = await SummaryAsync(path, new(new[] { tour },
            PlannedVisits: new[] { new PlannedVisitRequest(tour, local) }));
        var visit = result.SelectedExperiences.Single();
        visit.PlannedDateTime!.Value.EqualsExact(local).Should().BeTrue();
        visit.CancellationExpiry!.Value.EqualsExact(local.AddHours(-24)).Should().BeTrue();
        visit.CancellationStatus.Should().Be("Cancellation still possible");
        result.TotalCostPerPerson.Should().Be(20m);

        foreach (var date in new[] { local.AddDays(1), local.AddHours(1), local.AddMinutes(-1), local.AddDays(-14) })
        {
            var response = await _client.PostAsJsonAsync(path, new EvaluatePersonalizationSummaryRequest(
                new[] { tour }, PlannedVisits: new[] { new PlannedVisitRequest(tour, date) }));
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }
    }

    [Fact]
    public async Task AC01_InvalidDatesAndMissingOffsets_ShouldReturnBadRequest()
    {
        var (path, tour, _, _) = await SeedAsync();
        foreach (var date in new object?[] { null, 123, "invalid", "2099-02-30T12:00:00Z", "2030-06-15Z",
                     Start.ToString("yyyy-MM-dd"), Start.ToString("yyyy-MM-ddTHH:mm:ss") })
        {
            var response = await _client.PostAsJsonAsync(path, new
            {
                selectedExperienceIds = new[] { tour },
                plannedVisits = new[] { new { experienceId = tour, plannedDateTime = date } }
            });
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        var missingExperienceId = await _client.PostAsJsonAsync(path, new
        {
            selectedExperienceIds = new[] { tour },
            plannedVisits = new[] { new { plannedDateTime = Start.ToString("O") } }
        });
        missingExperienceId.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var missingPlannedDateTime = await _client.PostAsJsonAsync(path, new
        {
            selectedExperienceIds = new[] { tour },
            plannedVisits = new[] { new { experienceId = tour } }
        });
        missingPlannedDateTime.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var lowercaseUtc = await _client.PostAsJsonAsync(path, new
        {
            selectedExperienceIds = new[] { tour },
            plannedVisits = new[] { new { experienceId = tour, plannedDateTime = Start.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss") + "z" } }
        });
        lowercaseUtc.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task AC02_AC04_Package_ShouldEvaluateEachIncludedExperienceIndependently()
    {
        var (path, tour, lunch, package) = await SeedAsync();
        var result = await SummaryAsync(path, new(
            SelectedPackages: new[] { new SelectedPackageItemRequest(package, 1) },
            PlannedVisits: new[] { new PlannedVisitRequest(tour, Start), new PlannedVisitRequest(lunch, Start.AddHours(4)) }));
        var items = result.SelectedPackages.Single().IncludedExperiences;
        items.Single(i => i.Id == tour).CancellationExpiry.Should().Be(Start.AddDays(-1));
        var unlimited = items.Single(i => i.Id == lunch);
        unlimited.PlannedDateTime.Should().Be(Start.AddHours(4));
        unlimited.CancellationExpiry.Should().BeNull();
        unlimited.CancellationStatus.Should().Be("Cancellation still possible");
        result.TotalCostPerPerson.Should().Be(35m);
    }

    [Fact]
    public async Task AC03_AC05_ExpiredVisit_ShouldAllowDeselectionWithWarning()
    {
        var (path, tour, _, _) = await SeedAsync(24 * 20);
        var visits = new[] { new PlannedVisitRequest(tour, Start) };
        var selected = await SummaryAsync(path, new(new[] { tour }, PlannedVisits: visits));
        selected.SelectedExperiences.Single().CancellationStatus.Should().Be("Cancellation deadline expired");

        var removed = await SummaryAsync(path, new(DeselectedVisits: visits));
        removed.SelectedExperiences.Should().BeEmpty();
        removed.TotalCostPerPerson.Should().Be(0);
        removed.CancellationWarnings.Should().ContainSingle(w => w.ExperienceId == tour &&
            w.Message == "Cancellation deadline expired");
        (await SummaryAsync(path, new())).CancellationWarnings.Should().BeEmpty();
    }

    [Fact]
    public async Task AC06_AC07_Visits_ShouldBeRecalculatedAndNeverAppearInCatalogOrLaterRequests()
    {
        var (path, tour, _, _) = await SeedAsync();
        foreach (var date in new[] { Start, Start.AddDays(7) })
        {
            var result = await SummaryAsync(path, new(new[] { tour },
                PlannedVisits: new[] { new PlannedVisitRequest(tour, date) }));
            result.SelectedExperiences.Single().CancellationExpiry.Should().Be(date.AddHours(-24));
        }

        var unplanned = (await SummaryAsync(path, new(new[] { tour }))).SelectedExperiences.Single();
        unplanned.PlannedDateTime.Should().BeNull();
        unplanned.CancellationExpiry.Should().BeNull();
        unplanned.CancellationStatus.Should().BeNull();

        var catalog = await _client.GetFromJsonAsync<JsonElement>(path.Split("/personalization")[0]);
        catalog.GetProperty("experiences").GetArrayLength().Should().Be(2);
        catalog.GetRawText().Should().NotContain("plannedDateTime").And.NotContain("cancellationExpiry");
    }

    [Fact]
    public async Task AC04_AC05_Withdrawal_ShouldReportUnavailablePackageAndAllowRemovalWithWarning()
    {
        var (path, tour, lunch, package) = await SeedAsync(24 * 20);
        var visits = new[] { new PlannedVisitRequest(tour, Start), new PlannedVisitRequest(lunch, Start) };
        var request = new EvaluatePersonalizationSummaryRequest(
            SelectedPackages: new[] { new SelectedPackageItemRequest(package, 1) }, PlannedVisits: visits);
        (await SummaryAsync(path, request)).SelectedPackages.Should().ContainSingle();

        var itineraryId = path.Split("/personalization")[0].Split('/').Last();
        using var withdrawal = new HttpRequestMessage(HttpMethod.Post,
            $"/api/itineraries/{itineraryId}/proposals/{tour}/withdraw");
        withdrawal.Headers.Add("X-Operator-Id", "owner");
        var response = await _client.SendAsync(withdrawal);
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var unavailable = await SummaryAsync(path, request);
        unavailable.UnavailablePackages.Should().ContainSingle(p => p.PackageId == package);
        unavailable.SelectedPackages.Should().BeEmpty();
        unavailable.TotalCostPerPerson.Should().Be(0);

        var removed = await SummaryAsync(path, new(DeselectedVisits: visits));
        removed.CancellationWarnings.Should().ContainSingle(w => w.ExperienceId == tour);
        removed.TotalCostPerPerson.Should().Be(0);
        var reselect = await _client.PostAsJsonAsync(path, new { selectedExperienceIds = new[] { tour } });
        reselect.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private async Task<TouristPersonalizationSummaryResponse> SummaryAsync(
        string path, EvaluatePersonalizationSummaryRequest request)
    {
        var response = await _client.PostAsJsonAsync(path, request);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<TouristPersonalizationSummaryResponse>())!;
    }

    private static async Task<(string Path, Guid Tour, Guid Lunch, Guid Package)> SeedAsync(int deadline = 24)
    {
        var itinerary = Itinerary.CreateDraft("Trail", "Nature", "Route", "Italy", "editor").Value!;
        itinerary.AddStop("First", "Start", 41, 12);
        itinerary.AddStop("Second", "End", 42, 13);
        itinerary.Publish();
        itinerary.OpenParticipation("editor");
        var segment = itinerary.Segments.Single();
        var slot = ExperienceTimeSlot.Create(Start.DayOfWeek.ToString(), new TimeOnly(9, 0), new TimeOnly(10, 0)).Value!;
        var tour = ExperienceProposal.Create(itinerary.Id, segment.Id, "owner", "Tour", "Museum visit", 43, 11,
            ExperiencePricingType.Paid, 20m, timeSlots: new[] { slot }, cancellationDeadlineHours: deadline).Value!;
        var lunch = ExperienceProposal.Create(itinerary.Id, segment.Id, "owner", "Lunch", "Local cuisine",
            43, 11, ExperiencePricingType.Paid, 25m).Value!;
        tour.Approve();
        lunch.Approve();
        var package = ExperiencePackage.Create(itinerary.Id, segment.Id, "owner", "Combo", 35m, new[] { tour, lunch }).Value!;
        package.CurrentVersion.Approve("editor");

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(CustomWebApplicationFactory.TestConnectionString).Options;
        await using var db = new ApplicationDbContext(options);
        db.Itineraries.Add(itinerary);
        db.ExperienceProposals.AddRange(tour, lunch);
        db.ExperiencePackages.Add(package);
        await db.SaveChangesAsync();
        return ($"/api/itineraries/public-catalog/{itinerary.Id}/personalization/summary", tour.Id, lunch.Id, package.Id);
    }
}
