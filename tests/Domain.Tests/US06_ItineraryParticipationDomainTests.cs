using Domain.Entities;
using Domain.States;
using FluentAssertions;
using Xunit;

namespace Domain.Tests;

public class US06_ItineraryParticipationDomainTests
{
    [Theory]
    [InlineData(101, 200, 2000, "10.00", false)]
    [InlineData(100, 201, 2000, "10.00", false)]
    [InlineData(100, 200, 2001, "10.00", false)]
    [InlineData(100, 200, 2000, "100000000", false)]
    [InlineData(100, 200, 2000, "0.001", false)]
    [InlineData(100, 200, 2000, "99999999.99", true)]
    public void AC02_SubmitProposal_ShouldRespectStorageLimits(
        int operatorLength, int titleLength, int descriptionLength, string price, bool accepted)
    {
        var itinerary = CreatePublishedItinerary();
        itinerary.OpenParticipation("editor-alpha");
        var result = itinerary.SubmitProposal(
            itinerary.GetOrderedSegments().First().Id,
            new string('o', operatorLength), new string('t', titleLength),
            new string('d', descriptionLength), 41, 12, ExperiencePricingType.Paid,
            decimal.Parse(price, System.Globalization.CultureInfo.InvariantCulture));

        result.IsSuccess.Should().Be(accepted);
        itinerary.Proposals.Should().HaveCount(accepted ? 1 : 0);
    }

