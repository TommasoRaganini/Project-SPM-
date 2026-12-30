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
    public void AC04_AC06_AC07_UpdateDeadline_ShouldPreserveApprovalAndPackageSelectability()
    {
        var (proposals, proposal, package) = CreateWithPackage();

        var updated = proposal.UpdateCancellationDeadline(0);
        updated.IsSuccess.Should().BeTrue();
        proposal.CancellationDeadlineHours.Should().Be(0);
        proposal.Status.Should().Be(ProposalStatus.Approved);
        package.EvaluateAvailability(proposals).IsSelectable.Should().BeTrue();

        var cleared = proposal.UpdateCancellationDeadline(null);
        cleared.IsSuccess.Should().BeTrue();
        proposal.CancellationDeadlineHours.Should().BeNull();
        proposal.Status.Should().Be(ProposalStatus.Approved);
        package.EvaluateAvailability(proposals).IsSelectable.Should().BeTrue();
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("other", false)]
    [InlineData("owner", true)]
    public void AC07_IsOwnedBy_ShouldEnforceOwnership(string? operatorId, bool expected)
    {
        var proposal = CreateProposal();
        proposal.IsOwnedBy(operatorId).Should().Be(expected);
    }

    private static (List<ExperienceProposal> Proposals, ExperienceProposal Proposal, ExperiencePackage Package) CreateWithPackage()
    {
        var itinerary = Itinerary.CreateDraft("Trail", "Nature", "Route", "Italy", "editor").Value!;
        itinerary.AddStop("First", "Start", 41, 12);
        itinerary.AddStop("Second", "End", 42, 13);
        itinerary.Publish();
        itinerary.OpenParticipation("editor");
        var segmentId = itinerary.Segments.First().Id;
        var first = ExperienceProposal.Create(itinerary.Id, segmentId, "owner", "Tour", "Museum visit", 43, 11,
            ExperiencePricingType.Paid, 20m, cancellationDeadlineHours: 12).Value!;
        first.Approve();
        var second = ExperienceProposal.Create(itinerary.Id, segmentId, "owner", "Lunch", "Local cuisine", 43, 11,
            ExperiencePricingType.Paid, 25m).Value!;
        second.Approve();
        var proposals = new List<ExperienceProposal> { first, second };
        var package = ExperiencePackage.Create(itinerary.Id, segmentId, "owner", "Combo", 35m, proposals).Value!;
        package.ApproveVersion(package.CurrentVersion.Id, "editor", proposals);
        return (proposals, first, package);
    }

    private static ExperienceProposal CreateProposal() =>
        ExperienceProposal.Create(Guid.NewGuid(), Guid.NewGuid(), "owner",
            "Tour", "Museum visit", 43, 11, ExperiencePricingType.Paid, 25m,
            cancellationDeadlineHours: 12).Value!;
}
