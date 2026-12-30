using Application.DTOs.Requests;
using Application.Services;
using Domain.Entities;
using Domain.States;
using FluentAssertions;
using Xunit;

namespace Domain.Tests;

public class US10_ExperiencePackageModificationServiceTests
{
    private const string EditorId = "editor-us10";
    private const string OtherEditorId = "editor-other";
    private const string OperatorId = "operator-us10";
    private const string OtherOperatorId = "operator-other";

    [Fact]
    public async Task ModificationModerationAndSummary_ShouldOrchestrateEndToEnd()
    {
        var repo = new InMemoryItineraryRepository();
        var proposalRepo = new InMemoryExperienceProposalRepository(repo);
        var packageRepo = new InMemoryExperiencePackageRepository(repo, proposalRepo);
        var pkgService = new ExperiencePackageService(repo, proposalRepo, packageRepo);
        var catalogService = new PublicCatalogService(repo, proposalRepo, packageRepo);
        var (itinerary, segId, p1, p2, p3) = await SeedItineraryAsync(repo, proposalRepo);

        var created = (await pkgService.CreatePackageAsync(
            itinerary.Id, segId,
            new CreateExperiencePackageRequest("Combo V1", 40m, new[] { p1.Id, p2.Id }),
            OperatorId)).Value!;
        created.HasPendingModification.Should().BeFalse();
        created.PendingVersionNumber.Should().BeNull();

        var approvedV1 = await pkgService.ApprovePackageVersionAsync(
            itinerary.Id, created.Id, created.Versions.Single().Id, EditorId);
        approvedV1.IsSuccess.Should().BeTrue();
        approvedV1.Value!.Status.Should().Be("Approved");
        approvedV1.Value.CurrentVersionNumber.Should().Be(1);

        // Unauthorized editor cannot list moderation queue or approve/reject
        (await pkgService.GetPackagesForModerationAsync(itinerary.Id, OtherEditorId)).IsFailure.Should().BeTrue();
        var modList = await pkgService.GetPackagesForModerationAsync(itinerary.Id, EditorId);
        modList.IsSuccess.Should().BeTrue();
        modList.Value.Should().ContainSingle();

        // Operator requests v2 modification
        var modified = await pkgService.RequestModificationAsync(
            itinerary.Id, created.Id,
            new ModifyExperiencePackageRequest("Combo V2", 52m, new[] { p1.Id, p3.Id }),
            OperatorId);
        modified.IsSuccess.Should().BeTrue();
        modified.Value!.HasPendingModification.Should().BeTrue();
        modified.Value.PendingVersionNumber.Should().Be(2);
        modified.Value.CurrentVersionNumber.Should().Be(1); // v1 still active

        var v2Id = modified.Value.Versions.Single(v => v.VersionNumber == 2).Id;
        var approvedV2 = await pkgService.ApprovePackageVersionAsync(itinerary.Id, created.Id, v2Id, EditorId);
        approvedV2.IsSuccess.Should().BeTrue();
        approvedV2.Value!.CurrentVersionNumber.Should().Be(2);
        approvedV2.Value.HasPendingModification.Should().BeFalse();

        // Tourist summary migrates v1 -> v2, auto-removes p3, uses 52 EUR price
        var summary = await catalogService.EvaluatePersonalizationSummaryAsync(
            itinerary.Id,
            new EvaluatePersonalizationSummaryRequest(
                new[] { p3.Id },
                new[] { new SelectedPackageItemRequest(created.Id, 1) }));

        summary.IsSuccess.Should().BeTrue();
        summary.Value!.TotalCostPerPerson.Should().Be(52m);
        summary.Value.SelectedPackages.Should().ContainSingle(p =>
            p.IsModified && p.PreviousPrice == 40m && p.Price == 52m && p.CurrentVersionNumber == 2);
        summary.Value.AutoRemovedExperiences.Should().ContainSingle(a => a.ExperienceId == p3.Id);
        summary.Value.Currency.Should().Be("EUR");
    }

