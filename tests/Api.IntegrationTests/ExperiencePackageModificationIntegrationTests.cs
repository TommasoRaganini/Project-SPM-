using System.Net;
using System.Net.Http.Json;
using Api.IntegrationTests.Fixtures;
using Application.DTOs.Requests;
using Application.DTOs.Responses;
using Application.Interfaces;
using Domain.Entities;
using Domain.States;
using FluentAssertions;
using Infrastructure.Persistence;
using Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Api.IntegrationTests;

[Collection("IntegrationTests")]
public class ExperiencePackageModificationIntegrationTests
{
    private const string EditorId = "editor-us10";
    private const string OtherEditorId = "editor-other";
    private const string OperatorId = "operator-us10";
    private const string OtherOperatorId = "operator-other";

    private readonly HttpClient _client;
    private readonly DbContextOptions<ApplicationDbContext> _options =
        new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(CustomWebApplicationFactory.TestConnectionString).Options;

    public ExperiencePackageModificationIntegrationTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task US10_FullLifecycle_VersioningModerationAndTouristSummary()
    {
        var (itinerary, seg, p1, p2, p3, p4) = await SeedOpenItineraryWithFourApprovedProposalsAsync();
        var createPath = $"/api/itineraries/{itinerary.Id}/segments/{seg.Id}/packages";
        var detailPath = $"/api/itineraries/public-catalog/{itinerary.Id}";
        var summaryPath = $"/api/itineraries/public-catalog/{itinerary.Id}/personalization/summary";

        // Setup: Create and approve v1 (p1=20 + p2=30 -> 40)
        var created = (await (await SendAsync(HttpMethod.Post, createPath,
            new CreateExperiencePackageRequest("Tuscany V1", 40m, new[] { p1.Id, p2.Id }),
            operatorId: OperatorId)).Content.ReadFromJsonAsync<ExperiencePackageResponse>())!;
        var v1Id = created.Versions.Single().Id;
        var pkgPath = $"/api/itineraries/{itinerary.Id}/packages/{created.Id}";

        var approveV1 = await SendAsync(HttpMethod.Post, $"{pkgPath}/versions/{v1Id}/approve", editorId: EditorId);
        approveV1.StatusCode.Should().Be(HttpStatusCode.OK);

        var pubV1 = (await _client.GetFromJsonAsync<PublicItineraryDetailResponse>(detailPath))!;
        pubV1.Packages.Should().ContainSingle(p => p.Id == created.Id && p.VersionNumber == 1 && p.Price == 40m);

        // AC01, AC02: Submit v2 modification (name + price); v1 remains active and selectable
        var modV2Resp = await SendAsync(HttpMethod.Post, $"{pkgPath}/modifications",
            new ModifyExperiencePackageRequest("Tuscany V2 Draft", 35m, null), operatorId: OperatorId);
        modV2Resp.StatusCode.Should().Be(HttpStatusCode.Created);
        var modV2 = (await modV2Resp.Content.ReadFromJsonAsync<ExperiencePackageResponse>())!;
        modV2.CurrentVersionNumber.Should().Be(1);
        modV2.HasPendingModification.Should().BeTrue();
        modV2.PendingVersionNumber.Should().Be(2);
        var v2Id = modV2.Versions.Single(v => v.VersionNumber == 2).Id;

        // AC06: Second modification while v2 pending -> 409 Conflict; PUT -> 400 Bad Request
        var secondMod = await SendAsync(HttpMethod.Post, $"{pkgPath}/modifications",
            new ModifyExperiencePackageRequest("Tuscany V3 Too Soon", 30m, null), operatorId: OperatorId);
        secondMod.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var putBlocked = await SendAsync(HttpMethod.Put, pkgPath,
            new UpdateExperiencePackageRequest("Bypass", 30m, new[] { p1.Id, p2.Id }), operatorId: OperatorId);
        putBlocked.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Public catalog still exposes v1
        var stillV1 = (await _client.GetFromJsonAsync<PublicItineraryDetailResponse>(detailPath))!;
        stillV1.Packages.Should().ContainSingle(p => p.VersionNumber == 1 && p.Price == 40m);

        // Editor moderation list
        var modListResp = await SendAsync(HttpMethod.Get, $"/api/itineraries/{itinerary.Id}/packages/moderation", editorId: EditorId);
        modListResp.StatusCode.Should().Be(HttpStatusCode.OK);
        (await modListResp.Content.ReadFromJsonAsync<List<ExperiencePackageResponse>>())!.Should().ContainSingle();

        // AC03: Reject v2 with reason; v1 stays active
        var rejectV2 = await SendAsync(HttpMethod.Post, $"{pkgPath}/versions/{v2Id}/reject",
            new RejectPackageVersionRequest("Price discount too aggressive"), editorId: EditorId);
        rejectV2.StatusCode.Should().Be(HttpStatusCode.OK);
        var afterReject = (await rejectV2.Content.ReadFromJsonAsync<ExperiencePackageResponse>())!;
        afterReject.CurrentVersionNumber.Should().Be(1);
        afterReject.HasPendingModification.Should().BeFalse();
        afterReject.Versions.Single(v => v.VersionNumber == 2).OutcomeReason.Should().Be("Price discount too aggressive");

        // Submit v3 (p1=20 + p3=40 -> 48 EUR) and approve (atomic archive v1 + approve v3 in PostgreSQL!)
        var modV3Resp = await SendAsync(HttpMethod.Post, $"{pkgPath}/modifications",
            new ModifyExperiencePackageRequest("Tuscany V3 Final", 48m, new[] { p1.Id, p3.Id }), operatorId: OperatorId);
        modV3Resp.StatusCode.Should().Be(HttpStatusCode.Created);
        var modV3 = (await modV3Resp.Content.ReadFromJsonAsync<ExperiencePackageResponse>())!;
        var v3Id = modV3.Versions.Single(v => v.VersionNumber == 3).Id;

        var approveV3 = await SendAsync(HttpMethod.Post, $"{pkgPath}/versions/{v3Id}/approve", editorId: EditorId);
        approveV3.StatusCode.Should().Be(HttpStatusCode.OK);
        var afterApprove = (await approveV3.Content.ReadFromJsonAsync<ExperiencePackageResponse>())!;
        afterApprove.CurrentVersionNumber.Should().Be(3);
        afterApprove.Versions.Single(v => v.VersionNumber == 1).Status.Should().Be("Archived");
        afterApprove.Versions.Single(v => v.VersionNumber == 2).Status.Should().Be("Rejected");
        afterApprove.Versions.Single(v => v.VersionNumber == 3).Status.Should().Be("Approved");

        var pubV3 = (await _client.GetFromJsonAsync<PublicItineraryDetailResponse>(detailPath))!;
        pubV3.Packages.Should().ContainSingle(p => p.VersionNumber == 3 && p.Price == 48m && p.Name == "Tuscany V3 Final");

        // AC04: Tourist summary with v1 + absorbed p3 + unrelated p4 (15)
        var summaryResp = await _client.PostAsJsonAsync(summaryPath,
            new EvaluatePersonalizationSummaryRequest(
                new[] { p3.Id, p4.Id },
                new[] { new SelectedPackageItemRequest(created.Id, 1) }));
        summaryResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var summary = (await summaryResp.Content.ReadFromJsonAsync<TouristPersonalizationSummaryResponse>())!;
        summary.TotalCostPerPerson.Should().Be(63m); // 48 + 15
        summary.SelectedPackages.Should().ContainSingle(p =>
            p.IsModified && p.PreviousVersionNumber == 1 && p.PreviousPrice == 40m && p.Price == 48m && p.CurrentVersionNumber == 3);
        summary.AutoRemovedExperiences.Should().ContainSingle(a => a.ExperienceId == p3.Id);

        // AC05: Deselecting modified package works with no confirmation
        var deselectResp = await _client.PostAsJsonAsync(summaryPath,
            new EvaluatePersonalizationSummaryRequest(new[] { p4.Id }, Array.Empty<SelectedPackageItemRequest>()));
        deselectResp.StatusCode.Should().Be(HttpStatusCode.OK);
        (await deselectResp.Content.ReadFromJsonAsync<TouristPersonalizationSummaryResponse>())!.TotalCostPerPerson.Should().Be(15m);
    }

