
using Application.DTOs.Requests;
using Application.DTOs.Responses;
using Application.Interfaces;
using Application.Services;
using Domain.Common;
using Domain.Entities;
using Domain.States;
using FluentAssertions;
using Xunit;

namespace Domain.Tests;

public class US12_PlannedVisitServiceTests
{
    private sealed class TestClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() =>
            new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);
    }

    // These tests do not exercise rating operations.
    private sealed class TestRatingService : IExperienceRatingService
    {
        public Task<Result<ExperienceRatingResponse>> CreateOrUpdateRatingAsync(
            Guid itineraryId,
            Guid experienceProposalId,
            Guid sessionId,
            CreateExperienceRatingRequest request,
            CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<Result<bool>> DeleteRatingAsync(
            Guid experienceProposalId,
            Guid sessionId,
            CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<Result<ExperienceRatingSummaryResponse>> GetRatingSummaryAsync(
            Guid experienceProposalId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Result<ExperienceRatingSummaryResponse>.Success(
                    new ExperienceRatingSummaryResponse(
                        experienceProposalId,
                        null,
                        0)));
        }

        public Task<Result<ExperienceRatingResponse>> HideCommentAsync(
            Guid itineraryId,
            Guid experienceProposalId,
            Guid ratingId,
            string authenticatedEditorId,
            string reason,
            CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }

    // These tests use segments with ranking disabled.
    private sealed class TestRankingService : IExperienceRankingService
    {
        public Task<Result<IReadOnlyList<ExperienceRankingItemResponse>>> GetSegmentRankingAsync(
            Guid itineraryId,
            Guid segmentId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Result<IReadOnlyList<ExperienceRankingItemResponse>>.Success(
                    Array.Empty<ExperienceRankingItemResponse>()));
        }
    }

    private readonly InMemoryItineraryRepository _repository = new();
    private readonly InMemoryExperienceProposalRepository _proposalRepository;
    private readonly InMemoryExperiencePackageRepository _packageRepository;

    private readonly Itinerary _itinerary =
        Itinerary.CreateDraft("Trail", "Nature", "Route", "Italy", "editor").Value!;

    private readonly PublicCatalogService _service;
    private readonly ExperienceProposal _tour;
    private readonly DateTimeOffset _now = new TestClock().GetUtcNow();

    public US12_PlannedVisitServiceTests()
    {
        _proposalRepository = new InMemoryExperienceProposalRepository(_repository);

        _packageRepository = new InMemoryExperiencePackageRepository(
            _repository,
            _proposalRepository);

        _itinerary.AddStop("First", "Start", 41, 12);
        _itinerary.AddStop("Second", "End", 42, 13);
        _itinerary.Publish();
        _itinerary.OpenParticipation("editor");

        _repository.Items.Add(_itinerary);

        _tour = AddExperience("Tour");

        _service = new PublicCatalogService(
            _repository,
            _proposalRepository,
            _packageRepository,
            new TestRatingService(),
            new TestRankingService(),
            new TestClock());
    }

    [Fact]
    public async Task AC04_AC06_AC07_ChangingAndRemovingTheDate_ShouldRecalculateWithoutSaving()
    {
        foreach (var hours in new[] { 48, 12 })
        {
            var date = _now.AddHours(hours);

            var result = await _service.EvaluatePersonalizationSummaryAsync(
                _itinerary.Id,
                new(new[] { _tour.Id }, PlannedVisits: new[]
                {
                    new PlannedVisitRequest(_tour.Id, date)
                }));

            var experience = result.Value!.SelectedExperiences.Single();

            experience.PlannedDateTime.Should().Be(date);
            experience.CancellationExpiry.Should().Be(date.AddHours(-24));

            experience.CancellationStatus.Should().Be(
                hours == 48
                    ? "Cancellation still possible"
                    : "Cancellation deadline expired");

            result.Value.TotalCostPerPerson.Should().Be(20m);
        }

        var cleared = await _service.EvaluatePersonalizationSummaryAsync(
            _itinerary.Id,
            new(new[] { _tour.Id }));

        var unplanned = cleared.Value!.SelectedExperiences.Single();

        unplanned.PlannedDateTime.Should().BeNull();
        unplanned.CancellationExpiry.Should().BeNull();
        unplanned.CancellationStatus.Should().BeNull();

        _repository.SaveCount.Should().Be(0);
    }

    [Theory]
    [InlineData(12, 1)]
    [InlineData(24, 0)]
    [InlineData(48, 0)]
    public async Task AC05_Deselection_ShouldWarnOnlyAfterExpiry(
        int hours,
        int warningCount)
    {
        var visit = new PlannedVisitRequest(
            _tour.Id,
            _now.AddHours(hours));

        var result = await _service.EvaluatePersonalizationSummaryAsync(
            _itinerary.Id,
            new(DeselectedVisits: new[] { visit }));

        result.Value!.CancellationWarnings.Should().HaveCount(warningCount);
        result.Value.SelectedExperiences.Should().BeEmpty();
        result.Value.TotalCostPerPerson.Should().Be(0);

        _repository.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task AC01_InvalidOrConflictingVisitReferences_ShouldFail()
    {
        var ids = new[] { _tour.Id };
        var visit = new PlannedVisitRequest(_tour.Id, _now);

        foreach (var request in new EvaluatePersonalizationSummaryRequest[]
        {
            new(PlannedVisits: new[] { visit }),
            new(ids, PlannedVisits: new[] { visit, visit }),
            new(ids, PlannedVisits: new PlannedVisitRequest?[] { null }),
            new(ids, DeselectedVisits: new[] { visit }),
            new(DeselectedVisits: new[] { visit, visit }),
            new(DeselectedVisits: new[]
            {
                visit with { ExperienceId = Guid.NewGuid() }
            })
        })
        {
            var result = await _service.EvaluatePersonalizationSummaryAsync(
                _itinerary.Id,
                request);

            result.IsFailure.Should().BeTrue();
        }
    }

    [Fact]
    public async Task AC01_EmptyExperienceIds_ShouldFailAsInvalidSelection()
    {
        var emptyVisit = new PlannedVisitRequest(Guid.Empty, _now);

        var result = await _service.EvaluatePersonalizationSummaryAsync(
            _itinerary.Id,
            new(new[] { _tour.Id }, PlannedVisits: new[]
            {
                emptyVisit,
                emptyVisit
            }));

        result.IsFailure.Should().BeTrue();

        result.Errors.Should().Contain(
            "Each planned visit must reference a selected experience.");

        var deselectedEmpty = await _service.EvaluatePersonalizationSummaryAsync(
            _itinerary.Id,
            new(DeselectedVisits: new[] { emptyVisit }));

        deselectedEmpty.IsFailure.Should().BeTrue();

        deselectedEmpty.Errors.Should().Contain(
            "Each deselected visit must reference a distinct experience on this itinerary outside the selection.");
    }

    [Fact]
    public async Task AC04_AC05_DroppedPackageItemInBothPlannedAndDeselected_ShouldFail()
    {
        var lunch = AddExperience("Lunch");
        var walk = AddExperience("Walk");

        var package = CreatePackage(lunch);

        package.RequestModification(
            null,
            30m,
            new[] { _tour, walk },
            _proposalRepository.Items).IsSuccess.Should().BeTrue();

        var version = package.Versions.Single(v => v.VersionNumber == 2);

        package.ApproveVersion(
            version.Id,
            "editor",
            _proposalRepository.Items).IsSuccess.Should().BeTrue();

        var date = _now.AddDays(2);
        var lunchVisit = new PlannedVisitRequest(lunch.Id, date);

        var result = await _service.EvaluatePersonalizationSummaryAsync(
            _itinerary.Id,
            new(
                SelectedPackages: new[]
                {
                    new SelectedPackageItemRequest(package.Id, 1)
                },
                PlannedVisits: new[] { lunchVisit },
                DeselectedVisits: new[] { lunchVisit }));

        result.IsFailure.Should().BeTrue();

        result.Errors.Should().Contain(
            "Each deselected visit must reference a distinct experience on this itinerary outside the selection.");
    }

    [Fact]
    public async Task AC04_ModifiedPackage_ShouldKeepVisitWhenItAbsorbsAnIndividualExperience()
    {
        var first = AddExperience("Walk");
        var second = AddExperience("Lunch");

        var package = ExperiencePackage.Create(
            _itinerary.Id,
            first.SegmentId,
            "owner",
            "Combo",
            35m,
            new[] { first, second }).Value!;

        package.ApproveVersion(
            package.CurrentVersion.Id,
            "editor",
            _proposalRepository.Items).IsSuccess.Should().BeTrue();

        package.RequestModification(
            null,
            30m,
            new[] { first, _tour },
            _proposalRepository.Items).IsSuccess.Should().BeTrue();

        var version = package.Versions.Single(v => v.VersionNumber == 2);

        package.ApproveVersion(
            version.Id,
            "editor",
            _proposalRepository.Items).IsSuccess.Should().BeTrue();

        _packageRepository.Items.Add(package);

        var date = _now.AddDays(2);

        var result = await _service.EvaluatePersonalizationSummaryAsync(
            _itinerary.Id,
            new(
                new[] { _tour.Id },
                new[] { new SelectedPackageItemRequest(package.Id, 1) },
                new[] { new PlannedVisitRequest(_tour.Id, date) }));

        result.Value!.SelectedExperiences.Should().BeEmpty();

        result.Value.AutoRemovedExperiences.Should()
            .ContainSingle(x => x.ExperienceId == _tour.Id);

        var selected = result.Value.SelectedPackages.Single();

        selected.IsModified.Should().BeTrue();

        selected.IncludedExperiences
            .Single(e => e.Id == _tour.Id)
            .PlannedDateTime.Should().Be(date);

        result.Value.TotalCostPerPerson.Should().Be(30m);
    }

    [Fact]
    public async Task AC04_ModifiedPackage_ShouldDropOnlyVisitsRemovedFromTheSelectedVersion()
    {
        var lunch = AddExperience("Lunch");
        var walk = AddExperience("Walk");

        var package = CreatePackage(lunch);

        package.RequestModification(
            null,
            30m,
            new[] { _tour, walk },
            _proposalRepository.Items).IsSuccess.Should().BeTrue();

        var version = package.Versions.Single(v => v.VersionNumber == 2);

        package.ApproveVersion(
            version.Id,
            "editor",
            _proposalRepository.Items).IsSuccess.Should().BeTrue();

        var date = _now.AddDays(2);

        var request = new EvaluatePersonalizationSummaryRequest(
            SelectedPackages: new[]
            {
                new SelectedPackageItemRequest(package.Id, 1)
            },
            PlannedVisits: new[]
            {
                new PlannedVisitRequest(_tour.Id, date),
                new PlannedVisitRequest(lunch.Id, date)
            });

        var result = await _service.EvaluatePersonalizationSummaryAsync(
            _itinerary.Id,
            request);

        result.IsSuccess.Should().BeTrue();

        var selected = result.Value!.SelectedPackages.Single();

        selected.IsModified.Should().BeTrue();
        selected.PreviousPrice.Should().Be(35m);

        selected.IncludedExperiences.Should()
            .NotContain(e => e.Id == lunch.Id);

        selected.IncludedExperiences
            .Single(e => e.Id == _tour.Id)
            .PlannedDateTime.Should().Be(date);

        selected.IncludedExperiences
            .Single(e => e.Id == walk.Id)
            .PlannedDateTime.Should().BeNull();

        result.Value.TotalCostPerPerson.Should().Be(30m);

        // A date for lunch is unrelated if the tourist started with version 2.
        var current = request with
        {
            SelectedPackages = new[]
            {
                new SelectedPackageItemRequest(package.Id, 2)
            }
        };

        (await _service.EvaluatePersonalizationSummaryAsync(
            _itinerary.Id,
            current)).IsFailure.Should().BeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AC04_UnavailablePackage_ShouldKeepVisitsStillSelectedSeparately(
        bool withdrawPackage)
    {
        var lunch = AddExperience("Lunch");
        var package = CreatePackage(lunch);

        if (withdrawPackage)
        {
            package.Withdraw("owner").IsSuccess.Should().BeTrue();
        }
        else
        {
            lunch.UpdatePrice(ExperiencePricingType.Paid, 22m)
                .IsSuccess.Should().BeTrue();
        }

        var date = _now.AddDays(2);

        var request = new EvaluatePersonalizationSummaryRequest(
            new[] { _tour.Id },
            new[] { new SelectedPackageItemRequest(package.Id, 1) },
            new[]
            {
                new PlannedVisitRequest(_tour.Id, date),
                new PlannedVisitRequest(lunch.Id, date)
            });

        var result = await _service.EvaluatePersonalizationSummaryAsync(
            _itinerary.Id,
            request);

        result.IsSuccess.Should().BeTrue();

        result.Value!.UnavailablePackages.Should()
            .ContainSingle(p => p.PackageId == package.Id);

        result.Value.SelectedExperiences
            .Single()
            .PlannedDateTime.Should().Be(date);

        result.Value.TotalCostPerPerson.Should().Be(20m);

        var unrelated = request with
        {
            PlannedVisits = new[]
            {
                new PlannedVisitRequest(AddExperience("Walk").Id, date)
            }
        };

        (await _service.EvaluatePersonalizationSummaryAsync(
            _itinerary.Id,
            unrelated)).IsFailure.Should().BeTrue();
    }

    private ExperiencePackage CreatePackage(ExperienceProposal lunch)
    {
        var package = ExperiencePackage.Create(
            _itinerary.Id,
            _tour.SegmentId,
            "owner",
            "Combo",
            35m,
            new[] { _tour, lunch }).Value!;

        package.ApproveVersion(
            package.CurrentVersion.Id,
            "editor",
            _proposalRepository.Items).IsSuccess.Should().BeTrue();

        _packageRepository.Items.Add(package);

        return package;
    }

    private ExperienceProposal AddExperience(string title)
    {
        var proposal = ExperienceProposal.Create(
            _itinerary.Id,
            _itinerary.Segments.Single().Id,
            "owner",
            title,
            "Visit",
            43,
            11,
            ExperiencePricingType.Paid,
            20m,
            cancellationDeadlineHours: 24).Value!;

        proposal.Approve();
        _proposalRepository.Items.Add(proposal);

        return proposal;
    }
}