    [Fact]
    public void AC01_OpenParticipation_OnPublishedItinerary_ShouldTransitionToOpenParticipationState()
    {
        // Arrange
        var itinerary = CreatePublishedItinerary();

        // Act
        var result = itinerary.OpenParticipation("editor-alpha");

        // Assert
        result.IsSuccess.Should().BeTrue("AC01: Responsible editor can open participation on a published itinerary");
        itinerary.ParticipationStatus.Should().Be(ParticipationStatus.Open);
        itinerary.ParticipationState.Should().BeOfType<OpenParticipationState>();
        itinerary.ParticipationState.CanAcceptProposals.Should().BeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AC01_ManageParticipation_OnDraftItinerary_ShouldFailAndRemainClosed(bool openAttempt)
    {
        // Arrange
        var draft = CreateDraftWithThreeStops();

        // Act
        var result = openAttempt
            ? draft.OpenParticipation("editor-alpha")
            : draft.CloseParticipation("editor-alpha");

        // Assert
        result.IsFailure.Should().BeTrue("AC01: Participation cannot be opened or modified while itinerary is in Draft");
        result.Errors.Should().Contain("Participation can only be managed for published itineraries.");
        draft.Status.Should().Be(ItineraryStatus.Draft);
        draft.ParticipationStatus.Should().Be(ParticipationStatus.Closed);
        draft.ParticipationState.Should().BeOfType<ClosedParticipationState>();
        draft.ParticipationHistory.Should().BeEmpty();
    }

    [Fact]
    public void StatePattern_RedundantOpenOrClose_ShouldFailWithoutCreatingHistoryEntries()
    {
        // Arrange
        var itinerary = CreatePublishedItinerary();

        // Act 1: Close when already Closed
        var redundantClose = itinerary.CloseParticipation("editor-alpha");
        redundantClose.IsFailure.Should().BeTrue();
        redundantClose.Errors.Should().Contain("Participation is already closed.");
        itinerary.ParticipationHistory.Should().BeEmpty();

        // Act 2: Open once (valid), then Open again (redundant)
        itinerary.OpenParticipation("editor-alpha").IsSuccess.Should().BeTrue();
        var redundantOpen = itinerary.OpenParticipation("editor-alpha");

        // Assert
        redundantOpen.IsFailure.Should().BeTrue();
        redundantOpen.Errors.Should().Contain("Participation is already open.");
        itinerary.ParticipationHistory.Should().HaveCount(1);
    }

    [Fact]
    public void AC02_SubmitProposal_WhenParticipationIsOpen_ShouldAssociateProposalWithItinerarySegment()
    {
        // Arrange
        var itinerary = CreatePublishedItinerary();
        itinerary.OpenParticipation("editor-alpha").IsSuccess.Should().BeTrue();
        var segments = itinerary.GetOrderedSegments().ToList();
        segments.Should().HaveCount(2);
        var targetSegment = segments[0];

        // Act
        var proposalResult = itinerary.SubmitProposal(
            targetSegment.Id,
            "operator-winery-01",
            "Brunello Wine Tasting",
            "Guided tasting of three vintages in historic cellar",
            43.0712,
            11.6450,
            ExperiencePricingType.Paid,
            35.00m,
            durationMinutes: 90);

        // Assert
        proposalResult.IsSuccess.Should().BeTrue("AC02: Operators can submit proposals referring to segments when participation is Open");
        var proposal = proposalResult.Value!;
        proposal.ItineraryId.Should().Be(itinerary.Id);
        proposal.SegmentId.Should().Be(targetSegment.Id);
        proposal.OperatorId.Should().Be("operator-winery-01");
        proposal.Title.Should().Be("Brunello Wine Tasting");
        proposal.PricingType.Should().Be(ExperiencePricingType.Paid);
        proposal.Price.Should().Be(35.00m);
        proposal.DurationMinutes.Should().Be(90);
        proposal.Status.Should().Be(ProposalStatus.PendingApproval);
        proposal.State.Should().BeOfType<PendingApprovalProposalState>();
        proposal.State.IsSelectableByTourist.Should().BeFalse();
        itinerary.GetProposalsForSegment(targetSegment.Id).Should().ContainSingle(p => p.Id == proposal.Id);
    }

    [Fact]
    public void AC02_SubmitProposal_ReferringToNonExistentOrForeignSegment_ShouldFail()
    {
        // Arrange
        var itinerary = CreatePublishedItinerary();
        itinerary.OpenParticipation("editor-alpha").IsSuccess.Should().BeTrue();

        var otherItinerary = CreatePublishedItinerary();
        var foreignSegmentId = otherItinerary.GetOrderedSegments().First().Id;

        // Act
        var missingSegmentResult = itinerary.SubmitProposal(
            Guid.NewGuid(),
            "operator-01",
            "Farm Visit",
            "Olive oil tour",
            43.05,
            11.61);

        var foreignSegmentResult = itinerary.SubmitProposal(
            foreignSegmentId,
            "operator-01",
            "Farm Visit",
            "Olive oil tour",
            43.05,
            11.61);

        // Assert
        missingSegmentResult.IsFailure.Should().BeTrue();
        missingSegmentResult.Errors.Should().Contain("The specified segment does not belong to this itinerary.");

        foreignSegmentResult.IsFailure.Should().BeTrue();
        foreignSegmentResult.Errors.Should().Contain("The specified segment does not belong to this itinerary.");
        itinerary.Proposals.Should().BeEmpty();
    }

    [Fact]
    public void AC03_SubmitProposal_WhenParticipationIsClosed_ShouldRejectWithExplanatoryMessage()
    {
        // Arrange
        var itinerary = CreatePublishedItinerary();
        var segment = itinerary.GetOrderedSegments().First();
        itinerary.ParticipationStatus.Should().Be(ParticipationStatus.Closed);

        // Act 1: Submit while initially Closed after publication
        var initialRejected = itinerary.SubmitProposal(
            segment.Id,
            "operator-01",
            "Cheese Workshop",
            "Pecorino making demonstration",
            43.07,
            11.65);

        // Assert 1
        initialRejected.IsFailure.Should().BeTrue("AC03: Closed participation must reject new proposals");
        initialRejected.Errors.Should().Contain(ClosedParticipationState.ClosedProposalRejectionMessage);
        itinerary.Proposals.Should().BeEmpty();

        // Act 2: Open, submit one valid proposal, Close again, then attempt a new proposal
        itinerary.OpenParticipation("editor-alpha").IsSuccess.Should().BeTrue();
        var accepted = itinerary.SubmitProposal(
            segment.Id,
            "operator-01",
            "Cheese Workshop",
            "Pecorino making demonstration",
            43.07,
            11.65);
        accepted.IsSuccess.Should().BeTrue();

        itinerary.CloseParticipation("editor-alpha").IsSuccess.Should().BeTrue();
        var postCloseRejected = itinerary.SubmitProposal(
            segment.Id,
            "operator-02",
            "Truffle Hunt",
            "Guided morning truffle walk",
            43.06,
            11.62,
            ExperiencePricingType.Paid,
            50m);

        // Assert 2
        postCloseRejected.IsFailure.Should().BeTrue("AC03: Closing participation must reject any subsequent new proposals");
        postCloseRejected.Errors.Should().Contain(ClosedParticipationState.ClosedProposalRejectionMessage);
        itinerary.Proposals.Should().ContainSingle(p => p.Id == accepted.Value!.Id);
    }

    [Fact]
    public void AC04_OpeningAndClosingParticipation_ShouldNotChangePublishedStatus()
    {
        // Arrange
        var itinerary = CreatePublishedItinerary();

        // Act & Assert 1: Open participation
        var openResult = itinerary.OpenParticipation("editor-alpha");
        openResult.IsSuccess.Should().BeTrue();
        itinerary.Status.Should().Be(ItineraryStatus.Published, "AC04: Published status must not change when opening participation");
        itinerary.State.Should().BeOfType<PublishedState>();
        itinerary.State.IsVisibleInPublicCatalog.Should().BeTrue();

        // Act & Assert 2: Close participation
        var closeResult = itinerary.CloseParticipation("editor-alpha");
        closeResult.IsSuccess.Should().BeTrue();
        itinerary.Status.Should().Be(ItineraryStatus.Published, "AC04: Published status must not change when closing participation");
        itinerary.State.Should().BeOfType<PublishedState>();
        itinerary.State.IsVisibleInPublicCatalog.Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("unauthorized-editor")]
    public void AC05_ModifyParticipation_ByUnauthorizedEditor_ShouldFailAndLeaveStateUnchanged(string? callerEditorId)
    {
        // Arrange
        var itinerary = CreatePublishedItinerary();

        // Act 1: Unauthorized attempt to Open
        var openAttempt = itinerary.OpenParticipation(callerEditorId);

        // Assert 1
        openAttempt.IsFailure.Should().BeTrue("AC05: Only the authorized responsible editor can modify participation status");
        openAttempt.Errors.Should().Contain("You are not authorized to modify participation for this itinerary.");
        itinerary.ParticipationStatus.Should().Be(ParticipationStatus.Closed);
        itinerary.ParticipationHistory.Should().BeEmpty();

        // Arrange 2: Authorized editor opens, then unauthorized editor attempts to Close
        itinerary.OpenParticipation("editor-alpha").IsSuccess.Should().BeTrue();
        var closeAttempt = itinerary.CloseParticipation(callerEditorId);

        // Assert 2
        closeAttempt.IsFailure.Should().BeTrue("AC05: Unauthorized editor cannot close participation");
        closeAttempt.Errors.Should().Contain("You are not authorized to modify participation for this itinerary.");
        itinerary.ParticipationStatus.Should().Be(ParticipationStatus.Open);
        itinerary.ParticipationHistory.Should().HaveCount(1);
    }

    [Fact]
    public void AC06_ParticipationStatusChanges_ShouldRecordEditorAndTimestampForEveryTransition()
    {
        // Arrange
        var itinerary = CreatePublishedItinerary();
        var t1 = new DateTime(2026, 12, 15, 9, 0, 0, DateTimeKind.Utc);
        var t2 = new DateTime(2026, 12, 15, 11, 30, 0, DateTimeKind.Utc);
        var t3 = new DateTime(2026, 12, 15, 14, 45, 0, DateTimeKind.Utc);

        // Act
        var firstOpen = itinerary.OpenParticipation("editor-alpha", t1);
        var firstClose = itinerary.CloseParticipation("editor-alpha", t2);
        var secondOpen = itinerary.OpenParticipation("editor-alpha", t3);

        // Assert
        firstOpen.IsSuccess.Should().BeTrue();
        firstClose.IsSuccess.Should().BeTrue();
        secondOpen.IsSuccess.Should().BeTrue();

        var history = itinerary.GetParticipationHistory().ToList();
        history.Should().HaveCount(3, "AC06: Every participation status change must be recorded");

        history[0].EditorId.Should().Be("editor-alpha");
        history[0].PreviousStatus.Should().Be(ParticipationStatus.Closed);
        history[0].NewStatus.Should().Be(ParticipationStatus.Open);
        history[0].ChangedAtUtc.Should().Be(t1);

        history[1].EditorId.Should().Be("editor-alpha");
        history[1].PreviousStatus.Should().Be(ParticipationStatus.Open);
        history[1].NewStatus.Should().Be(ParticipationStatus.Closed);
        history[1].ChangedAtUtc.Should().Be(t2);

        history[2].EditorId.Should().Be("editor-alpha");
        history[2].PreviousStatus.Should().Be(ParticipationStatus.Closed);
        history[2].NewStatus.Should().Be(ParticipationStatus.Open);
        history[2].ChangedAtUtc.Should().Be(t3);
    }

    [Fact]
    public void SegmentsFoundation_ShouldRecalculateAcrossStopAdditionsAndReordering_AndPreserveMatchingPairIds()
    {
        // Arrange
        var draft = Itinerary.CreateDraft(
            "Val d'Orcia Trail",
            "Culture & Nature",
            "Historic villages trail",
            "Tuscany",
            "editor-alpha").Value!;

        var stopA = draft.AddStop("Stop A", "First stop", 43.01, 11.61).Value!;
        draft.Segments.Should().BeEmpty("A single stop does not form a segment");

        var stopB = draft.AddStop("Stop B", "Second stop", 43.05, 11.65).Value!;
        draft.GetOrderedSegments().Should().ContainSingle();
        var originalSegmentAB = draft.GetSegmentByStops(stopA.Id, stopB.Id);
        originalSegmentAB.Should().NotBeNull();
        originalSegmentAB!.Position.Should().Be(1);

        var stopC = draft.AddStop("Stop C", "Third stop", 43.09, 11.69).Value!;
        var segmentsBeforeReorder = draft.GetOrderedSegments().ToList();
        segmentsBeforeReorder.Should().HaveCount(2);
        segmentsBeforeReorder[0].Id.Should().Be(originalSegmentAB.Id);
        segmentsBeforeReorder[1].FromStopId.Should().Be(stopB.Id);
        segmentsBeforeReorder[1].ToStopId.Should().Be(stopC.Id);
        segmentsBeforeReorder[1].Position.Should().Be(2);

        // Act: Reorder stops to C -> A -> B (pair A -> B still exists, moving from position 1 to position 2)
        draft.ReorderStops(new[] { stopC.Id, stopA.Id, stopB.Id }).IsSuccess.Should().BeTrue();

        // Assert
        var segmentsAfterReorder = draft.GetOrderedSegments().ToList();
        segmentsAfterReorder.Should().HaveCount(2);
        segmentsAfterReorder[0].FromStopId.Should().Be(stopC.Id);
        segmentsAfterReorder[0].ToStopId.Should().Be(stopA.Id);
        segmentsAfterReorder[0].Position.Should().Be(1);

        segmentsAfterReorder[1].Id.Should().Be(originalSegmentAB.Id);
        segmentsAfterReorder[1].FromStopId.Should().Be(stopA.Id);
        segmentsAfterReorder[1].ToStopId.Should().Be(stopB.Id);
        segmentsAfterReorder[1].Position.Should().Be(2);
    }

    [Fact]
    public void ProposalFoundation_FreeAndPaidValidationAndStates_ShouldSupportUS07AndUS08Foundations()
    {
        // Free proposal normalizes price to 0
        var freeProposal = ExperienceProposal.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "operator-01",
            "Panoramic Viewpoint Guide",
            "Free Sunset Commentary",
            43.07,
            11.67,
            ExperiencePricingType.Free,
            price: 99m);

        freeProposal.IsSuccess.Should().BeTrue();
        freeProposal.Value!.Price.Should().Be(0m);
        freeProposal.Value.State.Should().BeOfType<PendingApprovalProposalState>();
        freeProposal.Value.State.IsSelectableByTourist.Should().BeFalse();
        freeProposal.Value.State.CanBeCopiedByOperator.Should().BeTrue();

        // Paid proposal rejects missing, zero, or negative price
        var invalidPaid = ExperienceProposal.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "operator-01",
            "Paid Tour",
            "Guided tour",
            43.07,
            11.67,
            ExperiencePricingType.Paid,
            price: 0m);