    [Fact]
    public async Task AC07_ProposalWithdrawalAndRecovery_ShouldRestoreSelectability()
    {
        var (itinerary, seg, p1, p2, p3, _) = await SeedOpenItineraryWithFourApprovedProposalsAsync();
        var createPath = $"/api/itineraries/{itinerary.Id}/segments/{seg.Id}/packages";
        var detailPath = $"/api/itineraries/public-catalog/{itinerary.Id}";
        var summaryPath = $"/api/itineraries/public-catalog/{itinerary.Id}/personalization/summary";

        var created = (await (await SendAsync(HttpMethod.Post, createPath,
            new CreateExperiencePackageRequest("Combo", 40m, new[] { p1.Id, p2.Id }),
            operatorId: OperatorId)).Content.ReadFromJsonAsync<ExperiencePackageResponse>())!;
        var pkgPath = $"/api/itineraries/{itinerary.Id}/packages/{created.Id}";
        await SendAsync(HttpMethod.Post, $"{pkgPath}/versions/{created.Versions.Single().Id}/approve", editorId: EditorId);

        // Withdraw p1 -> package becomes unavailable
        var withdrawResp = await SendAsync(HttpMethod.Post,
            $"/api/itineraries/{itinerary.Id}/proposals/{p1.Id}/withdraw", operatorId: OperatorId);
        withdrawResp.StatusCode.Should().Be(HttpStatusCode.OK);

        (await _client.GetFromJsonAsync<PublicItineraryDetailResponse>(detailPath))!.Packages.Should().BeEmpty();
        var summaryUnavailable = (await (await _client.PostAsJsonAsync(summaryPath,
            new EvaluatePersonalizationSummaryRequest(null, new[] { new SelectedPackageItemRequest(created.Id, 1) })))
            .Content.ReadFromJsonAsync<TouristPersonalizationSummaryResponse>())!;
        summaryUnavailable.UnavailablePackages.Should().ContainSingle(u => u.PackageId == created.Id);
        summaryUnavailable.TotalCostPerPerson.Should().Be(0m);

        // Submit fixing modification replacing p1 with p3 and approve -> selectable again
        var fixResp = await SendAsync(HttpMethod.Post, $"{pkgPath}/modifications",
            new ModifyExperiencePackageRequest("Combo Fixed", 55m, new[] { p2.Id, p3.Id }), operatorId: OperatorId);
        fixResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var fixPkg = (await fixResp.Content.ReadFromJsonAsync<ExperiencePackageResponse>())!;
        var v2Id = fixPkg.Versions.Single(v => v.VersionNumber == 2).Id;

        var approveFix = await SendAsync(HttpMethod.Post, $"{pkgPath}/versions/{v2Id}/approve", editorId: EditorId);
        approveFix.StatusCode.Should().Be(HttpStatusCode.OK);
        var approved = (await approveFix.Content.ReadFromJsonAsync<ExperiencePackageResponse>())!;
        approved.RequiresUpdate.Should().BeFalse();
        approved.IsSelectableByTourist.Should().BeTrue();

        (await _client.GetFromJsonAsync<PublicItineraryDetailResponse>(detailPath))!.Packages
            .Should().ContainSingle(p => p.Id == created.Id && p.VersionNumber == 2);
    }

