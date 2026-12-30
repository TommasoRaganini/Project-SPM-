using Domain.Entities;
using Domain.Services;
using Domain.States;
using FluentAssertions;
using Xunit;

namespace Domain.Tests;

public class US09_ExperiencePackageDomainTests
{
    private const string EditorId = "editor-1";
    private const string OperatorId = "operator-1";
    private const string OtherOperatorId = "operator-2";

    [Fact]
    public void AC01_AC03_ValidPackage_ShouldBeCreatedAsPendingApprovalVersion1()
    {
        var (itinerary, seg1, _) = CreateOpenItineraryWithTwoSegments();
        var p1 = CreateApprovedProposal(itinerary.Id, seg1.Id, OperatorId, "Wine Tasting", ExperiencePricingType.Paid, 25m);
        var p2 = CreateApprovedProposal(itinerary.Id, seg1.Id, OperatorId, "Olive Oil Tour", ExperiencePricingType.Paid, 30m);
        var proposals = new[] { p1, p2 };

        var resolved = ExperiencePackage.ResolveProposalsForPackage(new[] { p1.Id, p2.Id }, proposals, itinerary.Id, seg1.Id, OperatorId);
        resolved.IsSuccess.Should().BeTrue();
        var result = ExperiencePackage.Create(itinerary.Id, seg1.Id, OperatorId, "Tuscany Combo", 45m, resolved.Value!);

        result.IsSuccess.Should().BeTrue();
        var package = result.Value!;
        package.ItineraryId.Should().Be(itinerary.Id);
        package.SegmentId.Should().Be(seg1.Id);
        package.OperatorId.Should().Be(OperatorId);
        package.IsWithdrawn.Should().BeFalse();
        package.Versions.Should().ContainSingle();
        package.CurrentVersion.VersionNumber.Should().Be(1);
        package.CurrentVersion.Status.Should().Be(PackageVersionStatus.PendingApproval);
        package.CurrentVersion.Name.Should().Be("Tuscany Combo");
        package.CurrentVersion.Price.Should().Be(45m);
        package.CurrentVersion.AuthorOperatorId.Should().Be(OperatorId);
        package.CurrentVersion.Items.Select(i => i.ProposalId).Should().BeEquivalentTo(new[] { p1.Id, p2.Id });
        package.EvaluateAvailability(proposals).IsSelectable.Should().BeFalse();
    }

    [Fact]
    public void AC01_PackageWithFewerThanTwoOrDuplicateProposals_ShouldFail()
    {
        var (itinerary, seg1, _) = CreateOpenItineraryWithTwoSegments();
        var p1 = CreateApprovedProposal(itinerary.Id, seg1.Id, OperatorId, "Wine", ExperiencePricingType.Paid, 20m);
        var proposals = new[] { p1 };

        ExperiencePackage.ResolveProposalsForPackage(new[] { p1.Id }, proposals, itinerary.Id, seg1.Id, OperatorId)
            .IsFailure.Should().BeTrue();

        ExperiencePackage.ResolveProposalsForPackage(new[] { p1.Id, p1.Id }, proposals, itinerary.Id, seg1.Id, OperatorId)
            .IsFailure.Should().BeTrue();
    }

    [Fact]
    public void AC01_PackageWithDifferentSegmentOrNonApprovedProposal_ShouldFail()
    {
        var (itinerary, seg1, seg2) = CreateOpenItineraryWithTwoSegments();
        var p1 = CreateApprovedProposal(itinerary.Id, seg1.Id, OperatorId, "Wine", ExperiencePricingType.Paid, 20m);
        var pOtherSegment = CreateApprovedProposal(itinerary.Id, seg2.Id, OperatorId, "Cheese", ExperiencePricingType.Paid, 25m);
        var pPending = ExperienceProposal.Create(itinerary.Id, seg1.Id, OperatorId, "Pending", "Desc", 43, 11, ExperiencePricingType.Paid, 20m).Value!;
        var proposals = new[] { p1, pOtherSegment, pPending };

        ExperiencePackage.ResolveProposalsForPackage(new[] { p1.Id, pOtherSegment.Id }, proposals, itinerary.Id, seg1.Id, OperatorId)
            .Errors.Should().Contain(e => e.Contains("same segment"));

        ExperiencePackage.ResolveProposalsForPackage(new[] { p1.Id, pPending.Id }, proposals, itinerary.Id, seg1.Id, OperatorId)
            .Errors.Should().Contain(e => e.Contains("Approved"));
    }

