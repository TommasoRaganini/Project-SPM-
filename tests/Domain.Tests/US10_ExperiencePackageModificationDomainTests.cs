using Domain.Common;
using Domain.Entities;
using Domain.States;
using FluentAssertions;
using Xunit;

namespace Domain.Tests;

public class US10_ExperiencePackageModificationDomainTests
{
    private const string EditorId = "editor-1";
    private const string OtherEditorId = "editor-2";
    private const string OperatorId = "operator-1";
    private const string OtherOperatorId = "operator-2";

    [Fact]
    public void AC01_AC02_PartialModification_ShouldCreatePendingV2AndKeepV1ActiveAndSelectable()
    {
        var (itinerary, seg1, _, p1, p2, _) = CreateOpenItineraryWithApprovedProposals();
        var pkg = CreateAndApprovePackage(itinerary, seg1.Id, "Original Combo", 40m, new[] { p1.Id, p2.Id });

        // Partial update: only price changes; name and included experiences inherit from v1.
        var result = itinerary.RequestPackageModification(pkg.Id, OperatorId, null, 35m, null);

        result.IsSuccess.Should().BeTrue();
        pkg.Versions.Should().HaveCount(2);
        pkg.ActiveApprovedVersion!.VersionNumber.Should().Be(1);
        pkg.ActiveApprovedVersion.Name.Should().Be("Original Combo");
        pkg.ActiveApprovedVersion.Price.Should().Be(40m);
        pkg.ActiveApprovedVersion.Status.Should().Be(PackageVersionStatus.Approved);

        pkg.PendingVersion!.VersionNumber.Should().Be(2);
        pkg.PendingVersion.Name.Should().Be("Original Combo");
        pkg.PendingVersion.Price.Should().Be(35m);
        pkg.PendingVersion.Status.Should().Be(PackageVersionStatus.PendingApproval);
        pkg.PendingVersion.AuthorOperatorId.Should().Be(OperatorId);
        pkg.PendingVersion.Items.Select(i => i.ProposalId).Should().BeEquivalentTo(new[] { p1.Id, p2.Id });

        // v1 remains selectable while v2 is pending review.
        pkg.EvaluateAvailability(itinerary.Proposals).IsSelectable.Should().BeTrue();
        itinerary.GetSelectablePackages().Should().ContainSingle(p => p.Id == pkg.Id);
    }

    [Fact]
    public void AC01_Modification_ShouldValidateUs09ConstraintsNoOpAndClosedParticipation()
    {
        var (itinerary, seg1, seg2, p1, p2, p3) = CreateOpenItineraryWithApprovedProposals();
        var pOtherSeg = AddApprovedProposal(itinerary, seg2.Id, OperatorId, "Other Seg", ExperiencePricingType.Paid, 25m);
        var pOtherOp = AddApprovedProposal(itinerary, seg1.Id, OtherOperatorId, "Other Op", ExperiencePricingType.Paid, 25m);
        var pkg = CreateAndApprovePackage(itinerary, seg1.Id, "Combo", 40m, new[] { p1.Id, p2.Id });

        // No-op rejected when RequiresUpdate is false
        itinerary.RequestPackageModification(pkg.Id, OperatorId, "Combo", 40m, new[] { p1.Id, p2.Id })
            .Errors.Should().Contain(e => e.Contains("No changes"));

        // Price >= sum rejected with max allowed price
        var badPrice = itinerary.RequestPackageModification(pkg.Id, OperatorId, null, 50m, null);
        badPrice.IsFailure.Should().BeTrue();
        badPrice.Errors.Should().ContainSingle().Which.Should().Contain("49.99");

        // Fewer than two experiences
        itinerary.RequestPackageModification(pkg.Id, OperatorId, null, null, new[] { p1.Id })
            .IsFailure.Should().BeTrue();

        // Cross segment
        itinerary.RequestPackageModification(pkg.Id, OperatorId, null, null, new[] { p1.Id, pOtherSeg.Id })
            .Errors.Should().Contain(e => e.Contains("same segment"));

        // Other operator's experience
        itinerary.RequestPackageModification(pkg.Id, OperatorId, null, null, new[] { p1.Id, pOtherOp.Id })
            .Errors.Should().Contain(e => e.Contains("only include their own"));

        // Closed participation blocks modification
        itinerary.CloseParticipation(EditorId);
        var closed = itinerary.RequestPackageModification(pkg.Id, OperatorId, "Updated", 35m, new[] { p1.Id, p3.Id });
        closed.IsFailure.Should().BeTrue();
        closed.Errors.Should().Contain(ClosedParticipationState.ClosedProposalRejectionMessage);
    }