    [Fact]
    public async Task AuthorizationAndApprovalConcurrency_ShouldRejectInvalidOperations()
    {
        var (itinerary, seg, p1, p2, _, _) = await SeedOpenItineraryWithFourApprovedProposalsAsync();
        var createPath = $"/api/itineraries/{itinerary.Id}/segments/{seg.Id}/packages";
        var created = (await (await SendAsync(HttpMethod.Post, createPath,
            new CreateExperiencePackageRequest("Combo", 40m, new[] { p1.Id, p2.Id }),
            operatorId: OperatorId)).Content.ReadFromJsonAsync<ExperiencePackageResponse>())!;
        var pkgPath = $"/api/itineraries/{itinerary.Id}/packages/{created.Id}";
        await SendAsync(HttpMethod.Post, $"{pkgPath}/versions/{created.Versions.Single().Id}/approve", editorId: EditorId);

        // Non-owning operator -> 403
        (await SendAsync(HttpMethod.Post, $"{pkgPath}/modifications",
            new ModifyExperiencePackageRequest("Hack", 30m, null), operatorId: OtherOperatorId))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Valid v2 pending
        var modResp = await SendAsync(HttpMethod.Post, $"{pkgPath}/modifications",
            new ModifyExperiencePackageRequest("Combo V2", 45m, null), operatorId: OperatorId);
        var v2Id = (await modResp.Content.ReadFromJsonAsync<ExperiencePackageResponse>())!
            .Versions.Single(v => v.VersionNumber == 2).Id;

        // Non-responsible editor -> 403
        (await SendAsync(HttpMethod.Post, $"{pkgPath}/versions/{v2Id}/approve", editorId: OtherEditorId))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Proposal price drops so sum (10 + 30 = 40) <= v2 price (45) -> approving v2 fails cleanly, v1 stays active
        await using (var db = new ApplicationDbContext(_options))
        {
            var prop = await db.ExperienceProposals.SingleAsync(p => p.Id == p1.Id);
            prop.UpdatePrice(ExperiencePricingType.Paid, 10m);
            prop.TransitionTo(new ApprovedProposalState());
            await db.SaveChangesAsync();
        }

        (await SendAsync(HttpMethod.Post, $"{pkgPath}/versions/{v2Id}/approve", editorId: EditorId))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        await using var verify = new ApplicationDbContext(_options);
        var versions = await verify.ExperiencePackageVersions.Where(v => v.PackageId == created.Id).ToListAsync();
        versions.Single(v => v.VersionNumber == 1).Status.Should().Be(PackageVersionStatus.Approved);
        versions.Single(v => v.VersionNumber == 2).Status.Should().Be(PackageVersionStatus.PendingApproval);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AC06_StaleModificationAfterReview_ShouldRejectTheReusedVersionNumber(bool approve)
    {
        var (itinerary, segment, p1, p2, _, _) = await SeedOpenItineraryWithFourApprovedProposalsAsync();
        var ids = new[] { p1.Id, p2.Id };
        var created = await SendAsync(HttpMethod.Post, $"/api/itineraries/{itinerary.Id}/segments/{segment.Id}/packages",
            new CreateExperiencePackageRequest("Combo", 40m, ids), operatorId: OperatorId);
        var package = (await created.Content.ReadFromJsonAsync<ExperiencePackageResponse>())!;
        var path = $"/api/itineraries/{itinerary.Id}/packages/{package.Id}";
        var first = await SendAsync(HttpMethod.Post, $"{path}/versions/{package.Versions.Single().Id}/approve", editorId: EditorId);
        first.StatusCode.Should().Be(HttpStatusCode.OK);

        // Both requests prepare version 2. The other request is reviewed before this one saves.
        await using var db = new ApplicationDbContext(_options);
        var packageRepo = new ExperiencePackageRepository(db);
        var proposals = await new ExperienceProposalRepository(db).GetByItineraryAsync(itinerary.Id);
        var loaded = (await packageRepo.GetByIdAsync(itinerary.Id, package.Id))!;
        var stale = loaded.RequestModification("Stale", 31m, null, proposals);
        stale.IsSuccess.Should().BeTrue();
        var pending = stale.Value!;

        var other = await SendAsync(HttpMethod.Post, $"{path}/modifications",
            new ModifyExperiencePackageRequest(Price: 35m), operatorId: OperatorId);
        other.StatusCode.Should().Be(HttpStatusCode.Created);
        var v2 = (await other.Content.ReadFromJsonAsync<ExperiencePackageResponse>())!.Versions.Single(v => v.VersionNumber == 2);
        var review = approve
            ? await SendAsync(HttpMethod.Post, $"{path}/versions/{v2.Id}/approve", editorId: EditorId)
            : await SendAsync(HttpMethod.Post, $"{path}/versions/{v2.Id}/reject",
                new RejectPackageVersionRequest("Revise discount"), editorId: EditorId);
        review.StatusCode.Should().Be(HttpStatusCode.OK);

        var outcome = await packageRepo.TrySaveModificationAsync(
            itinerary.Id, package.Id, pending.VersionNumber, segment.Id, OperatorId, ids, pending.Price);
        outcome.Should().Be(PackageSaveOutcome.PackageStateChanged);

        await using var verify = new ApplicationDbContext(_options);
        var versions = await verify.ExperiencePackageVersions.Where(v => v.PackageId == package.Id).ToListAsync();
        versions.Should().HaveCount(2);
        versions.Single(v => v.VersionNumber == 2).Price.Should().Be(35m);
        versions.Single(v => v.Status == PackageVersionStatus.Approved).VersionNumber.Should().Be(approve ? 2 : 1);
    }

    [Fact]
    public async Task AC04_Summary_ShouldRejectNullPackageEntries()
    {
        var (itinerary, _, _, _, _, _) = await SeedOpenItineraryWithFourApprovedProposalsAsync();
        var path = $"/api/itineraries/public-catalog/{itinerary.Id}/personalization/summary";
        var response = await _client.PostAsJsonAsync(path, new { selectedPackages = new object?[] { null } });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("selectedPackages[0]");
    }

    [Fact]
    public async Task AC04_Summary_ShouldRequireTheVersionChosenByTheTourist()
    {
        var (itinerary, segment, p1, p2, _, _) = await SeedOpenItineraryWithFourApprovedProposalsAsync();
        var created = await SendAsync(HttpMethod.Post, $"/api/itineraries/{itinerary.Id}/segments/{segment.Id}/packages",
            new CreateExperiencePackageRequest("Combo", 40m, new[] { p1.Id, p2.Id }), operatorId: OperatorId);
        var package = (await created.Content.ReadFromJsonAsync<ExperiencePackageResponse>())!;
        var path = $"/api/itineraries/{itinerary.Id}/packages/{package.Id}";
        var first = await SendAsync(HttpMethod.Post, $"{path}/versions/{package.Versions.Single().Id}/approve", editorId: EditorId);
        first.StatusCode.Should().Be(HttpStatusCode.OK);

        var summaryPath = $"/api/itineraries/public-catalog/{itinerary.Id}/personalization/summary";
        var response = await _client.PostAsJsonAsync(summaryPath, new { selectedPackages = new[] { new { packageId = package.Id } } });
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("selectedVersionNumber");

        var valid = await _client.PostAsJsonAsync(summaryPath, new EvaluatePersonalizationSummaryRequest(
            SelectedPackages: new[] { new SelectedPackageItemRequest(package.Id, 1) }));
        valid.StatusCode.Should().Be(HttpStatusCode.OK);
        var summary = (await valid.Content.ReadFromJsonAsync<TouristPersonalizationSummaryResponse>())!;
        summary.SelectedPackages.Single().IsModified.Should().BeFalse();
        summary.TotalCostPerPerson.Should().Be(40m);
    }

    private Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        object? body = null,
        string? operatorId = null,
        string? editorId = null)
    {
        var req = new HttpRequestMessage(method, path);
        if (body != null)
            req.Content = JsonContent.Create(body);
        if (operatorId != null)
            req.Headers.Add("X-Operator-Id", operatorId);
        if (editorId != null)
            req.Headers.Add("X-Editor-Id", editorId);
        return _client.SendAsync(req);
    }

