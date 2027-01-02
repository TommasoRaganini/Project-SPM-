
using Application.Services;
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
/// Additional tests: Validation of itinerary, segment and editor identifiers.
/// </summary>
public class US14_ItinerarySegmentRankingServiceTests
{
    private const string ResponsibleEditorId = "editor-1";
    private const string OtherEditorId = "editor-2";
}

    /// <summary>
    /// Creates a test itinerary with two stops and one segment,
    /// together with the in-memory