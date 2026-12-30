using Application.DTOs.Requests;
using Application.Services;
using Domain.Entities;
using Domain.States;
using FluentAssertions;
using Xunit;

namespace Domain.Tests;

public class US09_ExperiencePackageServiceTests
{
    private const string EditorId = "editor-us09";
    private const string OperatorId = "operator-us09";
    private const string OtherOperatorId = "operator-other";

    [Fact]
    public async Task CreateGetUpdateDelete_ShouldPersistAndRespectOwnership()
    {
        var repo = new InMemoryItineraryRepository();
        var proposalRepo = new InMemoryExperienceProposalRepository(repo);
        var packageRepo = new InMemoryExperiencePackageRepository(repo, proposalRepo);
        var service = new ExperiencePackageService(repo, proposalRepo, packageRepo);
        var (itinerary, segmentId, p1, p2, p3) = await SeedItineraryAsync(repo, proposalRepo);

        var create = await service.CreatePackageAsync(
            itinerary.Id, segmentId,
            new CreateExperiencePackageRequest("Combo 1", 40m, new[] { p1.Id, p2.Id }),
            OperatorId);

        create.IsSuccess.Should().BeTrue();
        var packageId = create.Value!.Id;
        create.Value.Status.Should().Be("PendingApproval");
        create.Value.IncludedExperiencesSumPrice.Should().Be(50m);
        create.Value.IsSelectableByTourist.Should().BeFalse();

        // Non-owner cannot view, update, or delete
        (await service.GetOperatorPackageByIdAsync(itinerary.Id, packageId, OtherOperatorId)).IsFailure.Should().BeTrue();
        (await service.UpdatePendingPackageAsync(itinerary.Id, packageId,
            new UpdateExperiencePackageRequest("Hack", 30m, new[] { p1.Id, p2.Id }), OtherOperatorId)).IsFailure.Should().BeTrue();
        (await service.DeletePackageAsync(itinerary.Id, packageId, OtherOperatorId)).IsFailure.Should().BeTrue();

        // Owner updates pending package in place
        var update = await service.UpdatePendingPackageAsync(
            itinerary.Id, packageId,
            new UpdateExperiencePackageRequest("Combo Updated", 55m, new[] { p1.Id, p3.Id }),
            OperatorId);

        update.IsSuccess.Should().BeTrue();
        update.Value!.Name.Should().Be("Combo Updated");
        update.Value.Price.Should().Be(55m);
        update.Value.IncludedExperiencesSumPrice.Should().Be(60m);

        // Reuse: experience p1 can also be part of a second distinct package
        var second = await service.CreatePackageAsync(
            itinerary.Id, segmentId,
            new CreateExperiencePackageRequest("Combo 2", 45m, new[] { p1.Id, p2.Id }),
            OperatorId);
        second.IsSuccess.Should().BeTrue();

        var list = await service.GetOperatorPackagesAsync(itinerary.Id, OperatorId);
        list.Value.Should().HaveCount(2);

        // Soft delete works even when participation is closed
        itinerary.CloseParticipation(EditorId);
        var delete = await service.DeletePackageAsync(itinerary.Id, packageId, OperatorId);
        delete.IsSuccess.Should().BeTrue();
        delete.Value!.IsWithdrawn.Should().BeTrue();
        delete.Value.Status.Should().Be("Withdrawn");
    }

    [Fact]
    public async Task CreatePackage_MissingOperatorOrItinerary_ShouldReturnExpectedErrors()
    {
        var repo = new InMemoryItineraryRepository();
        var proposalRepo = new InMemoryExperienceProposalRepository(repo);
        var packageRepo = new InMemoryExperiencePackageRepository(repo, proposalRepo);
        var service = new ExperiencePackageService(repo, proposalRepo, packageRepo);

        var unauth = await service.CreatePackageAsync(
            Guid.NewGuid(), Guid.NewGuid(),
            new CreateExperiencePackageRequest("Combo", 10m, Array.Empty<Guid>()),
            "");
        unauth.Errors.Should().Contain("Authentication as an economic operator is required.");

        var missing = await service.CreatePackageAsync(
            Guid.NewGuid(), Guid.NewGuid(),
            new CreateExperiencePackageRequest("Combo", 10m, Array.Empty<Guid>()),
            OperatorId);
        missing.Errors.Should().Contain("Itinerary not found.");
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