    [Fact]
    public void AC03_AC08_ApproveAndReject_ShouldMaintainAuditAndAllowSubsequentVersion()
    {
        var (itinerary, seg1, _, p1, p2, p3) = CreateOpenItineraryWithApprovedProposals();
        var v1Created = new DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc);
        var v1Approved = new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);
        var v2Created = new DateTime(2026, 12, 21, 9, 0, 0, DateTimeKind.Utc);
        var v2Rejected = new DateTime(2026, 12, 21, 11, 0, 0, DateTimeKind.Utc);
        var v3Created = new DateTime(2026, 12, 22, 9, 0, 0, DateTimeKind.Utc);
        var v3Approved = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);

        var pkg = itinerary.CreatePackage(seg1.Id, OperatorId, "V1", 40m, new[] { p1.Id, p2.Id }, v1Created).Value!;
        itinerary.ApprovePackageVersion(pkg.Id, pkg.CurrentVersion.Id, EditorId, v1Approved).IsSuccess.Should().BeTrue();

        // Request v2 and reject with reason -> v1 stays active
        itinerary.RequestPackageModification(pkg.Id, OperatorId, "V2 Bad", 35m, null, v2Created).IsSuccess.Should().BeTrue();
        var v2Id = pkg.PendingVersion!.Id;

        // Unauthorized editor rejected
        itinerary.RejectPackageVersion(pkg.Id, v2Id, OtherEditorId, "Nope", v2Rejected)
            .IsFailure.Should().BeTrue();

        // Empty rejection reason rejected
        itinerary.RejectPackageVersion(pkg.Id, v2Id, EditorId, "   ", v2Rejected)
            .IsFailure.Should().BeTrue();

        var reject = itinerary.RejectPackageVersion(pkg.Id, v2Id, EditorId, "Title is misleading", v2Rejected);
        reject.IsSuccess.Should().BeTrue();
        pkg.ActiveApprovedVersion!.VersionNumber.Should().Be(1);
        pkg.HasPendingModification.Should().BeFalse();
        pkg.Versions.Single(v => v.VersionNumber == 2).Status.Should().Be(PackageVersionStatus.Rejected);
        pkg.Versions.Single(v => v.VersionNumber == 2).OutcomeReason.Should().Be("Title is misleading");
        pkg.Versions.Single(v => v.VersionNumber == 2).ReviewedByEditorId.Should().Be(EditorId);
        pkg.Versions.Single(v => v.VersionNumber == 2).ReviewedAtUtc.Should().Be(v2Rejected);

        // Request v3 and approve -> v1 Archived, v3 Approved (even if participation is closed)
        itinerary.RequestPackageModification(pkg.Id, OperatorId, "V3 Premium", 55m, new[] { p1.Id, p3.Id }, v3Created).IsSuccess.Should().BeTrue();
        var v3Id = pkg.PendingVersion!.Id;
        itinerary.CloseParticipation(EditorId);

        var approveV3 = itinerary.ApprovePackageVersion(pkg.Id, v3Id, EditorId, v3Approved);
        approveV3.IsSuccess.Should().BeTrue();
        pkg.ActiveApprovedVersion!.VersionNumber.Should().Be(3);
        pkg.ActiveApprovedVersion.Name.Should().Be("V3 Premium");
        pkg.ActiveApprovedVersion.ReviewedByEditorId.Should().Be(EditorId);
        pkg.ActiveApprovedVersion.ReviewedAtUtc.Should().Be(v3Approved);
        pkg.Versions.Single(v => v.VersionNumber == 1).Status.Should().Be(PackageVersionStatus.Archived);
    }

    [Fact]
    public void AC04_AC05_TouristSelection_ShouldMigrateFlagModifiedAutoRemoveAbsorbedAndAllowDeselect()
    {
        var (itinerary, seg1, _, p1, p2, p3) = CreateOpenItineraryWithApprovedProposals();
        var p4 = AddApprovedProposal(itinerary, seg1.Id, OperatorId, "Cheese", ExperiencePricingType.Paid, 15m);
        // v1 = p1 (20) + p2 (30) -> 40 EUR
        var pkg = CreateAndApprovePackage(itinerary, seg1.Id, "Combo V1", 40m, new[] { p1.Id, p2.Id });
        // v2 = p1 (20) + p3 (40) -> 48 EUR (absorbs p3 which tourist had selected individually!)
        itinerary.RequestPackageModification(pkg.Id, OperatorId, "Combo V2", 48m, new[] { p1.Id, p3.Id }).IsSuccess.Should().BeTrue();
        itinerary.ApprovePackageVersion(pkg.Id, pkg.PendingVersion!.Id, EditorId).IsSuccess.Should().BeTrue();

        // Tourist had selected v1 + p3 (absorbed) + p4 (unrelated)
        var eval = itinerary.EvaluateTouristSelection(
            new[] { p3.Id, p4.Id },
            new[] { new TouristPackageSelection(pkg.Id, 1) });

        eval.IsSuccess.Should().BeTrue();
        var result = eval.Value!;
        result.SelectedPackageIds.Should().Equal(pkg.Id);
        result.SelectedExperienceIds.Should().Equal(p4.Id);
        result.TotalCost.Should().Be(63m); // 48 (v2) + 15 (p4), p3 auto-removed

        var modPkg = result.SelectedPackages.Should().ContainSingle().Which;
        modPkg.IsModified.Should().BeTrue();
        modPkg.CurrentVersionNumber.Should().Be(2);
        modPkg.Price.Should().Be(48m);
        modPkg.PreviousVersionNumber.Should().Be(1);
        modPkg.PreviousPrice.Should().Be(40m);
        modPkg.PreviousName.Should().Be("Combo V1");

        var removed = result.AutoRemovedExperiences.Should().ContainSingle().Which;
        removed.ExperienceId.Should().Be(p3.Id);
        removed.CoveredByPackageId.Should().Be(pkg.Id);

        // AC05: Deselecting the modified package leaves only p4 without confirmation
        var deselected = itinerary.EvaluateTouristSelection(new[] { p4.Id }, Array.Empty<TouristPackageSelection>());
        deselected.IsSuccess.Should().BeTrue();
        deselected.Value!.SelectedPackageIds.Should().BeEmpty();
        deselected.Value.TotalCost.Should().Be(15m);
    }

    [Fact]
    public void AC06_OnlyOnePendingModificationAllowed_AndPutBlockedOnApprovedPackage()
    {
        var (itinerary, seg1, _, p1, p2, p3) = CreateOpenItineraryWithApprovedProposals();
        var pkg = CreateAndApprovePackage(itinerary, seg1.Id, "V1", 40m, new[] { p1.Id, p2.Id });

        itinerary.RequestPackageModification(pkg.Id, OperatorId, "V2", 35m, null).IsSuccess.Should().BeTrue();

        var secondMod = itinerary.RequestPackageModification(pkg.Id, OperatorId, "V3", 30m, new[] { p1.Id, p3.Id });
        secondMod.IsFailure.Should().BeTrue();
        secondMod.Errors.Should().Contain(e => e.Contains("Only one modification can be pending"));

        var putAttempt = itinerary.UpdatePendingPackage(pkg.Id, OperatorId, "In-place", 25m, new[] { p1.Id, p2.Id });
        putAttempt.IsFailure.Should().BeTrue();
        putAttempt.Errors.Should().Contain(e => e.Contains("already pending approval"));
    }

    [Fact]
    public void AC07_WithdrawnProposalMakesPackageUnavailable_FixingModificationRestoresSelectability()
    {
        var (itinerary, seg1, _, p1, p2, p3) = CreateOpenItineraryWithApprovedProposals();
        var pkg = CreateAndApprovePackage(itinerary, seg1.Id, "V1", 40m, new[] { p1.Id, p2.Id });

        var withdraw = itinerary.WithdrawProposal(p1.Id, OperatorId);
        withdraw.IsSuccess.Should().BeTrue();
        pkg.RequiresUpdate.Should().BeTrue();
        pkg.EvaluateAvailability(itinerary.Proposals).IsSelectable.Should().BeFalse();
        itinerary.GetSelectablePackages().Should().BeEmpty();

        // Fixing modification replaces withdrawn p1 with approved p3
        itinerary.RequestPackageModification(pkg.Id, OperatorId, "V2 Fixed", 55m, new[] { p2.Id, p3.Id })
            .IsSuccess.Should().BeTrue();
        itinerary.ApprovePackageVersion(pkg.Id, pkg.PendingVersion!.Id, EditorId)
            .IsSuccess.Should().BeTrue();

        pkg.RequiresUpdate.Should().BeFalse();
        pkg.EvaluateAvailability(itinerary.Proposals).IsSelectable.Should().BeTrue();
        itinerary.GetSelectablePackages().Should().ContainSingle(p => p.Id == pkg.Id);
    }

    [Fact]
    public void AC07_WhenProposalReapprovedAfterPriceChange_NoOpModificationConfirmsFixAndClearsFlag()
    {
        var (itinerary, seg1, _, p1, p2, _) = CreateOpenItineraryWithApprovedProposals();
        var pkg = CreateAndApprovePackage(itinerary, seg1.Id, "V1", 40m, new[] { p1.Id, p2.Id });

        p1.UpdatePrice(ExperiencePricingType.Paid, 25m);
        itinerary.MarkPackagesRequiringUpdateForProposal(p1.Id, "Experience changed.");
        p1.TransitionTo(new ApprovedProposalState());

        // Same name/price/items allowed when RequiresUpdate is true
        var mod = itinerary.RequestPackageModification(pkg.Id, OperatorId, null, null, null);
        mod.IsSuccess.Should().BeTrue();
        itinerary.ApprovePackageVersion(pkg.Id, pkg.PendingVersion!.Id, EditorId).IsSuccess.Should().BeTrue();
        pkg.RequiresUpdate.Should().BeFalse();
        pkg.EvaluateAvailability(itinerary.Proposals).IsSelectable.Should().BeTrue();
    }

    [Fact]
    public void AC08_NonOwningOperatorCannotModifyPackageOrWithdrawProposal()
    {
        var (itinerary, seg1, _, p1, p2, _) = CreateOpenItineraryWithApprovedProposals();
        var pkg = CreateAndApprovePackage(itinerary, seg1.Id, "V1", 40m, new[] { p1.Id, p2.Id });

        itinerary.RequestPackageModification(pkg.Id, OtherOperatorId, "Hack", 30m, null)
            .Errors.Should().Contain("Only the owning operator can modify this package.");
        itinerary.WithdrawProposal(p1.Id, OtherOperatorId)
            .Errors.Should().Contain("Only the proposal owner can withdraw it.");
    }

    private static (Itinerary, ItinerarySegment, ItinerarySegment, ExperienceProposal, ExperienceProposal, ExperienceProposal)
        CreateOpenItineraryWithApprovedProposals()
    {
        var itinerary = Itinerary.CreateDraft("Trail", "Food", "Desc", "Tuscany", EditorId).Value!;
        itinerary.AddStop("A", "Start", 43.0, 11.0);
        itinerary.AddStop("B", "Mid", 43.1, 11.1);
        itinerary.AddStop("C", "End", 43.2, 11.2);
        itinerary.Publish();
        itinerary.OpenParticipation(EditorId);
        var segs = itinerary.GetOrderedSegments().ToList();

        var p1 = AddApprovedProposal(itinerary, segs[0].Id, OperatorId, "Wine", ExperiencePricingType.Paid, 20m);
        var p2 = AddApprovedProposal(itinerary, segs[0].Id, OperatorId, "Oil", ExperiencePricingType.Paid, 30m);
        var p3 = AddApprovedProposal(itinerary, segs[0].Id, OperatorId, "Dinner", ExperiencePricingType.Paid, 40m);
        return (itinerary, segs[0], segs[1], p1, p2, p3);
    }

    private static ExperiencePackage CreateAndApprovePackage(
        Itinerary itinerary,
        Guid segmentId,
        string name,
        decimal price,
        IReadOnlyList<Guid> proposalIds)
    {
        var pkg = itinerary.CreatePackage(segmentId, OperatorId, name, price, proposalIds).Value!;
        itinerary.ApprovePackageVersion(pkg.Id, pkg.CurrentVersion.Id, EditorId).IsSuccess.Should().BeTrue();
        return pkg;
    }

    private static ExperienceProposal AddApprovedProposal(
        Itinerary itinerary,
        Guid segmentId,
        string operatorId,
        string title,
        ExperiencePricingType pricingType,
        decimal? price)
    {
        var proposal = itinerary.SubmitProposal(
            segmentId, operatorId, title, "Description", 43.0, 11.0, pricingType, price).Value!;
        proposal.TransitionTo(new ApprovedProposalState());
        return proposal;
    }
}

