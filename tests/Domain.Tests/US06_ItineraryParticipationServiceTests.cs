using Application.DTOs.Requests;
using Application.Services;
using Domain.Entities;
using Domain.States;
using FluentAssertions;
using Xunit;

namespace Domain.Tests;

public class US06_ItineraryParticipationServiceTests
{
    [Fact]
    public async Task AC01_OpenParticipationAsync_OnPublishedItinerary_ShouldPersistOpenStateAndExposeSegments()
    {
        // Arrange
        var (service, repository, itinerary) = await CreatePublishedSetupAsync();

        // Act
        var result = await service.OpenParticipationAsync(itinerary.Id, "editor-alpha");

        // Assert
        result.IsSuccess.Should().BeTrue("AC01: Authorized editor can open participation on a published itinerary");
        repository.SaveCount.Should().Be(1);
        result.Value!.ParticipationStatus.Should().Be("Open");
        result.Value.CanAcceptProposals.Should().BeTrue();
        result.Value.ItineraryStatus.Should().Be("Published");
        result.Value.Segments.Should().HaveCount(2);
        result.Value.Segments[0].Position.Should().Be(1);
        result.Value.Segments[0].FromStopName.Should().Be("Stop Alpha");
        result.Value.Segments[0].ToStopName.Should().Be("Stop Beta");
        result.Value.Segments[1].Position.Should().Be(2);
        result.Value.Segments[1].FromStopName.Should().Be("Stop Beta");
        result.Value.Segments[1].ToStopName.Should().Be("Stop Gamma");
    }

