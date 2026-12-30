using Application.DTOs.Requests;
using Application.Services;
using Domain.Entities;
using Domain.States;
using FluentAssertions;
using Xunit;

namespace Domain.Tests;

public class US08_ProposalCopyServiceTests
{
    private readonly InMemoryItineraryRepository _repository = new();
    private readonly InMemoryExperienceProposalRepository _proposalRepository;
    private readonly InMemoryExperiencePackageRepository _packageRepository;
    private readonly ExperienceProposalService _service;
    private readonly Itinerary _source = CreateOpenItinerary("Source");
    private readonly Itinerary _target = CreateOpenItinerary("Target");
    private readonly ExperienceProposal _original;
    private Guid TargetSegmentId => _target.Segments.First().Id;

    public US08_ProposalCopyServiceTests()
    {
        _proposalRepository = new InMemoryExperienceProposalRepository(_repository);
        _packageRepository = new InMemoryExperiencePackageRepository(_repository, _proposalRepository);
        _service = new ExperienceProposalService(_repository, _proposalRepository, _packageRepository);
        _repository.Items.AddRange(new[] { _source, _target });
        var slot = ExperienceTimeSlot.Create("Tuesday", new TimeOnly(9, 0), new TimeOnly(11, 0)).Value!;
        _original = ExperienceProposal.Create(_source.Id, _source.Segments.First().Id, "owner",
            "Museum tour", "Guided visit", 43, 11, ExperiencePricingType.Paid, 20m, 60,
            timeSlots: new[] { slot }).Value!;
        _proposalRepository.Items.Add(_original);
    }

    private IEnumerable<ExperienceProposal> ProposalsFor(Guid itineraryId) =>
        _proposalRepository.Items.Where(p => p.ItineraryId == itineraryId);

    [Theory]
    [InlineData(ProposalStatus.PendingApproval)]
    [InlineData(ProposalStatus.Approved)]
    [InlineData(ProposalStatus.Rejected)]
    [InlineData(ProposalStatus.Withdrawn)]
    public async Task AC01_AC03_OwnerCanCopyAnyStateToAnotherItinerary(ProposalStatus status)
    {
        _original.TransitionTo(status switch
        {
            ProposalStatus.Approved => new ApprovedProposalState(),
            ProposalStatus.Rejected => new RejectedProposalState(),
            ProposalStatus.Withdrawn => new WithdrawnProposalState(),
            _ => new PendingApprovalProposalState()
        });
        _source.CloseParticipation("editor");

        var result = await _service.CopyProposalAsync(_source.Id, _original.Id,
            _target.Id, TargetSegmentId, new(), "owner");

        result.IsSuccess.Should().BeTrue();
        var copy = ProposalsFor(_target.Id).Single();
        copy.Id.Should().NotBe(_original.Id);
        copy.OperatorId.Should().Be("owner");
        copy.ItineraryId.Should().Be(_target.Id);
        copy.SegmentId.Should().Be(TargetSegmentId);
        copy.Status.Should().Be(ProposalStatus.PendingApproval);
        copy.State.IsSelectableByTourist.Should().BeFalse();
        copy.Title.Should().Be(_original.Title);
        copy.Description.Should().Be(_original.Description);
        copy.Latitude.Should().Be(_original.Latitude);
        copy.Longitude.Should().Be(_original.Longitude);
        copy.PricingType.Should().Be(_original.PricingType);
        copy.Price.Should().Be(_original.Price);
        copy.DurationMinutes.Should().Be(_original.DurationMinutes);
        copy.TimeSlots.Should().BeEquivalentTo(_original.TimeSlots, options => options
            .Excluding(s => s.Id).Excluding(s => s.ProposalId));
        _original.Status.Should().Be(status);
        ProposalsFor(_source.Id).Should().ContainSingle();
        _proposalRepository.SaveCount.Should().Be(1);
    }

    [Fact]
    public async Task AC01_AC02_AnotherSegmentOfSameItinerary_ShouldKeepUneditedFields()
    {
        var other = _source.Segments.Single(s => s.Id != _original.SegmentId);
        var result = await _service.CopyProposalAsync(_source.Id, _original.Id, _source.Id,
            other.Id, new() { Title = "Evening tour" }, "owner");

        result.IsSuccess.Should().BeTrue();
        ProposalsFor(_source.Id).Should().HaveCount(2);
        var copy = ProposalsFor(_source.Id).Single(p => p.SegmentId == other.Id);
        copy.Title.Should().Be("Evening tour");
        copy.Price.Should().Be(20m);
        copy.DurationMinutes.Should().Be(60);
        copy.TimeSlots.Should().ContainSingle();
        _original.Title.Should().Be("Museum tour");
    }

    [Fact]
    public async Task AC02_OperatorCanEditAllFieldsBeforeSubmission()
    {
        var edits = new CopyExperienceProposalRequest
        {
            Title = "Boat tour", Description = "River trip", Latitude = 45, Longitude = 9,
            PricingType = "Paid", Price = 30m, DurationMinutes = 90,
            TimeSlots = new[] { new ExperienceTimeSlotRequest("Friday", new TimeOnly(10, 0), new TimeOnly(12, 0)) }
        };

        var result = await _service.CopyProposalAsync(_source.Id, _original.Id,
            _target.Id, TargetSegmentId, edits, "owner");

        result.IsSuccess.Should().BeTrue();
        var copy = ProposalsFor(_target.Id).Single();
        copy.Title.Should().Be("Boat tour");
        copy.Description.Should().Be("River trip");
        copy.Latitude.Should().Be(45);
        copy.Longitude.Should().Be(9);
        copy.PricingType.Should().Be(ExperiencePricingType.Paid);
        copy.Price.Should().Be(30m);
        copy.DurationMinutes.Should().Be(90);
        var slot = copy.TimeSlots.Single();
        slot.Day.Should().Be(DayOfWeek.Friday);
        slot.StartTime.Should().Be(new TimeOnly(10, 0));
        slot.EndTime.Should().Be(new TimeOnly(12, 0));
        _original.Title.Should().Be("Museum tour");
        _original.Description.Should().Be("Guided visit");
        _original.Latitude.Should().Be(43);
        _original.Longitude.Should().Be(11);
        _original.Price.Should().Be(20m);
        _original.DurationMinutes.Should().Be(60);
        _original.TimeSlots.Single().Day.Should().Be(DayOfWeek.Tuesday);
    }

