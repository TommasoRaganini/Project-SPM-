using Application.Services;
using Domain.Common;
using Domain.Entities;
using FluentAssertions;
using Xunit;

namespace Domain.Tests;

/// <summary>
/// Tests for US14 - Enabling and disabling the ranking of an itinerary segment.
///
/// AC01: The responsible editor can enable or disable the ranking
///       for a segment. Ranking is disabled by default.
/// AC08: Only the responsible editor can enable or disable the ranking.
/// </summary>
public class US14_ItinerarySegmentRankingServiceTests
{
    private const string ResponsibleEditorId = "editor-1";
    private const string OtherEditorId = "editor-2";

    [Fact]
    public async Task AC01_RankingShouldBeDisabledByDefault()
    {
        var (service, repo, itinerary, segment) = CreateTestContext();

        segment.IsRankingEnabled.Should().BeFalse();

        var segments = await service.GetSegmentsAsync(itinerary.Id, ResponsibleEditorId);
        segments.IsSuccess.Should().BeTrue();
        segments.Value!.Single().IsRankingEnabled.Should().BeFalse();

        var details = await service.GetDetailedSegmentsAsync(itinerary.Id, ResponsibleEditorId);
        details.IsSuccess.Should().BeTrue();
        details.Value!.Single().IsRankingEnabled.Should().BeFalse();
        repo.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task AC01_ResponsibleEditor_CanEnableAndDisableRanking()
    {
        var (service, repo, itinerary, segment) = CreateTestContext();

        var enableResult = await service.EnableSegmentRankingAsync(
            itinerary.Id, segment.Id, ResponsibleEditorId);

        enableResult.IsSuccess.Should().BeTrue();
        enableResult.Value!.Id.Should().Be(segment.Id);
        enableResult.Value.ItineraryId.Should().Be(itinerary.Id);
        enableResult.Value.IsRankingEnabled.Should().BeTrue();
        enableResult.Value.FromStopName.Should().Be("First Stop");
        enableResult.Value.ToStopName.Should().Be("Second Stop");
        segment.IsRankingEnabled.Should().BeTrue();
        repo.SaveCount.Should().Be(1);

        var disableResult = await service.DisableSegmentRankingAsync(
            itinerary.Id, segment.Id, ResponsibleEditorId);

        disableResult.IsSuccess.Should().BeTrue();
        disableResult.Value!.Id.Should().Be(segment.Id);
        disableResult.Value.IsRankingEnabled.Should().BeFalse();
        segment.IsRankingEnabled.Should().BeFalse();
        repo.SaveCount.Should().Be(2);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task AC08_MissingEditor_ShouldReturnForbiddenWithoutSaving(string editorId)
    {
        var (service, repo, itinerary, segment) = CreateTestContext();

        var enableResult = await service.EnableSegmentRankingAsync(
            itinerary.Id, segment.Id, editorId);
        var disableResult = await service.DisableSegmentRankingAsync(
            itinerary.Id, segment.Id, editorId);

        enableResult.IsFailure.Should().BeTrue();
        enableResult.ErrorType.Should().Be(ErrorType.Forbidden);
        disableResult.IsFailure.Should().BeTrue();
        disableResult.ErrorType.Should().Be(ErrorType.Forbidden);
        segment.IsRankingEnabled.Should().BeFalse();
        repo.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task AC08_OtherEditor_ShouldReturnForbiddenWithoutSaving()
    {
        var (service, repo, itinerary, segment) = CreateTestContext();

        var enableResult = await service.EnableSegmentRankingAsync(
            itinerary.Id, segment.Id, OtherEditorId);

        enableResult.IsFailure.Should().BeTrue();
        enableResult.ErrorType.Should().Be(ErrorType.Forbidden);
        segment.IsRankingEnabled.Should().BeFalse();

        segment.SetRankingEnabled(true);

        var disableResult = await service.DisableSegmentRankingAsync(
            itinerary.Id, segment.Id, OtherEditorId);

        disableResult.IsFailure.Should().BeTrue();
        disableResult.ErrorType.Should().Be(ErrorType.Forbidden);
        segment.IsRankingEnabled.Should().BeTrue();
        repo.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task EnableSegmentRanking_WhenItineraryNotFound_ShouldReturnNotFound()
    {
        var (service, repo, _, _) = CreateTestContext();

        var result = await service.EnableSegmentRankingAsync(
            Guid.NewGuid(), Guid.NewGuid(), ResponsibleEditorId);

        result.IsFailure.Should().BeTrue();
        result.ErrorType.Should().Be(ErrorType.NotFound);
        repo.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task EnableSegmentRanking_WhenSegmentNotInItinerary_ShouldReturnNotFound()
    {
        var (service, repo, itinerary, _) = CreateTestContext();

        var otherItinerary = Itinerary.CreateDraft(
            "Other", "Art", "Other desc", "Rome", ResponsibleEditorId).Value!;
        otherItinerary.AddStop("A", "Start", 41.9, 12.4);
        otherItinerary.AddStop("B", "End", 41.91, 12.41);
        otherItinerary.Publish();
        repo.Items.Add(otherItinerary);
        var foreignSegmentId = otherItinerary.GetOrderedSegments().Single().Id;

        var missing = await service.EnableSegmentRankingAsync(
            itinerary.Id, Guid.NewGuid(), ResponsibleEditorId);
        missing.IsFailure.Should().BeTrue();
        missing.ErrorType.Should().Be(ErrorType.NotFound);

        var foreign = await service.EnableSegmentRankingAsync(
            itinerary.Id, foreignSegmentId, ResponsibleEditorId);
        foreign.IsFailure.Should().BeTrue();
        foreign.ErrorType.Should().Be(ErrorType.NotFound);
        repo.SaveCount.Should().Be(0);
    }

    private static (
        ItineraryService Service,
        InMemoryItineraryRepository Repository,
        Itinerary Itinerary,
        ItinerarySegment Segment) CreateTestContext()
    {
        var repository = new InMemoryItineraryRepository();

        var itinerary = Itinerary.CreateDraft(
            "Ranking Trail",
            "Culture",
            "Test itinerary",
            "Italy",
            ResponsibleEditorId).Value!;

        itinerary.AddStop("First Stop", "Start", 43.91, 12.91);
        itinerary.AddStop("Second Stop", "End", 43.92, 12.92);
        itinerary.Publish();

        repository.Items.Add(itinerary);

        var service = new ItineraryService(repository);
        var segment = itinerary.GetOrderedSegments().Single();

        return (service, repository, itinerary, segment);
    }
}