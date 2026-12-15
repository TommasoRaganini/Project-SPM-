using Application.DTOs.Requests;
using Application.Services;
using Domain.Entities;
using Domain.States;
using FluentAssertions;
using Xunit;

namespace Domain.Tests;

public class US07_ExperienceProposalServiceTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("Free, Paid")]
    [InlineData("1")]
    public async Task AC02_AC07_RejectInvalidPricingTypeWithoutSaving(string? pricingType)
    {
        var (service, repository, itinerary) = CreateSetup();
        var request = new SubmitExperienceProposalRequest("Tour", "Museum visit", 43, 11, pricingType, 15m);

        var result = await service.SubmitProposalAsync(itinerary.Id, itinerary.Segments.Single().Id, request, "owner");

        result.Errors.Should().Contain("PricingType must be either 'Free' or 'Paid'.");
        itinerary.Proposals.Should().BeEmpty();
        repository.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task AC03_AC06_FreeProposal_ShouldBelongToOperatorAndCostZero()
    {
        var (service, repository, itinerary) = CreateSetup();
        var request = new SubmitExperienceProposalRequest("Tour", "Museum visit", 43, 11, "Free", 15m);

        var result = await service.SubmitProposalAsync(itinerary.Id, itinerary.Segments.Single().Id, request, "owner");

        result.Value!.Price.Should().Be(0m);
        result.Value.OperatorId.Should().Be("owner");
        result.Value.Status.Should().Be("PendingApproval");
        result.Value.TimeSlots.Should().BeEmpty();
        repository.SaveCount.Should().Be(1);
    }

    [Theory]
    [InlineData("another-operator")]
    [InlineData("")]
    public async Task AC10_OnlyOwnerMayChangeAnApprovedPrice(string caller)
    {
        var (service, repository, itinerary) = CreateSetup();
        var proposal = itinerary.SubmitProposal(itinerary.Segments.Single().Id, "owner",
            "Tour", "Museum visit", 43, 11).Value!;
        proposal.TransitionTo(new ApprovedProposalState());

        var result = await service.UpdateProposalPriceAsync(itinerary.Id, proposal.Id, new("Paid", 25m), caller);

        result.IsFailure.Should().BeTrue();
        proposal.Status.Should().Be(ProposalStatus.Approved);
        proposal.Price.Should().Be(0m);
        repository.SaveCount.Should().Be(0);
    }

    private static (ItineraryService, InMemoryItineraryRepository, Itinerary) CreateSetup()
    {
        var repository = new InMemoryItineraryRepository();
        var itinerary = Itinerary.CreateDraft("Trail", "Nature", "Route", "Italy", "editor").Value!;
        itinerary.AddStop("First", "Start", 41, 12);
        itinerary.AddStop("Second", "End", 42, 13);
        itinerary.Publish();
        itinerary.OpenParticipation("editor");
        repository.Items.Add(itinerary);
        return (new ItineraryService(repository), repository, itinerary);
    }
}
