using System.Net;
using System.Net.Http.Json;
using Api.IntegrationTests.Fixtures;
using Application.DTOs.Requests;
using Application.DTOs.Responses;
using Application.Interfaces;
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
public class ExperiencePackageIntegrationTests
{
    private readonly HttpClient _client;
    private readonly DbContextOptions<ApplicationDbContext> _options =
        new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(CustomWebApplicationFactory.TestConnectionString).Options;

    public ExperiencePackageIntegrationTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Operator-Id", "operator-us09");
    }

    [Fact]
    public async Task US09_FullLifecycle_PublicVisibilityAndPriceChangeInvalidation()
    {
        var (itinerary, seg1, p1, p2, p3) = await SeedOpenItineraryWithApprovedProposalsAsync();
        var createPath = $"/api/itineraries/{itinerary.Id}/segments/{seg1.Id}/packages";
        var detailPath = $"/api/itineraries/public-catalog/{itinerary.Id}";

        // AC01-AC03: Create package in PendingApproval (not yet visible in public catalog)
        var createResponse = await _client.PostAsJsonAsync(createPath,
            new CreateExperiencePackageRequest("Tuscany Gourmet", 40m, new[] { p1.Id, p2.Id }));
        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = (await createResponse.Content.ReadFromJsonAsync<ExperiencePackageResponse>())!;
        created.Status.Should().Be("PendingApproval");
        created.Price.Should().Be(40m);
        created.IncludedExperiencesSumPrice.Should().Be(50m);
        created.IsSelectableByTourist.Should().BeFalse();
        created.Versions.Should().ContainSingle();

        (await _client.GetFromJsonAsync<PublicItineraryDetailResponse>(detailPath))!.Packages.Should().BeEmpty();

        // AC07: Update in place while PendingApproval
        var packagePath = $"/api/itineraries/{itinerary.Id}/packages/{created.Id}";
        var updateResponse = await _client.PutAsJsonAsync(packagePath,
            new UpdateExperiencePackageRequest("Tuscany Premium", 55m, new[] { p1.Id, p3.Id }));
        updateResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = (await updateResponse.Content.ReadFromJsonAsync<ExperiencePackageResponse>())!;
        updated.Name.Should().Be("Tuscany Premium");
        updated.Price.Should().Be(55m);
        updated.IncludedExperiencesSumPrice.Should().Be(60m);
        updated.IncludedExperiences.Select(i => i.ProposalId).Should().BeEquivalentTo(new[] { p1.Id, p3.Id });

        // US19 owns approval. Seed approval to verify public exposure (AC04, AC05) and AC06.
        await using (var db = new ApplicationDbContext(_options))
        {
            var version = await db.ExperiencePackageVersions.SingleAsync(v => v.PackageId == created.Id);
            version.Approve("editor-us09");
            await db.SaveChangesAsync();
        }

        var publicDetail = (await _client.GetFromJsonAsync<PublicItineraryDetailResponse>(detailPath))!;
        var publicPackage = publicDetail.Packages.Should().ContainSingle().Which;
        publicPackage.Id.Should().Be(created.Id);
        publicPackage.Name.Should().Be("Tuscany Premium");
        publicPackage.Price.Should().Be(55m);
        publicPackage.IncludedExperiencesSumPrice.Should().Be(60m);
        publicPackage.IncludedExperiences.Should().HaveCount(2);

        // AC06: Changing an included proposal's price returns it to PendingApproval -> package flagged RequiresUpdate and unavailable
        var priceResponse = await _client.PutAsJsonAsync(
            $"/api/itineraries/{itinerary.Id}/proposals/{p1.Id}/price",
            new UpdateProposalPriceRequest("Paid", 22m));
        priceResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        (await _client.GetFromJsonAsync<PublicItineraryDetailResponse>(detailPath))!.Packages.Should().BeEmpty();
        var afterInvalidation = (await _client.GetFromJsonAsync<ExperiencePackageResponse>(packagePath))!;
        afterInvalidation.RequiresUpdate.Should().BeTrue();
        afterInvalidation.IsSelectableByTourist.Should().BeFalse();
        afterInvalidation.UnavailableReason.Should().Contain("must be updated");

        // AC06 ("until it is updated"): Even if p1 is re-approved at a compatible price (22 + 40 = 62 > 55),
        // the package remains non-selectable until the package itself is updated.
        await using (var db = new ApplicationDbContext(_options))
        {
            var proposal = await db.ExperienceProposals.SingleAsync(p => p.Id == p1.Id);
            proposal.TransitionTo(new ApprovedProposalState());
            await db.SaveChangesAsync();
        }

        (await _client.GetFromJsonAsync<PublicItineraryDetailResponse>(detailPath))!.Packages.Should().BeEmpty();
        var afterReapproval = (await _client.GetFromJsonAsync<ExperiencePackageResponse>(packagePath))!;
        afterReapproval.RequiresUpdate.Should().BeTrue();
        afterReapproval.IsSelectableByTourist.Should().BeFalse();

        // AC07: Soft-delete works even when participation is Closed and preserves DB rows
        await using (var db = new ApplicationDbContext(_options))
        {
            var current = await db.Itineraries.SingleAsync(i => i.Id == itinerary.Id);
            current.CloseParticipation("editor-us09");
            await db.SaveChangesAsync();
        }

        var deleteResponse = await _client.DeleteAsync(packagePath);
        deleteResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var deleted = (await deleteResponse.Content.ReadFromJsonAsync<ExperiencePackageResponse>())!;
        deleted.IsWithdrawn.Should().BeTrue();
        deleted.Status.Should().Be("Withdrawn");

        await using var verify = new ApplicationDbContext(_options);
        var saved = await verify.ExperiencePackages.Include(p => p.Versions).SingleAsync(p => p.Id == created.Id);
        saved.IsWithdrawn.Should().BeTrue();
        saved.Versions.Should().ContainSingle().Which.Status.Should().Be(PackageVersionStatus.Withdrawn);
    }

    [Fact]
    public async Task AC02_AC07_InvalidRequestsAndUnauthorizedOperator_ShouldPersistNothing()
    {
        var (itinerary, seg1, p1, p2, _) = await SeedOpenItineraryWithApprovedProposalsAsync();
        var createPath = $"/api/itineraries/{itinerary.Id}/segments/{seg1.Id}/packages";

        // Price equal to sum -> 400 with max allowed price
        var badPrice = await _client.PostAsJsonAsync(createPath,
            new CreateExperiencePackageRequest("No Discount", 50m, new[] { p1.Id, p2.Id }));
        badPrice.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await badPrice.Content.ReadAsStringAsync()).Should().Contain("49.99");

        // Other operator tries to bundle operator-us09's proposals -> 403
        using var otherClient = new HttpClient { BaseAddress = _client.BaseAddress };
        var createRequest = new HttpRequestMessage(HttpMethod.Post, createPath)
        {
            Content = JsonContent.Create(new CreateExperiencePackageRequest("Steal", 30m, new[] { p1.Id, p2.Id }))
        };
        createRequest.Headers.Add("X-Operator-Id", "other-operator");
        var forbidden = await _client.SendAsync(createRequest);
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await using var db = new ApplicationDbContext(_options);
        (await db.ExperiencePackages.AnyAsync(p => p.ItineraryId == itinerary.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task AC02_InvalidPrices_ShouldReportMaximumOnCreateAndUpdate()
    {
        var (itinerary, segment, p1, p2, p3) = await SeedOpenItineraryWithApprovedProposalsAsync();
        var path = $"/api/itineraries/{itinerary.Id}/segments/{segment.Id}/packages";
        var ids = new[] { p1.Id, p2.Id };

        foreach (var price in new object?[] { null, -1, 0, 12.345m, "invalid", 50, 100 })
        {
            var response = await _client.PostAsJsonAsync(path, new { name = "Pair", price, experienceProposalIds = ids });
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await response.Content.ReadAsStringAsync()).Should().Contain("49.99");
        }

        var created = await _client.PostAsJsonAsync(path, new CreateExperiencePackageRequest("Pair", 49.99m, ids));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var package = (await created.Content.ReadFromJsonAsync<ExperiencePackageResponse>())!;
        var update = await _client.PutAsJsonAsync($"/api/itineraries/{itinerary.Id}/packages/{package.Id}",
            new { name = "Updated", price = "invalid", experienceProposalIds = new[] { p1.Id, p3.Id } });
        update.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await update.Content.ReadAsStringAsync()).Should().Contain("59.99");

        await using var verify = new ApplicationDbContext(_options);
        var saved = await verify.ExperiencePackages.SingleAsync(p => p.ItineraryId == itinerary.Id);
        var version = await verify.ExperiencePackageVersions.SingleAsync(v => v.PackageId == saved.Id);
        version.Price.Should().Be(49.99m);
        version.Name.Should().Be("Pair");
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task AC03_AC07_ItemOnlyEditAndApproval_ShouldRejectTheStaleWrite(bool approveFirst, bool removeOnly)
    {
        var (itinerary, segment, p1, p2, p3) = await SeedOpenItineraryWithApprovedProposalsAsync();
        var originalIds = removeOnly ? new[] { p1.Id, p2.Id, p3.Id } : new[] { p1.Id, p2.Id };
        var response = await _client.PostAsJsonAsync($"/api/itineraries/{itinerary.Id}/segments/{segment.Id}/packages",
            new CreateExperiencePackageRequest("Pair", 40m, originalIds));
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var package = (await response.Content.ReadFromJsonAsync<ExperiencePackageResponse>())!;

        await using var editorDb = new ApplicationDbContext(_options);
        var version = await editorDb.ExperiencePackageVersions.SingleAsync(v => v.PackageId == package.Id);
        version.Approve("editor-us09").IsSuccess.Should().BeTrue();

        await using var operatorDb = new ApplicationDbContext(_options);
        var packageRepo = new ExperiencePackageRepository(operatorDb);
        var loaded = (await packageRepo.GetByIdAsync(itinerary.Id, package.Id))!;
        var ids = new[] { p1.Id, p3.Id };
        var proposals = await new ExperienceProposalRepository(operatorDb).GetByItineraryAsync(itinerary.Id);
        var resolved = ExperiencePackage.ResolveProposalsForPackage(ids, proposals, itinerary.Id, segment.Id, "operator-us09");
        resolved.IsSuccess.Should().BeTrue();
        loaded.UpdatePendingVersion("Pair", 40m, resolved.Value!).IsSuccess.Should().BeTrue();

        Task<PackageSaveOutcome> SaveEditAsync() =>
            packageRepo.TrySaveAsync(itinerary.Id, segment.Id, "operator-us09", ids, 40m);

        if (approveFirst)
        {
            await editorDb.SaveChangesAsync();
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => SaveEditAsync());
        }
        else
        {
            (await SaveEditAsync()).Should().Be(PackageSaveOutcome.Saved);
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => editorDb.SaveChangesAsync());
        }

        await using var verify = new ApplicationDbContext(_options);
        var saved = await verify.ExperiencePackageVersions.Include(v => v.Items).SingleAsync(v => v.PackageId == package.Id);
        saved.Status.Should().Be(approveFirst ? PackageVersionStatus.Approved : PackageVersionStatus.PendingApproval);
        saved.Items.Select(i => i.ProposalId).Should().BeEquivalentTo(approveFirst ? originalIds : ids);
    }

    [Fact]
    public async Task Concurrency_StalePackageCreation_ShouldBeRejectedWhenProposalChanges()
    {
        var (itinerary, seg1, p1, p2, _) = await SeedOpenItineraryWithApprovedProposalsAsync();

        await using var operatorDb = new ApplicationDbContext(_options);
        var repo = new ItineraryRepository(operatorDb);
        var proposalRepo = new ExperienceProposalRepository(operatorDb);
        var packageRepo = new ExperiencePackageRepository(operatorDb);
        await repo.GetByIdAsync(itinerary.Id);
        await proposalRepo.GetByItineraryAsync(itinerary.Id);

        // Concurrent price change on an included proposal returns it to PendingApproval
        await using (var otherDb = new ApplicationDbContext(_options))
        {
            var prop = await otherDb.ExperienceProposals.SingleAsync(p => p.Id == p1.Id);
            prop.UpdatePrice(ExperiencePricingType.Paid, 25m).IsSuccess.Should().BeTrue();
            await otherDb.SaveChangesAsync();
        }

        var service = new ExperiencePackageService(repo, proposalRepo, packageRepo);
        var result = await service.CreatePackageAsync(
            itinerary.Id, seg1.Id,
            new CreateExperiencePackageRequest("Stale Combo", 40m, new[] { p1.Id, p2.Id }),
            "operator-us09");

        result.IsFailure.Should().BeTrue();
        result.Errors.Should().Contain(e => e.Contains("changed status or price"));

        await using var verify = new ApplicationDbContext(_options);
        (await verify.ExperiencePackages.AnyAsync(p => p.ItineraryId == itinerary.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task US10Foundation_DatabaseShouldRejectSecondPendingVersionForSamePackage()
    {
        var (itinerary, seg1, p1, p2, _) = await SeedOpenItineraryWithApprovedProposalsAsync();
        var packagePath = $"/api/itineraries/{itinerary.Id}/segments/{seg1.Id}/packages";
        var created = (await (await _client.PostAsJsonAsync(packagePath,
            new CreateExperiencePackageRequest("V1", 40m, new[] { p1.Id, p2.Id })))
            .Content.ReadFromJsonAsync<ExperiencePackageResponse>())!;

        await using var db = new ApplicationDbContext(_options);
        var v2 = ExperiencePackageVersion.Create(
            created.Id, 2, "V2", 35m, "operator-us09", new[] { p1, p2 }, itinerary.Id, seg1.Id).Value!;
        db.ExperiencePackageVersions.Add(v2);

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    private async Task<(Itinerary, ItinerarySegment, ExperienceProposal, ExperienceProposal, ExperienceProposal)>
        SeedOpenItineraryWithApprovedProposalsAsync()
    {
        var itinerary = Itinerary.CreateDraft("Trail", "Food", "Desc", "Tuscany", "editor-us09").Value!;
        itinerary.AddStop("First", "Start", 43.0, 11.0);
        itinerary.AddStop("Second", "End", 43.1, 11.1);
        itinerary.Publish();
        itinerary.OpenParticipation("editor-us09");
        var seg = itinerary.GetOrderedSegments().Single();

        var p1 = ExperienceProposal.Create(itinerary.Id, seg.Id, "operator-us09", "Wine", "Desc 1", 43.0, 11.0, ExperiencePricingType.Paid, 20m).Value!;
        var p2 = ExperienceProposal.Create(itinerary.Id, seg.Id, "operator-us09", "Oil", "Desc 2", 43.0, 11.0, ExperiencePricingType.Paid, 30m).Value!;
        var p3 = ExperienceProposal.Create(itinerary.Id, seg.Id, "operator-us09", "Dinner", "Desc 3", 43.0, 11.0, ExperiencePricingType.Paid, 40m).Value!;
        p1.TransitionTo(new ApprovedProposalState());
        p2.TransitionTo(new ApprovedProposalState());
        p3.TransitionTo(new ApprovedProposalState());

        await using var db = new ApplicationDbContext(_options);
        db.Itineraries.Add(itinerary);
        db.ExperienceProposals.AddRange(p1, p2, p3);
        await db.SaveChangesAsync();

        return (itinerary, seg, p1, p2, p3);
    }
}