    [Fact]
    public async Task AC01_OpenParticipationAsync_OnDraftItinerary_ShouldFailAndNotPersist()
    {
        // Arrange
        var repository = new InMemoryItineraryRepository();
        var draft = Itinerary.CreateDraft(
            "Draft Route", "Nature", "Unpublished route", "Umbria", "editor-alpha").Value!;
        draft.AddStop("Stop 1", "Desc 1", 43.0, 12.0);
        draft.AddStop("Stop 2", "Desc 2", 43.1, 12.1);
        await repository.AddAsync(draft);

        var service = new ItineraryService(repository);

        // Act
        var result = await service.OpenParticipationAsync(draft.Id, "editor-alpha");

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Errors.Should().Contain("Participation can only be managed for published itineraries.");
        repository.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task AC02_WhenParticipationIsOpen_AuthenticatedOperatorCanDiscoverSegmentsAndSubmitProposals()
    {
        // Arrange
        var (service, repository, itinerary) = await CreatePublishedSetupAsync();
        await service.OpenParticipationAsync(itinerary.Id, "editor-alpha");

        // Act 1: Operator lists open itineraries and retrieves segment details
        var openItineraries = await service.GetOpenItinerariesForOperatorsAsync("operator-01");
        var detailedSegments = await service.GetDetailedSegmentsAsync(itinerary.Id);

        openItineraries.IsSuccess.Should().BeTrue();
        openItineraries.Value.Should().ContainSingle(i => i.Id == itinerary.Id);

        detailedSegments.IsSuccess.Should().BeTrue();
        var firstSegment = detailedSegments.Value![0];

        // Act 2: Operator submits a proposal referring to the first segment
        var submitRequest = new SubmitExperienceProposalRequest(
            "Lake Kayak Excursion",
            "Two-hour guided kayak experience along the scenic shore",
            45.92,
            9.22,
            PricingType: "Paid",
            Price: 40.00m,
            DurationMinutes: 120);

        var proposalRepository = new InMemoryExperienceProposalRepository(repository);
        var packageRepository = new InMemoryExperiencePackageRepository(repository, proposalRepository);
        var proposalService = new ExperienceProposalService(repository, proposalRepository, packageRepository);
        var proposalResult = await proposalService.SubmitProposalAsync(
            itinerary.Id,
            firstSegment.Id,
            submitRequest,
            "operator-01");

        // Assert
        proposalResult.IsSuccess.Should().BeTrue("AC02: Operators can submit proposals referring to segments of an Open itinerary");
        proposalRepository.SaveCount.Should().Be(1);
        proposalResult.Value!.ItineraryId.Should().Be(itinerary.Id);
        proposalResult.Value.SegmentId.Should().Be(firstSegment.Id);
        proposalResult.Value.OperatorId.Should().Be("operator-01");
        proposalResult.Value.Status.Should().Be("PendingApproval");
        proposalResult.Value.PricingType.Should().Be("Paid");
        proposalResult.Value.Price.Should().Be(40.00m);
        proposalResult.Value.IsSelectableByTourist.Should().BeFalse();
    }

    [Fact]
    public async Task AC03_SubmitProposalAsync_WhenParticipationIsClosed_ShouldRejectWithExplanatoryMessageAndNotSave()
    {
        // Arrange
        var (service, repository, itinerary) = await CreatePublishedSetupAsync();
        var segmentId = itinerary.GetOrderedSegments().First().Id;
        var request = new SubmitExperienceProposalRequest(
            "Artisan Workshop",
            "Traditional craft workshop",
            45.91,
            9.21,
            PricingType: "Free");

        // Act 1: Attempt submission while initially Closed
        var proposalRepository = new InMemoryExperienceProposalRepository(repository);
        var packageRepository = new InMemoryExperiencePackageRepository(repository, proposalRepository);
        var proposalService = new ExperienceProposalService(repository, proposalRepository, packageRepository);
        var initialAttempt = await proposalService.SubmitProposalAsync(
            itinerary.Id,
            segmentId,
            request,
            "operator-01");

        // Assert 1
        initialAttempt.IsFailure.Should().BeTrue("AC03: System must reject proposals when participation is Closed");
        initialAttempt.Errors.Should().Contain(ClosedParticipationState.ClosedProposalRejectionMessage);
        repository.SaveCount.Should().Be(0);

        // Act 2: Open, then Close participation via UpdateParticipationStatusAsync, then attempt submission
        await service.UpdateParticipationStatusAsync(
            itinerary.Id,
            new UpdateParticipationStatusRequest("Open"),
            "editor-alpha");
        await service.UpdateParticipationStatusAsync(
            itinerary.Id,
            new UpdateParticipationStatusRequest("Closed"),
            "editor-alpha");
        var savesAfterTransitions = repository.SaveCount;

        var afterCloseAttempt = await proposalService.SubmitProposalAsync(
            itinerary.Id,
            segmentId,
            request,
            "operator-01");

        // Assert 2
        afterCloseAttempt.IsFailure.Should().BeTrue();
        afterCloseAttempt.Errors.Should().Contain(ClosedParticipationState.ClosedProposalRejectionMessage);
        repository.SaveCount.Should().Be(savesAfterTransitions);
    }

    [Fact]
    public async Task AC04_OpeningAndClosingParticipation_ShouldKeepItineraryPublishedAndVisibleInPublicCatalog()
    {
        // Arrange
        var (service, repository, itinerary) = await CreatePublishedSetupAsync();
        var proposalRepository = new InMemoryExperienceProposalRepository(repository);
        var packageRepository = new InMemoryExperiencePackageRepository(repository, proposalRepository);
        var catalogService = new PublicCatalogService(repository, proposalRepository, packageRepository);

        // Act 1: Open participation
        var opened = await service.OpenParticipationAsync(itinerary.Id, "editor-alpha");
        var catalogWhileOpen = await catalogService.GetPublicCatalogAsync();
        var detailWhileOpen = await catalogService.GetPublishedItineraryByIdAsync(itinerary.Id);

        // Act 2: Close participation
        var closed = await service.CloseParticipationAsync(itinerary.Id, "editor-alpha");
        var catalogWhileClosed = await catalogService.GetPublicCatalogAsync();
        var detailWhileClosed = await catalogService.GetPublishedItineraryByIdAsync(itinerary.Id);

        // Assert
        opened.Value!.ItineraryStatus.Should().Be("Published");
        catalogWhileOpen.Items.Should().ContainSingle(i => i.Id == itinerary.Id && i.Status == "Published" && i.ParticipationStatus == "Open");
        detailWhileOpen.IsSuccess.Should().BeTrue();

        closed.Value!.ItineraryStatus.Should().Be("Published");
        catalogWhileClosed.Items.Should().ContainSingle(i => i.Id == itinerary.Id && i.Status == "Published" && i.ParticipationStatus == "Closed");
        detailWhileClosed.IsSuccess.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("another-editor")]
    public async Task AC05_ModifyOrReadHistory_ByUnauthorizedEditor_ShouldReturnFailureAndNotPersist(string callerEditorId)
    {
        // Arrange
        var (service, repository, itinerary) = await CreatePublishedSetupAsync();

        // Act
        var openAttempt = await service.OpenParticipationAsync(itinerary.Id, callerEditorId);
        var updateAttempt = await service.UpdateParticipationStatusAsync(
            itinerary.Id,
            new UpdateParticipationStatusRequest("Open"),
            callerEditorId);
        var historyAttempt = await service.GetParticipationHistoryAsync(itinerary.Id, callerEditorId);

        // Assert
        openAttempt.IsFailure.Should().BeTrue();
        openAttempt.Errors.Should().Contain("You are not authorized to modify participation for this itinerary.");

        updateAttempt.IsFailure.Should().BeTrue();
        updateAttempt.Errors.Should().Contain("You are not authorized to modify participation for this itinerary.");

        historyAttempt.IsFailure.Should().BeTrue();
        historyAttempt.Errors.Should().Contain("You are not authorized to access participation history for this itinerary.");

        repository.SaveCount.Should().Be(0);

        // Act 2: Authorized editor opens participation, unauthorized editor cannot close it
        await service.OpenParticipationAsync(itinerary.Id, "editor-alpha");
        var savesAfterOpen = repository.SaveCount;

        var closeAttempt = await service.CloseParticipationAsync(itinerary.Id, callerEditorId);
        closeAttempt.IsFailure.Should().BeTrue();
        closeAttempt.Errors.Should().Contain("You are not authorized to modify participation for this itinerary.");
        repository.SaveCount.Should().Be(savesAfterOpen);
        itinerary.ParticipationStatus.Should().Be(ParticipationStatus.Open);
    }

    [Fact]
    public async Task AC06_GetParticipationHistoryAsync_ShouldReturnEditorAndTimestampsForEveryChange()
    {
        // Arrange
        var (service, _, itinerary) = await CreatePublishedSetupAsync();
        var beforeChanges = DateTime.UtcNow;

        // Act
        await service.OpenParticipationAsync(itinerary.Id, "editor-alpha");
        await service.CloseParticipationAsync(itinerary.Id, "editor-alpha");
        await service.OpenParticipationAsync(itinerary.Id, "editor-alpha");

        var historyResult = await service.GetParticipationHistoryAsync(itinerary.Id, "editor-alpha");
        var publicParticipationView = await service.GetParticipationAsync(itinerary.Id, authenticatedEditorId: null);

        // Assert
        historyResult.IsSuccess.Should().BeTrue();
        var history = historyResult.Value!;
        history.Should().HaveCount(3, "AC06: Every state change must retain editor, date and time");

        history[0].EditorId.Should().Be("editor-alpha");
        history[0].PreviousStatus.Should().Be("Closed");
        history[0].NewStatus.Should().Be("Open");
        history[0].ChangedAtUtc.Should().BeOnOrAfter(beforeChanges);

        history[1].EditorId.Should().Be("editor-alpha");
        history[1].PreviousStatus.Should().Be("Open");
        history[1].NewStatus.Should().Be("Closed");
        history[1].ChangedAtUtc.Should().BeOnOrAfter(history[0].ChangedAtUtc);

        history[2].EditorId.Should().Be("editor-alpha");
        history[2].PreviousStatus.Should().Be("Closed");
        history[2].NewStatus.Should().Be("Open");
        history[2].ChangedAtUtc.Should().BeOnOrAfter(history[1].ChangedAtUtc);

        // Non-owner public/operator view exposes segments and open state without leaking internal editor history
        publicParticipationView.IsSuccess.Should().BeTrue();
        publicParticipationView.Value!.ParticipationStatus.Should().Be("Open");
        publicParticipationView.Value.Segments.Should().HaveCount(2);
        publicParticipationView.Value.History.Should().BeEmpty();
    }

    [Fact]
    public async Task EdgeCases_NotFoundAndUnauthenticatedOperator_ShouldReturnClearErrors()
    {
        var (service, repository, itinerary) = await CreatePublishedSetupAsync();
        await service.OpenParticipationAsync(itinerary.Id, "editor-alpha");
        var segmentId = itinerary.GetOrderedSegments().First().Id;
        var missingId = Guid.NewGuid();

        (await service.OpenParticipationAsync(missingId, "editor-alpha")).Errors
            .Should().Contain("Itinerary not found.");
        (await service.CloseParticipationAsync(missingId, "editor-alpha")).Errors
            .Should().Contain("Itinerary not found.");
        (await service.GetParticipationHistoryAsync(missingId, "editor-alpha")).Errors
            .Should().Contain("Itinerary not found.");
        (await service.UpdateParticipationStatusAsync(itinerary.Id, new UpdateParticipationStatusRequest("Invalid"), "editor-alpha")).Errors
            .Should().Contain("Participation status must be either 'Open' or 'Closed'.");
        (await service.UpdateParticipationStatusAsync(itinerary.Id, new UpdateParticipationStatusRequest("0"), "editor-alpha")).Errors
            .Should().Contain("Participation status must be either 'Open' or 'Closed'.");
        (await service.GetOpenItinerariesForOperatorsAsync("")).Errors
            .Should().Contain("Authentication as an economic operator is required.");
        var proposalRepository = new InMemoryExperienceProposalRepository(repository);
        var packageRepository = new InMemoryExperiencePackageRepository(repository, proposalRepository);
        var proposalService = new ExperienceProposalService(repository, proposalRepository, packageRepository);
        (await proposalService.SubmitProposalAsync(itinerary.Id, segmentId, new SubmitExperienceProposalRequest("T", "D", 45, 9), "")).Errors
            .Should().Contain("Authentication as an economic operator is required to submit proposals.");
        (await proposalService.SubmitProposalAsync(itinerary.Id, segmentId, new SubmitExperienceProposalRequest("T", "D", 45, 9, PricingType: "1"), "operator-01")).Errors
            .Should().Contain("PricingType must be either 'Free' or 'Paid'.");

        var missingCoordinatesResult = await proposalService.SubmitProposalAsync(
            itinerary.Id,
            segmentId,
            new SubmitExperienceProposalRequest("T", "D", null, null),
            "operator-01");
        missingCoordinatesResult.IsFailure.Should().BeTrue();
        missingCoordinatesResult.Errors.Should().Contain("Latitude must be between -90 and 90.");
        missingCoordinatesResult.Errors.Should().Contain("Longitude must be between -180 and 180.");

        repository.SaveCount.Should().Be(1);
    }

    private static async Task<(ItineraryService, InMemoryItineraryRepository, Itinerary)> CreatePublishedSetupAsync()
    {
        var repository = new InMemoryItineraryRepository();
        var itinerary = Itinerary.CreateDraft(
            "Lombard Lakes",
            "Nature & Culture",
            "Scenic route across Lake Como and surroundings",
            "Lombardy, Italy",
            "editor-alpha").Value!;

        itinerary.AddStop("Stop Alpha", "Description Alpha", 45.9, 9.2);
        itinerary.AddStop("Stop Beta", "Description Beta", 45.95, 9.25);
        itinerary.AddStop("Stop Gamma", "Description Gamma", 46.0, 9.3);
        itinerary.Publish();

        await repository.AddAsync(itinerary);
        return (new ItineraryService(repository), repository, itinerary);
    }
}