        invalidPaid.IsFailure.Should().BeTrue();
        invalidPaid.Errors.Should().Contain("A positive numeric price in euros per person is required for a paid experience.");

        // Approved state enables tourist selection
        freeProposal.Value.TransitionTo(new ApprovedProposalState());
        freeProposal.Value.Status.Should().Be(ProposalStatus.Approved);
        freeProposal.Value.State.IsSelectableByTourist.Should().BeTrue();
    }

    private static Itinerary CreateDraftWithThreeStops()
    {
        var itinerary = Itinerary.CreateDraft(
            "Tuscan Abbeys",
            "Heritage",
            "Medieval abbeys and scenic hills",
            "Tuscany, Italy",
            "editor-alpha").Value!;

        itinerary.AddStop("Pienza", "Renaissance town", 43.0768, 11.6787);
        itinerary.AddStop("San Quirico d'Orcia", "Collegiata village", 43.0583, 11.6033);
        itinerary.AddStop("Sant'Antimo Abbey", "Romanesque abbey", 42.9994, 11.5156);

        return itinerary;
    }

    private static Itinerary CreatePublishedItinerary()
    {
        var itinerary = CreateDraftWithThreeStops();
        itinerary.Publish().IsSuccess.Should().BeTrue();
        return itinerary;
    }
}

