using Domain.Common;
using Domain.Entities;
using FluentAssertions;
using Xunit;

namespace Domain.Tests;

public class US12_PlannedVisitDomainTests
{
    private static readonly DateTimeOffset Start = new(2030, 1, 7, 9, 0, 0, TimeSpan.FromHours(2));

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(59, true)]
    [InlineData(60, false)]
    [InlineData(1440, false)]
    [InlineData(10080, true)]
    public void AC01_Slots_ShouldUseLocalDayAndTime(int minutes, bool allowed)
    {
        var slot = ExperienceTimeSlot.Create("Monday", new TimeOnly(9, 0), new TimeOnly(10, 0)).Value!;
        var result = PlannedVisit.Evaluate(Proposal(24, slot), Start.AddMinutes(minutes), Start.AddDays(-1));
        result.IsSuccess.Should().Be(allowed);
    }

    [Theory]
    [InlineData(-1, CancellationStatus.StillPossible)]
    [InlineData(0, CancellationStatus.StillPossible)]
    [InlineData(1, CancellationStatus.DeadlineExpired)]
    public void AC02_AC03_Expiry_ShouldBeInclusiveRegardlessOfOffset(int ticks, CancellationStatus expected)
    {
        var expiry = Start.AddHours(-24);
        var visit = PlannedVisit.Evaluate(Proposal(24), Start, expiry.ToUniversalTime().AddTicks(ticks)).Value!;
        visit.CancellationExpiry.Should().Be(expiry);
        visit.Status.Should().Be(expected);
        PlannedVisit.HasExpired(Proposal(24), Start, expiry.AddTicks(ticks))
            .Should().Be(expected == CancellationStatus.DeadlineExpired);
    }

    [Fact]
    public void AC02_ZeroHours_ShouldAllowCancellationAtStart()
    {
        var visit = PlannedVisit.Evaluate(Proposal(0), Start, Start).Value!;
        visit.CancellationExpiry.Should().Be(Start);
        visit.Status.Should().Be(CancellationStatus.StillPossible);
    }

    [Fact]
    public void AC02_NoDeadline_ShouldAlwaysAllowCancellationWithOrWithoutADate()
    {
        foreach (var date in new DateTimeOffset?[] { null, Start })
        {
            var visit = PlannedVisit.Evaluate(Proposal(null), date, Start).Value!;
            visit.Status.Should().Be(CancellationStatus.StillPossible);
            visit.CancellationExpiry.Should().BeNull();
        }
    }

    [Fact]
    public void AC02_UnrepresentableExpiry_ShouldReturnValidationError()
    {
        PlannedVisit.Evaluate(Proposal(int.MaxValue), Start, Start).IsFailure.Should().BeTrue();
    }

    [Fact]
    public void AC05_DeadlineBeforeCalendarStart_ShouldStillAllowDeselectionWithWarning()
    {
        PlannedVisit.HasExpired(Proposal(int.MaxValue), Start, Start.AddDays(-1)).Should().BeTrue();
    }

    [Fact]
    public void AC05_AC06_PastVisit_ShouldAllowRemovalOnly()
    {
        var proposal = Proposal(0);
        var now = Start.AddTicks(1);
        PlannedVisit.Evaluate(proposal, Start, now).IsFailure.Should().BeTrue();
        PlannedVisit.HasExpired(proposal, Start, now).Should().BeTrue();
        PlannedVisit.HasExpired(Proposal(null), Start, now).Should().BeFalse();
    }

    private static ExperienceProposal Proposal(int? hours, params ExperienceTimeSlot[] slots) =>
        ExperienceProposal.Create(Guid.NewGuid(), Guid.NewGuid(), "owner", "Tour", "Museum visit",
            43, 11, timeSlots: slots, cancellationDeadlineHours: hours).Value!;
}
