using Application.DTOs.Requests;
using Application.Services;
using Domain.Entities;
using Domain.States;
using FluentAssertions;
using Xunit;

namespace Domain.Tests;

public class US11_CancellationDeadlineServiceTests
{
    private readonly InMemoryItineraryRepository _repository = new();
    private readonly ItineraryService _service;
    private readonly Itinerary _itinerary;
    private readonly ExperienceProposal _proposal;

    public US11_CancellationDeadlineServiceTests()
    {
        _itinerary = Itinerary.CreateDraft("Trail", "Nature", "Route", "Italy", "editor").Value!;
        _itinerary.AddStop("First", "Start", 41, 12);
        _itinerary.AddStop("Second", "Middle", 42, 13);
        _itinerary.AddStop("Third", "End", 43, 14);
        _itinerary.Publish();
        _itinerary.OpenParticipation("editor");
        _proposal = _itinerary.SubmitProposal(_itinerary.Segments.First().Id, "owner",
            "Tour", "Museum visit", 43, 11, cancellationDeadlineHours: 12).Value!;
        _repository.Items.Add(_itinerary);
        _service = new ItineraryService(_repository);
    }

    [Fact]
    public async Task AC01_AC04_OwnerCanEditAnApprovedProposalAfterParticipationCloses()
    {
        _proposal.Approve();
        _itinerary.CloseParticipation("editor");

        var result = await _service.UpdateCancellationDeadlineAsync(_itinerary.Id, _proposal.Id, new(36), "owner");

        result.IsSuccess.Should().BeTrue();
        result.Value!.CancellationDeadlineHours.Should().Be(36);
        _proposal.Status.Should().Be(ProposalStatus.Approved);
        _repository.SaveCount.Should().Be(1);
    }

    [Theory]
    [InlineData("", 24)]
    [InlineData("other", 24)]
    [InlineData("other", null)]
    [InlineData("owner", -1)]
    public async Task AC02_AC07_InvalidOrUnauthorizedUpdates_ShouldNotSave(string caller, int? hours)
    {
        var result = await _service.UpdateCancellationDeadlineAsync(_itinerary.Id, _proposal.Id, new(hours), caller);

        result.IsFailure.Should().BeTrue();
        _proposal.CancellationDeadlineHours.Should().Be(12);
        _repository.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task AC01_AC03_CopyCanInheritOverrideOrClearTheDeadline()
    {
        var target = _itinerary.Segments.Single(s => s.Id != _proposal.SegmentId);
        var preview = await _service.GetProposalForCopyAsync(_itinerary.Id, _proposal.Id, "owner");
        preview.Value!.CancellationDeadlineHours.Should().Be(12);

        foreach (var (request, expected) in new (CopyExperienceProposalRequest, int?)[]
        {
            (new(), 12),
            (new() { CancellationDeadlineHours = 0 }, 0),
            (new() { CancellationDeadlineHours = null }, null)
        })
        {
            var result = await _service.CopyProposalAsync(_itinerary.Id, _proposal.Id,
                _itinerary.Id, target.Id, request, "owner");
            result.Value!.CancellationDeadlineHours.Should().Be(expected);
        }

        _proposal.CancellationDeadlineHours.Should().Be(12);
    }
}