    private async Task<(Itinerary, ItinerarySegment, ExperienceProposal, ExperienceProposal, ExperienceProposal, ExperienceProposal)>
        SeedOpenItineraryWithFourApprovedProposalsAsync()
    {
        var itinerary = Itinerary.CreateDraft("Trail", "Food", "Desc", "Tuscany", EditorId).Value!;
        itinerary.AddStop("First", "Start", 43.0, 11.0);
        itinerary.AddStop("Second", "End", 43.1, 11.1);
        itinerary.Publish();
        itinerary.OpenParticipation(EditorId);
        var seg = itinerary.GetOrderedSegments().Single();

        var p1 = ExperienceProposal.Create(itinerary.Id, seg.Id, OperatorId, "Wine", "D1", 43.0, 11.0, ExperiencePricingType.Paid, 20m).Value!;
        var p2 = ExperienceProposal.Create(itinerary.Id, seg.Id, OperatorId, "Oil", "D2", 43.0, 11.0, ExperiencePricingType.Paid, 30m).Value!;
        var p3 = ExperienceProposal.Create(itinerary.Id, seg.Id, OperatorId, "Dinner", "D3", 43.0, 11.0, ExperiencePricingType.Paid, 40m).Value!;
        var p4 = ExperienceProposal.Create(itinerary.Id, seg.Id, OperatorId, "Cheese", "D4", 43.0, 11.0, ExperiencePricingType.Paid, 15m).Value!;
        p1.TransitionTo(new ApprovedProposalState());
        p2.TransitionTo(new ApprovedProposalState());
        p3.TransitionTo(new ApprovedProposalState());
        p4.TransitionTo(new ApprovedProposalState());

        await using var db = new ApplicationDbContext(_options);
        db.Itineraries.Add(itinerary);
        db.ExperienceProposals.AddRange(p1, p2, p3, p4);
        await db.SaveChangesAsync();

        return (itinerary, seg, p1, p2, p3, p4);
    }
}
