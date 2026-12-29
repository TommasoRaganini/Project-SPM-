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

    private static ExperienceProposal CreateProposal() =>
        ExperienceProposal.Create(Guid.NewGuid(), Guid.NewGuid(), "owner",
            "Tour", "Museum visit", 43, 11, ExperiencePricingType.Paid, 25m,
            cancellationDeadlineHours: 12).Value!;
}