    [Fact]
    public void AC01_PackageOnClosedItinerary_ShouldFail()
    {
        var (itinerary, seg1, _) = CreateOpenItineraryWithTwoSegments();
        itinerary.CloseParticipation(EditorId);

        var result = itinerary.ValidateProposalSubmission(seg1.Id);
        result.IsFailure.Should().BeTrue();
        result.Errors.Should().Contain(ClosedParticipationState.ClosedProposalRejectionMessage);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(-10)]
    public void AC02_NonPositiveOrMissingPrice_ShouldFail(int? price)
    {
        var (itinerary, seg1, _) = CreateOpenItineraryWithTwoSegments();
        var p1 = CreateApprovedProposal(itinerary.Id, seg1.Id, OperatorId, "Wine", ExperiencePricingType.Paid, 20m);
        var p2 = CreateApprovedProposal(itinerary.Id, seg1.Id, OperatorId, "Oil", ExperiencePricingType.Paid, 30m);

        var result = ExperiencePackage.Create(itinerary.Id, seg1.Id, OperatorId, "Combo", price, new[] { p1, p2 });
        result.IsFailure.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().Contain("49.99");
    }

    [Fact]
    public void AC02_MaximumPrice_ShouldRespectDatabasePrecision()
    {
        var (itinerary, segment, _) = CreateOpenItineraryWithTwoSegments();
        var first = CreateApprovedProposal(itinerary.Id, segment.Id, OperatorId, "Wine", ExperiencePricingType.Paid, 60_000_000m);
        var second = CreateApprovedProposal(itinerary.Id, segment.Id, OperatorId, "Oil", ExperiencePricingType.Paid, 60_000_000m);

        var result = ExperiencePackageVersion.ValidatePrice(110_000_000m, new[] { first, second });

        result.Errors.Should().ContainSingle().Which.Should().Contain("Maximum price allowed is 99999999.99 EUR");
    }

    [Theory]
    [InlineData(50.00)]
    [InlineData(60.00)]
    public void AC02_PriceEqualOrAboveSum_ShouldFailWithMaximumAllowedPrice(decimal price)
    {
        var (itinerary, seg1, _) = CreateOpenItineraryWithTwoSegments();
        var p1 = CreateApprovedProposal(itinerary.Id, seg1.Id, OperatorId, "Wine", ExperiencePricingType.Paid, 20m);
        var p2 = CreateApprovedProposal(itinerary.Id, seg1.Id, OperatorId, "Oil", ExperiencePricingType.Paid, 30m);

        var result = ExperiencePackage.Create(itinerary.Id, seg1.Id, OperatorId, "Combo", price, new[] { p1, p2 });

        result.IsFailure.Should().BeTrue();
        result.Errors.Should().ContainSingle()
            .Which.Should().Contain("50.00").And.Contain("49.99");
    }

