using Domain.Entities;
using Domain.States;
using FluentAssertions;
using Xunit;

namespace Domain.Tests;

public class US07_ExperienceProposalDomainTests
{
    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(-5)]
    public void AC04_PaidProposal_ShouldRejectMissingOrNonPositivePrice(int? price)
    {
        var result = ExperienceProposal.Create(Guid.NewGuid(), Guid.NewGuid(), "owner",
            "Tour", "Museum visit", 43, 11, ExperiencePricingType.Paid, price);

        result.IsFailure.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().Contain("price");
    }

    [Theory]
    [InlineData("Monday", 9, 9)]
    [InlineData("Friday", 15, 11)]
    [InlineData("1", 10, 11)]
    [InlineData("Monday, Tuesday", 10, 11)]
    [InlineData("Holiday", 10, 11)]
    public void AC05_InvalidTimeSlot_ShouldFail(string day, int start, int end)
    {
        var result = ExperienceTimeSlot.Create(day, new TimeOnly(start, 0), new TimeOnly(end, 0));
        result.IsFailure.Should().BeTrue();
    }

    [Theory]
    [InlineData("Monday", 9, 12, true)]
    [InlineData("Monday", 9, 13, false)]
    [InlineData("Monday", 12, 14, false)]
    [InlineData("Monday", 13, 14, false)]
    [InlineData("Tuesday", 12, 14, true)]
    public void AC05_CheckOverlapWithinEachDay(string day, int start, int end, bool valid)
    {
        var first = ExperienceTimeSlot.Create("Monday", new TimeOnly(12, 0), new TimeOnly(14, 0));
        var second = ExperienceTimeSlot.Create(day, new TimeOnly(start, 0), new TimeOnly(end, 0));

        var result = ExperienceProposal.Create(Guid.NewGuid(), Guid.NewGuid(), "owner",
            "Tour", "Museum visit", 43, 11, timeSlots: new[] { first.Value!, second.Value! });

        result.IsSuccess.Should().Be(valid);
    }

    [Fact]
    public void AC05_TimeSlots_ShouldUsePostgreSqlMicrosecondPrecision()
    {
        var start = new TimeOnly(9, 0);
        ExperienceTimeSlot.Create("Monday", start, start.Add(TimeSpan.FromTicks(1)))
            .IsFailure.Should().BeTrue();

        var slot = ExperienceTimeSlot.Create("Monday", start.Add(TimeSpan.FromTicks(1)), start.AddMinutes(1));
        slot.Value!.StartTime.Should().Be(start);
    }

    [Fact]
    public void AC10_OnlyAnEffectiveValidPriceChange_ShouldResetApproval()
    {
        var proposal = ExperienceProposal.Create(Guid.NewGuid(), Guid.NewGuid(), "owner",
            "Tour", "Museum visit", 43, 11, ExperiencePricingType.Paid, 10m).Value!;
        proposal.TransitionTo(new ApprovedProposalState());

        proposal.UpdatePrice(ExperiencePricingType.Paid, -1m).IsFailure.Should().BeTrue();
        proposal.Price.Should().Be(10m);
        proposal.UpdatePrice(ExperiencePricingType.Paid, 10m).IsSuccess.Should().BeTrue();
        proposal.State.IsSelectableByTourist.Should().BeTrue();

        proposal.UpdatePrice(ExperiencePricingType.Free, null).IsSuccess.Should().BeTrue();
        proposal.Price.Should().Be(0m);
        proposal.Status.Should().Be(ProposalStatus.PendingApproval);
        proposal.State.IsSelectableByTourist.Should().BeFalse();
    }
}