    public static IEnumerable<object[]> InvalidEdits()
    {
        var slot = new ExperienceTimeSlotRequest("Monday", new TimeOnly(9, 0), new TimeOnly(11, 0));
        foreach (var edit in new CopyExperienceProposalRequest[]
        {
            new() { Title = null }, new() { Description = null }, new() { Title = " " },
            new() { Latitude = 91 }, new() { Longitude = 181 }, new() { Latitude = null },
            new() { Price = 0 }, new() { Price = null }, new() { PricingType = "Invalid" },
            new() { DurationMinutes = 0 },
            new() { TimeSlots = new[] { slot with { EndTime = new TimeOnly(8, 0) } } },
            new() { TimeSlots = new[] { slot, slot with { StartTime = new TimeOnly(10, 0) } } }
        })
            yield return new object[] { edit };
    }

    [Theory]
    [MemberData(nameof(InvalidEdits))]
    public async Task AC02_InvalidEdits_ShouldFailUS07Validation(CopyExperienceProposalRequest edit)
    {
        var result = await _service.CopyProposalAsync(_source.Id, _original.Id,
            _target.Id, TargetSegmentId, edit, "owner");

        result.IsFailure.Should().BeTrue();
        result.Errors.Should().NotBeEmpty();
        ProposalsFor(_target.Id).Should().BeEmpty();
        _proposalRepository.SaveCount.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AC04_SameSegment_ShouldAlwaysExplainRejection(bool closed)
    {
        if (closed)
            _source.CloseParticipation("editor");

        var result = await _service.CopyProposalAsync(_source.Id, _original.Id,
            _source.Id, _original.SegmentId, new(), "owner");

        result.Errors.Should().Contain("A proposal cannot be copied to the same segment as the original proposal.");
        ProposalsFor(_source.Id).Should().ContainSingle();
        _proposalRepository.SaveCount.Should().Be(0);
    }

    [Theory]
    [InlineData(" ", "Authenticated operator is required.")]
    [InlineData("other", "Only the proposal owner can copy it.")]
    public async Task AC05_OnlyOwnerCanCopy(string operatorId, string error)
    {
        var result = await _service.CopyProposalAsync(_source.Id, _original.Id,
            _target.Id, TargetSegmentId, new(), operatorId);

        result.Errors.Should().Contain(error);
        ProposalsFor(_target.Id).Should().BeEmpty();
        _proposalRepository.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task AC05_MissingSegment_ShouldRejectCopy()
    {
        var result = await _service.CopyProposalAsync(_source.Id, _original.Id,
            _target.Id, Guid.NewGuid(), new(), "owner");

        result.Errors.Should().Contain("The specified segment does not belong to this itinerary.");
        ProposalsFor(_target.Id).Should().BeEmpty();
        _proposalRepository.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task AC05_ClosedTarget_ShouldRejectCopy()
    {
        _target.CloseParticipation("editor");
        var result = await _service.CopyProposalAsync(_source.Id, _original.Id,
            _target.Id, TargetSegmentId, new(), "owner");

        result.Errors.Should().Contain(ClosedParticipationState.ClosedProposalRejectionMessage);
        _proposalRepository.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task AC06_CopyShouldKeepSourceAndTimestampButRemainIndependent()
    {
        var before = DateTime.UtcNow;
        var result = await _service.CopyProposalAsync(_source.Id, _original.Id,
            _target.Id, TargetSegmentId, new(), "owner");

        result.IsSuccess.Should().BeTrue();
        var copy = ProposalsFor(_target.Id).Single();
        copy.SourceProposalId.Should().Be(_original.Id);
        copy.CopiedAtUtc!.Value.Kind.Should().Be(DateTimeKind.Utc);
        copy.CopiedAtUtc.Value.Should().BeOnOrAfter(before).And.BeOnOrBefore(DateTime.UtcNow);
        copy.TimeSlots.Single().Id.Should().NotBe(_original.TimeSlots.Single().Id);
        copy.UpdatePrice(ExperiencePricingType.Paid, 35m).IsSuccess.Should().BeTrue();
        _original.Price.Should().Be(20m);
        _original.TransitionTo(new WithdrawnProposalState());
        copy.Status.Should().Be(ProposalStatus.PendingApproval);
        copy.Price.Should().Be(35m);
    }

    private static Itinerary CreateOpenItinerary(string title)
    {
        var itinerary = Itinerary.CreateDraft(title, "Nature", "Route", "Italy", "editor").Value!;
        itinerary.AddStop("First", "Start", 41, 12);
        itinerary.AddStop("Second", "Middle", 42, 13);
        itinerary.AddStop("Third", "End", 43, 14);
        itinerary.Publish();
        itinerary.OpenParticipation("editor");
        return itinerary;
    }
}