    [Fact]
    public void AC02_MixedFreeAndPaidShouldBeAllowed_AllFreeShouldFail()
    {
        var (itinerary, seg1, _) = CreateOpenItineraryWithTwoSegments();
        var free1 = CreateApprovedProposal(itinerary.Id, seg1.Id, OperatorId, "Free Walk", ExperiencePricingType.Free, null);
        var free2 = CreateApprovedProposal(itinerary.Id, seg1.Id, OperatorId, "Free View", ExperiencePricingType.Free, null);
        var paid = CreateApprovedProposal(itinerary.Id, seg1.Id, OperatorId, "Lunch", ExperiencePricingType.Paid, 20m);

        ExperiencePackage.Create(itinerary.Id, seg1.Id, OperatorId, "All Free", 1m, new[] { free1, free2 })
            .IsFailure.Should().BeTrue();

        var mixed = ExperiencePackage.Create(itinerary.Id, seg1.Id, OperatorId, "Walk & Lunch", 19.99m, new[] { free1, paid });
        mixed.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void AC04_AC05_EvaluateTouristSelection_ShouldEnforceExclusionAndSingleCost()
    {
        var (itinerary, seg1, _) = CreateOpenItineraryWithTwoSegments();
        var p1 = CreateApprovedProposal(itinerary.Id, seg1.Id, OperatorId, "Wine", ExperiencePricingType.Paid, 20m);
        var p2 = CreateApprovedProposal(itinerary.Id, seg1.Id, OperatorId, "Oil", ExperiencePricingType.Paid, 30m);
        var p3 = CreateApprovedProposal(itinerary.Id, seg1.Id, OperatorId, "Castle", ExperiencePricingType.Paid, 15m);
        var proposals = new[] { p1, p2, p3 };

        var package = ExperiencePackage.Create(itinerary.Id, seg1.Id, OperatorId, "Combo", 40m, new[] { p1, p2 }).Value!;
        package.CurrentVersion.Approve(EditorId);
        var packages = new[] { package };

        // Selecting both the package and an experience inside it must fail.
        var conflict = TouristPersonalizationEvaluator.EvaluateSelection(proposals, packages, new[] { p1.Id }, new[] { package.Id });
        conflict.IsFailure.Should().BeTrue();
        conflict.Errors.Should().Contain(e => e.Contains("already included in a selected package"));

        // Selecting the package + an unrelated experience counts the package price once.
        var valid = TouristPersonalizationEvaluator.EvaluateSelection(proposals, packages, new[] { p3.Id }, new[] { package.Id });
        valid.IsSuccess.Should().BeTrue();
        valid.Value!.TotalCost.Should().Be(55m);
        valid.Value.SelectedPackageIds.Should().Equal(package.Id);
        valid.Value.SelectedExperienceIds.Should().Equal(p3.Id);
        valid.Value.UnavailablePackages.Should().BeEmpty();
    }

    [Fact]
    public void AC06_WhenIncludedProposalReturnsToPendingOrWithdrawn_PackageBecomesUnavailable()
    {
        var (itinerary, seg1, _) = CreateOpenItineraryWithTwoSegments();
        var p1 = CreateApprovedProposal(itinerary.Id, seg1.Id, OperatorId, "Wine", ExperiencePricingType.Paid, 20m);
        var p2 = CreateApprovedProposal(itinerary.Id, seg1.Id, OperatorId, "Oil", ExperiencePricingType.Paid, 30m);
        var proposals = new[] { p1, p2 };
        var package = ExperiencePackage.Create(itinerary.Id, seg1.Id, OperatorId, "Combo", 40m, proposals).Value!;
        package.CurrentVersion.Approve(EditorId);

        package.EvaluateAvailability(proposals).IsSelectable.Should().BeTrue();

        // Simulate US07 price change returning proposal to PendingApproval
        p1.UpdatePrice(ExperiencePricingType.Paid, 25m);
        var availability = package.EvaluateAvailability(proposals);
        availability.IsSelectable.Should().BeFalse();
        availability.UnavailableProposalIds.Should().Contain(p1.Id);

        var selection = TouristPersonalizationEvaluator.EvaluateSelection(proposals, new[] { package }, Array.Empty<Guid>(), new[] { package.Id });
        selection.IsSuccess.Should().BeTrue();
        selection.Value!.TotalCost.Should().Be(0m);
        selection.Value.UnavailablePackages.Should().ContainSingle(u => u.PackageId == package.Id);
    }

    [Fact]
    public void AC06_RequiresUpdateFlag_ShouldKeepPackageUnavailableEvenAfterProposalIsReapproved()
    {
        var (itinerary, seg1, _) = CreateOpenItineraryWithTwoSegments();
        var p1 = CreateApprovedProposal(itinerary.Id, seg1.Id, OperatorId, "Wine", ExperiencePricingType.Paid, 20m);
        var p2 = CreateApprovedProposal(itinerary.Id, seg1.Id, OperatorId, "Oil", ExperiencePricingType.Paid, 30m);
        var proposals = new[] { p1, p2 };
        var package = ExperiencePackage.Create(itinerary.Id, seg1.Id, OperatorId, "Combo", 40m, proposals).Value!;
        package.CurrentVersion.Approve(EditorId);

        // Included proposal returns to PendingApproval -> package flagged as RequiresUpdate
        p1.UpdatePrice(ExperiencePricingType.Paid, 25m);
        package.ContainsExperience(p1.Id).Should().BeTrue();
        package.MarkRequiresUpdate("Experience returned to PendingApproval.");
        package.RequiresUpdate.Should().BeTrue();

        // Even after the proposal is re-approved at a valid price (sum=55 > 40),
        // package stays non-selectable until the package itself is updated (US09 AC06 "until it is updated").
        p1.TransitionTo(new ApprovedProposalState());
        package.EvaluateAvailability(proposals).IsSelectable.Should().BeFalse();

        // Clearing the flag upon approved update (US10 AC07) restores selectability.
        package.ClearRequiresUpdate();
        package.EvaluateAvailability(proposals).IsSelectable.Should().BeTrue();
    }

    [Fact]
    public void AC06_WhenIncludedProposalReapprovedAtLowerPrice_PackageBecomesUnavailable()
    {
        var (itinerary, seg1, _) = CreateOpenItineraryWithTwoSegments();
        var p1 = CreateApprovedProposal(itinerary.Id, seg1.Id, OperatorId, "Wine", ExperiencePricingType.Paid, 20m);
        var p2 = CreateApprovedProposal(itinerary.Id, seg1.Id, OperatorId, "Oil", ExperiencePricingType.Paid, 30m);
        var proposals = new[] { p1, p2 };
        var package = ExperiencePackage.Create(itinerary.Id, seg1.Id, OperatorId, "Combo", 40m, proposals).Value!;
        package.CurrentVersion.Approve(EditorId);

        p1.UpdatePrice(ExperiencePricingType.Paid, 10m);
        p1.TransitionTo(new ApprovedProposalState());

        var availability = package.EvaluateAvailability(proposals);
        availability.IsSelectable.Should().BeFalse();
        availability.UnavailableReason.Should().Contain("no longer lower");
    }

    [Fact]
    public void AC07_OwnershipAndSoftDelete_ShouldWorkEvenWhenClosedAndPreserveHistory()
    {
        var (itinerary, seg1, _) = CreateOpenItineraryWithTwoSegments();
        var own1 = CreateApprovedProposal(itinerary.Id, seg1.Id, OperatorId, "Wine", ExperiencePricingType.Paid, 20m);
        var own2 = CreateApprovedProposal(itinerary.Id, seg1.Id, OperatorId, "Oil", ExperiencePricingType.Paid, 30m);
        var other = CreateApprovedProposal(itinerary.Id, seg1.Id, OtherOperatorId, "Other", ExperiencePricingType.Paid, 25m);

        ExperiencePackage.ResolveProposalsForPackage(new[] { own1.Id, other.Id }, new[] { own1, other }, itinerary.Id, seg1.Id, OperatorId)
            .Errors.Should().Contain(e => e.Contains("only include their own"));

        var package = ExperiencePackage.Create(itinerary.Id, seg1.Id, OperatorId, "Combo", 40m, new[] { own1, own2 }).Value!;
        package.IsOwnedBy(OtherOperatorId).Should().BeFalse();
        package.Withdraw(OtherOperatorId).IsFailure.Should().BeTrue();

        itinerary.CloseParticipation(EditorId);
        var withdrawn = package.Withdraw(OperatorId);
        withdrawn.IsSuccess.Should().BeTrue();
        package.IsWithdrawn.Should().BeTrue();
        package.WithdrawnAtUtc.Should().NotBeNull();
        package.Versions.Should().ContainSingle();
        package.LatestVersion.Status.Should().Be(PackageVersionStatus.Withdrawn);
    }

    [Fact]
    public void US10Readiness_VersionLifecycleShouldTrackAuditAndRejectInPlaceEditOnApproved()
    {
        var (itinerary, seg1, _) = CreateOpenItineraryWithTwoSegments();
        var p1 = CreateApprovedProposal(itinerary.Id, seg1.Id, OperatorId, "Wine", ExperiencePricingType.Paid, 20m);
        var p2 = CreateApprovedProposal(itinerary.Id, seg1.Id, OperatorId, "Oil", ExperiencePricingType.Paid, 30m);
        var package = ExperiencePackage.Create(itinerary.Id, seg1.Id, OperatorId, "Combo", 40m, new[] { p1, p2 }).Value!;

        var approvedAt = new DateTime(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc);
        package.CurrentVersion.Approve(EditorId, approvedAt).IsSuccess.Should().BeTrue();
        package.CurrentVersion.ReviewedByEditorId.Should().Be(EditorId);
        package.CurrentVersion.ReviewedAtUtc.Should().Be(approvedAt);

        package.UpdatePendingVersion("Edit Approved", 35m, new[] { p1, p2 })
            .Errors.Should().Contain(e => e.Contains("new version pending approval"));

        package.CurrentVersion.Archive().IsSuccess.Should().BeTrue();
        package.LatestVersion.Status.Should().Be(PackageVersionStatus.Archived);
    }

    private static (Itinerary Itinerary, ItinerarySegment Seg1, ItinerarySegment Seg2) CreateOpenItineraryWithTwoSegments()
    {
        var itinerary = Itinerary.CreateDraft("Trail", "Food", "Desc", "Tuscany", EditorId).Value!;
        itinerary.AddStop("Stop 1", "A", 43.0, 11.0);
        itinerary.AddStop("Stop 2", "B", 43.1, 11.1);
        itinerary.AddStop("Stop 3", "C", 43.2, 11.2);
        itinerary.Publish();
        itinerary.OpenParticipation(EditorId);
        var segments = itinerary.GetOrderedSegments().ToList();
        return (itinerary, segments[0], segments[1]);
    }

    private static ExperienceProposal CreateApprovedProposal(
        Guid itineraryId,
        Guid segmentId,
        string operatorId,
        string title,
        ExperiencePricingType pricingType,
        decimal? price)
    {
        var proposal = ExperienceProposal.Create(
            itineraryId, segmentId, operatorId, title, "Description", 43.0, 11.0, pricingType, price).Value!;
        proposal.TransitionTo(new ApprovedProposalState());
        return proposal;
    }
}
