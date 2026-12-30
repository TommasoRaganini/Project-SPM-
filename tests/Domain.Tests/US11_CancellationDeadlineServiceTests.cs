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
    private readonly InMemoryExperienceProposalRepository _proposalRepository;
    private readonly InMemoryExperiencePackageRepository _packageRepository;
    private readonly ExperienceProposalService _service;
    private readonly Itinerary _itinerary;
    private readonly ExperienceProposal _proposal;

    public US11_CancellationDeadlineServiceTests()
    {
        _proposalRepository = new InMemoryExperienceProposalRepository(_repository);
        _packageRepository = new InMemoryExperiencePackageRepository(_repository, _proposalRepository);
        _itinerary = Itinerary.CreateDraft("Trail", "Nature", "Route", "Italy", "editor").Value!;
        _itinerary.AddStop("First", "Start", 41, 12);
        _itinerary.AddStop("Second", "Middle", 42, 13);
        _itinerary.AddStop("Third", "End", 43, 14);
        _itinerary.Publish();
        _itinerary.OpenParticipation("editor");
        _proposal = ExperienceProposal.Create(_itinerary.Id, _itinerary.Segments.First().Id, "owner",
            "Tour", "Museum visit", 43, 11, cancellationDeadlineHours: 12).Value!;
        _repository.Items.Add(_itinerary);
        _proposalRepository.Items.Add(_proposal);
        _service = new ExperienceProposalService(_repository, _proposalRepository, _packageRepository);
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
        _proposalRepository.SaveCount.Should().Be(1);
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
        _proposalRepository.SaveCount.Should().Be(0);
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

    [Fact]
    public async Task AC01_AC07_UnknownItineraryOrNullRequest_ShouldFailWithoutSaving()
    {
        var unknownItinerary = await _service.UpdateCancellationDeadlineAsync(
            Guid.NewGuid(), _proposal.Id, new(24), "owner");
        unknownItinerary.IsFailure.Should().BeTrue();
        unknownItinerary.Errors.Should().Contain("Itinerary not found.");

        var nullPayload = await _service.UpdateCancellationDeadlineAsync(
            _itinerary.Id, _proposal.Id, null, "owner");
        nullPayload.IsFailure.Should().BeTrue();
        nullPayload.Errors.Should().Contain("Cancellation deadline payload is required.");

        var missingOperator = await _service.UpdateCancellationDeadlineAsync(
            _itinerary.Id, _proposal.Id, null, "");
        missingOperator.IsFailure.Should().BeTrue();
        missingOperator.Errors.Should().Contain("Authenticated operator is required.");

        _proposalRepository.SaveCount.Should().Be(0);
    }

    [Theory]
    [InlineData(ProposalStatus.Rejected)]
    [InlineData(ProposalStatus.Withdrawn)]
    public async Task AC04_NonEditableProposalViaService_ShouldFailWithoutSaving(ProposalStatus status)
    {
        _proposal.TransitionTo(status == ProposalStatus.Rejected
            ? new RejectedProposalState()
            : new WithdrawnProposalState());

        var result = await _service.UpdateCancellationDeadlineAsync(_itinerary.Id, _proposal.Id, new(24), "owner");

        result.IsFailure.Should().BeTrue();
        result.Errors.Should().Contain("The proposal cannot be modified in its current state.");
        _proposal.CancellationDeadlineHours.Should().Be(12);
        _proposal.Status.Should().Be(status);
        _proposalRepository.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task AC02_CopyWithNegativeDeadline_ShouldFailWithoutCreatingProposal()
    {
        var target = _itinerary.Segments.Single(s => s.Id != _proposal.SegmentId);
        var initialCount = _proposalRepository.Items.Count;

        var result = await _service.CopyProposalAsync(
            _itinerary.Id,
            _proposal.Id,
            _itinerary.Id,
            target.Id,
            new CopyExperienceProposalRequest { CancellationDeadlineHours = -1 },
            "owner");

        result.IsFailure.Should().BeTrue();
        result.Errors.Should().Contain("CancellationDeadlineHours must be a non-negative integer.");
        _proposalRepository.Items.Should().HaveCount(initialCount);
        _proposalRepository.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task AC05_PackageResponses_ShouldExposeUpdatedCancellationDeadline()
    {
        _proposal.Approve();
        var second = ExperienceProposal.Create(_itinerary.Id, _proposal.SegmentId, "owner", "Lunch", "Local cuisine",
            43, 11, ExperiencePricingType.Paid, 25m).Value!;
        second.Approve();
        _proposalRepository.Items.Add(second);

        var package = ExperiencePackage.Create(_itinerary.Id, _proposal.SegmentId, "owner", "Combo", 15m,
            new[] { _proposal, second }).Value!;
        package.ApproveVersion(package.CurrentVersion.Id, "editor", _proposalRepository.Items);
        _packageRepository.Items.Add(package);

        var packageService = new ExperiencePackageService(_repository, _proposalRepository, _packageRepository);

        foreach (var hours in new int?[] { 12, 0, null })
        {
            var update = await _service.UpdateCancellationDeadlineAsync(_itinerary.Id, _proposal.Id, new(hours), "owner");
            update.IsSuccess.Should().BeTrue();

            var ownerPackage = await packageService.GetOperatorPackageByIdAsync(_itinerary.Id, package.Id, "owner");
            ownerPackage.IsSuccess.Should().BeTrue();
            ownerPackage.Value!.IncludedExperiences
                .Single(i => i.ProposalId == _proposal.Id)
                .CancellationDeadlineHours.Should().Be(hours);

            var moderation = await packageService.GetPackagesForModerationAsync(_itinerary.Id, "editor");
            moderation.IsSuccess.Should().BeTrue();
            moderation.Value!.Single(p => p.Id == package.Id).IncludedExperiences
                .Single(i => i.ProposalId == _proposal.Id)
                .CancellationDeadlineHours.Should().Be(hours);
        }
    }
}
