using Domain.Entities;
using Domain.States;
using FluentAssertions;
using Xunit;

namespace Domain.Tests;

public class US11_CancellationDeadlineDomainTests
{
    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(24)]
    [InlineData(int.MaxValue)]
    public void AC01_AC03_NewProposal_ShouldKeepTheOptionalDeadline(int? hours)
    {
        var result = ExperienceProposal.Create(Guid.NewGuid(), Guid.NewGuid(), "owner",
            "Tour", "Museum visit", 43, 11, cancellationDeadlineHours: hours);

        result.IsSuccess.Should().BeTrue();
        result.Value!.CancellationDeadlineHours.Should().Be(hours);
        result.Value.Status.Should().Be(ProposalStatus.PendingApproval);
    }

    [Fact]
    public void AC02_NegativeDeadline_ShouldPreventCreationAndPreserveExistingData()
    {
        var invalid = ExperienceProposal.Create(Guid.NewGuid(), Guid.NewGuid(), "owner",
            "Tour", "Museum visit", 43, 11, cancellationDeadlineHours: -1);
        invalid.IsFailure.Should().BeTrue();

        var proposal = CreateProposal();
        proposal.Approve();
        var result = proposal.UpdateCancellationDeadline(-1);

        result.Errors.Should().Equal(invalid.Errors);
        proposal.CancellationDeadlineHours.Should().Be(12);
        proposal.Status.Should().Be(ProposalStatus.Approved);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AC03_AC04_AC06_SetAndClearDeadline_ShouldPreserveStateAndPrice(bool approved)
    {
        var proposal = CreateProposal();
        if (approved)
            proposal.Approve();
        var initialState = proposal.State;

        foreach (var hours in new int?[] { 24, 0, null })
        {
            proposal.UpdateCancellationDeadline(hours).IsSuccess.Should().BeTrue();
            proposal.CancellationDeadlineHours.Should().Be(hours);
            proposal.State.Should().BeSameAs(initialState);
            proposal.Price.Should().Be(25m);
            proposal.State.IsSelectableByTourist.Should().Be(approved);
        }
    }

    [Theory]
    [InlineData(ProposalStatus.Rejected)]
    [InlineData(ProposalStatus.Withdrawn)]
    public void AC04_NonEditableState_ShouldRefuseDeadlineChanges(ProposalStatus status)
    {
        var proposal = CreateProposal();
        proposal.TransitionTo(status == ProposalStatus.Rejected
            ? new RejectedProposalState() : new WithdrawnProposalState());

        proposal.UpdateCancellationDeadline(48).IsFailure.Should().BeTrue();
        proposal.Status.Should().Be(status);
        proposal.CancellationDeadlineHours.Should().Be(12);
    }

    [Fact]
    public void AC04_AC06_AC07_ItineraryUpdateDeadline_ShouldPreserveApprovalAndPackageSelectability()
    {
        var (itinerary, proposal, _) = CreateItineraryWithPackage();

        var updated = itinerary.UpdateProposalCancellationDeadline(proposal.Id, "owner", 0);
        updated.IsSuccess.Should().BeTrue();
        proposal.CancellationDeadlineHours.Should().Be(0);
        proposal.Status.Should().Be(ProposalStatus.Approved);
        itinerary.GetSelectablePackages().Should().ContainSingle();

        var cleared = itinerary.UpdateProposalCancellationDeadline(proposal.Id, "owner", null);
        cleared.IsSuccess.Should().BeTrue();
        proposal.CancellationDeadlineHours.Should().BeNull();
        proposal.Status.Should().Be(ProposalStatus.Approved);
        itinerary.GetSelectablePackages().Should().ContainSingle();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AC07_ItineraryUpdateDeadline_WithoutOperator_ShouldFailAndPreserveDeadline(string? operatorId)
    {
        var (itinerary, proposal, _) = CreateItineraryWithPackage();

        var result = itinerary.UpdateProposalCancellationDeadline(proposal.Id, operatorId, 6);

        result.IsFailure.Should().BeTrue();
        result.Errors.Should().Contain("Authenticated operator is required.");
        proposal.CancellationDeadlineHours.Should().Be(12);
    }

    [Fact]
    public void AC07_ItineraryUpdateDeadline_WithOtherOperatorOrMissingProposal_ShouldFail()
    {
        var (itinerary, proposal, _) = CreateItineraryWithPackage();

        var unauthorized = itinerary.UpdateProposalCancellationDeadline(proposal.Id, "other", -1);
        unauthorized.IsFailure.Should().BeTrue();
        unauthorized.Errors.Should().Contain("Only the proposal owner can change its cancellation deadline.");
        proposal.CancellationDeadlineHours.Should().Be(12);

        var missing = itinerary.UpdateProposalCancellationDeadline(Guid.NewGuid(), "owner", 6);
        missing.IsFailure.Should().BeTrue();
        missing.Errors.Should().Contain("Proposal not found.");
    }

    private static (Itinerary Itinerary, ExperienceProposal Proposal, ExperiencePackage Package) CreateItineraryWithPackage()
    {
        var itinerary = Itinerary.CreateDraft("Trail", "Nature", "Route", "Italy", "editor").Value!;
        itinerary.AddStop("First", "Start", 41, 12);
        itinerary.AddStop("Second", "End", 42, 13);
        itinerary.Publish();
        itinerary.OpenParticipation("editor");
        var segmentId = itinerary.Segments.First().Id;
        var first = itinerary.SubmitProposal(segmentId, "owner", "Tour", "Museum visit", 43, 11,
            ExperiencePricingType.Paid, 20m, cancellationDeadlineHours: 12).Value!;
        first.Approve();
        var second = itinerary.SubmitProposal(segmentId, "owner", "Lunch", "Local cuisine", 43, 11,
            ExperiencePricingType.Paid, 25m).Value!;
        second.Approve();
        var package = itinerary.CreatePackage(segmentId, "owner", "Combo", 35m, new[] { first.Id, second.Id }).Value!;
        itinerary.ApprovePackageVersion(package.Id, package.CurrentVersion.Id, "editor");
        return (itinerary, first, package);
    }

    private static ExperienceProposal CreateProposal() =>
        ExperienceProposal.Create(Guid.NewGuid(), Guid.NewGuid(), "owner",
            "Tour", "Museum visit", 43, 11, ExperiencePricingType.Paid, 25m,
            cancellationDeadlineHours: 12).Value!;
}