    [Fact]
    public async Task SummaryOnDraftItinerary_ShouldReturnNotFound()
    {
        var repo = new InMemoryItineraryRepository();
        var proposalRepo = new InMemoryExperienceProposalRepository(repo);
        var packageRepo = new InMemoryExperiencePackageRepository(repo, proposalRepo);
        var catalogService = new PublicCatalogService(repo, proposalRepo, packageRepo);
        var draft = Itinerary.CreateDraft("Draft", "Food", "Desc", "Area", EditorId).Value!;
        await repo.AddAsync(draft);

        var result = await catalogService.EvaluatePersonalizationSummaryAsync(
            draft.Id, new EvaluatePersonalizationSummaryRequest());

        result.IsFailure.Should().BeTrue();
        result.Errors.Should().Contain("Itinerary not found.");
    }

    [Fact]
    public async Task WithdrawProposalService_ShouldFlagPackageAndEnforceOwnership()
    {
        var repo = new InMemoryItineraryRepository();
        var proposalRepo = new InMemoryExperienceProposalRepository(repo);
        var packageRepo = new InMemoryExperiencePackageRepository(repo, proposalRepo);
        var pkgService = new ExperiencePackageService(repo, proposalRepo, packageRepo);
        var proposalService = new ExperienceProposalService(repo, proposalRepo, packageRepo);
        var (itinerary, segId, p1, p2, _) = await SeedItineraryAsync(repo, proposalRepo);

        var created = (await pkgService.CreatePackageAsync(
            itinerary.Id, segId,
            new CreateExperiencePackageRequest("Combo", 40m, new[] { p1.Id, p2.Id }),
            OperatorId)).Value!;
        await pkgService.ApprovePackageVersionAsync(itinerary.Id, created.Id, created.Versions.Single().Id, EditorId);

        (await proposalService.WithdrawProposalAsync(itinerary.Id, p1.Id, OtherOperatorId)).IsFailure.Should().BeTrue();

        var withdrawn = await proposalService.WithdrawProposalAsync(itinerary.Id, p1.Id, OperatorId);
        withdrawn.IsSuccess.Should().BeTrue();
        withdrawn.Value!.Status.Should().Be("Withdrawn");

        var pkg = (await pkgService.GetOperatorPackageByIdAsync(itinerary.Id, created.Id, OperatorId)).Value!;
        pkg.RequiresUpdate.Should().BeTrue();
        pkg.IsSelectableByTourist.Should().BeFalse();
    }

    private static async Task<(Itinerary, Guid SegmentId, ExperienceProposal, ExperienceProposal, ExperienceProposal)> SeedItineraryAsync(
        InMemoryItineraryRepository repo,
        InMemoryExperienceProposalRepository proposalRepo)
    {
        var itinerary = Itinerary.CreateDraft("Trail", "Food", "Desc", "Tuscany", EditorId).Value!;
        itinerary.AddStop("A", "Start", 43.0, 11.0);
        itinerary.AddStop("B", "End", 43.1, 11.1);
        itinerary.Publish();
        itinerary.OpenParticipation(EditorId);
        var segId = itinerary.GetOrderedSegments().Single().Id;

        var p1 = ExperienceProposal.Create(itinerary.Id, segId, OperatorId, "Wine", "D1", 43.0, 11.0, ExperiencePricingType.Paid, 20m).Value!;
        var p2 = ExperienceProposal.Create(itinerary.Id, segId, OperatorId, "Oil", "D2", 43.0, 11.0, ExperiencePricingType.Paid, 30m).Value!;
        var p3 = ExperienceProposal.Create(itinerary.Id, segId, OperatorId, "Dinner", "D3", 43.0, 11.0, ExperiencePricingType.Paid, 40m).Value!;
        p1.TransitionTo(new ApprovedProposalState());
        p2.TransitionTo(new ApprovedProposalState());
        p3.TransitionTo(new ApprovedProposalState());

        await repo.AddAsync(itinerary);
        await proposalRepo.AddAsync(p1);
        await proposalRepo.AddAsync(p2);
        await proposalRepo.AddAsync(p3);
        return (itinerary, segId, p1, p2, p3);
    }
}
