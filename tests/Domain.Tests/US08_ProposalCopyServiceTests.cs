
using Application.DTOs.Requests;
using Application.Services;
using Domain.Entities;
using Domain.States;
using FluentAssertions;
using Xunit;

namespace Domain.Tests;

public class US08_ProposalCopyServiceTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AC01_OwnerCanCopyOwnProposalRegardlessOfItsState(
        bool isApproved)
    {
        // Arrange
        var (service, repository, sourceItinerary, targetItinerary) =
            CreateSetup();

        var sourceSegment = sourceItinerary.Segments.Single();
        var targetSegment = targetItinerary.Segments.Single();

        var originalProposal = sourceItinerary.SubmitProposal(
            sourceSegment.Id,
            "owner",
            "Museum tour",
            "Visit to the city museum",
            43,
            11).Value!;

        if (isApproved)
            originalProposal.TransitionTo(new ApprovedProposalState());

        repository.Items.Add(sourceItinerary);
        repository.Items.Add(targetItinerary);

        var request = new SubmitExperienceProposalRequest(
            originalProposal.Title,
            originalProposal.Description,
            originalProposal.Latitude,
            originalProposal.Longitude,
            originalProposal.PricingType.ToString(),
            originalProposal.Price,
            originalProposal.DurationMinutes);

        // Act
        var result = await service.CopyProposalAsync(
            sourceItinerary.Id,
            originalProposal.Id,
            targetItinerary.Id,
            targetSegment.Id,
            request,
            "owner");

        // Assert
        result.IsSuccess.Should().BeTrue();

        var copiedProposal = targetItinerary.Proposals.Single();

        copiedProposal.Id.Should().NotBe(originalProposal.Id);
        copiedProposal.OperatorId.Should().Be("owner");
        copiedProposal.ItineraryId.Should().Be(targetItinerary.Id);
        copiedProposal.SegmentId.Should().Be(targetSegment.Id);

        copiedProposal.Title.Should().Be(originalProposal.Title);
        copiedProposal.Description.Should().Be(originalProposal.Description);
        copiedProposal.Latitude.Should().Be(originalProposal.Latitude);
        copiedProposal.Longitude.Should().Be(originalProposal.Longitude);

        copiedProposal.Status.Should().Be(ProposalStatus.PendingApproval);
        copiedProposal.SourceProposalId.Should().Be(originalProposal.Id);
        copiedProposal.CopiedAtUtc.Should().NotBeNull();

        originalProposal.Status.Should().Be(
            isApproved
                ? ProposalStatus.Approved
                : ProposalStatus.PendingApproval);

        repository.SaveCount.Should().Be(1);
    }

    [Fact]
    public async Task AC02_CopyContainsAllDataModifiedByOperator()
    {
        // Arrange
        var (service, repository, sourceItinerary, targetItinerary) =
            CreateSetup();

        var sourceSegment = sourceItinerary.Segments.Single();
        var targetSegment = targetItinerary.Segments.Single();

        var originalProposal = sourceItinerary.SubmitProposal(
            sourceSegment.Id,
            "owner",
            "Original title",
            "Original description",
            43,
            11).Value!;

        repository.Items.Add(sourceItinerary);
        repository.Items.Add(targetItinerary);

        var request = new SubmitExperienceProposalRequest(
            "Modified museum tour",
            "A new description for the museum tour",
            45.4642,
            9.1900,
            "Paid",
            30m,
            90,
            new List<ExperienceTimeSlotRequest?>
            {
                new(
                    "Tuesday",
                    new TimeOnly(9, 0),
                    new TimeOnly(11, 0))
            });

        // Act
        var result = await service.CopyProposalAsync(
            sourceItinerary.Id,
            originalProposal.Id,
            targetItinerary.Id,
            targetSegment.Id,
            request,
            "owner");

        // Assert
        result.IsSuccess.Should().BeTrue();

        var copiedProposal = targetItinerary.Proposals.Single();

        copiedProposal.Title.Should().Be("Modified museum tour");
        copiedProposal.Description.Should().Be(
            "A new description for the museum tour");

        copiedProposal.Latitude.Should().Be(45.4642);
        copiedProposal.Longitude.Should().Be(9.1900);

        copiedProposal.PricingType.ToString().Should().Be("Paid");
        copiedProposal.Price.Should().Be(30m);

        copiedProposal.DurationMinutes.Should().Be(90);

        copiedProposal.TimeSlots.Should().HaveCount(1);

        var copiedSlot = copiedProposal.TimeSlots.Single();

        copiedSlot.Day.Should().Be(DayOfWeek.Tuesday);
        copiedSlot.StartTime.Should().Be(new TimeOnly(9, 0));
        copiedSlot.EndTime.Should().Be(new TimeOnly(11, 0));

        copiedProposal.Status.Should().Be(ProposalStatus.PendingApproval);

        // The original proposal must remain unchanged.
        originalProposal.Title.Should().Be("Original title");
        originalProposal.Description.Should().Be("Original description");
        originalProposal.Latitude.Should().Be(43);
        originalProposal.Longitude.Should().Be(11);

        repository.SaveCount.Should().Be(1);
    }

    [Theory]
    [MemberData(nameof(InvalidProposalData))]
    public async Task AC02_CopyRejectsInvalidProposalData(
        string? title,
        string? description,
        double latitude,
        double longitude,
        string pricingType,
        decimal? price,
        int? durationMinutes)
    {
        // Arrange
        var (service, repository, sourceItinerary, targetItinerary) =
            CreateSetup();

        var sourceSegment = sourceItinerary.Segments.Single();
        var targetSegment = targetItinerary.Segments.Single();

        var originalProposal = sourceItinerary.SubmitProposal(
            sourceSegment.Id,
            "owner",
            "Original title",
            "Original description",
            43,
            11).Value!;

        repository.Items.Add(sourceItinerary);
        repository.Items.Add(targetItinerary);

        var request = new SubmitExperienceProposalRequest(
            title,
            description,
            latitude,
            longitude,
            pricingType,
            price,
            durationMinutes);

        // Act
        var result = await service.CopyProposalAsync(
            sourceItinerary.Id,
            originalProposal.Id,
            targetItinerary.Id,
            targetSegment.Id,
            request,
            "owner");

        // Assert
        result.IsFailure.Should().BeTrue();
        targetItinerary.Proposals.Should().BeEmpty();
        repository.SaveCount.Should().Be(0);
    }

    public static IEnumerable<object?[]> InvalidProposalData =>
        new List<object?[]>
        {
            new object?[] { null, "Valid description", 43d, 11d, "Free", null, 60 },
            new object?[] { "Valid title", null, 43d, 11d, "Free", null, 60 },
            new object?[] { "Valid title", "Valid description", 91d, 11d, "Free", null, 60 },
            new object?[] { "Valid title", "Valid description", 43d, 181d, "Free", null, 60 },
            new object?[] { "Valid title", "Valid description", 43d, 11d, "Paid", 0m, 60 },
            new object?[] { "Valid title", "Valid description", 43d, 11d, "Invalid", null, 60 },
            new object?[] { "Valid title", "Valid description", 43d, 11d, "Free", null, 0 }
        };

    [Fact]
    public async Task AC02_CopyRejectsInvalidTimeSlot()
    {
        // Arrange
        var (service, repository, sourceItinerary, targetItinerary) =
            CreateSetup();

        var sourceSegment = sourceItinerary.Segments.Single();
        var targetSegment = targetItinerary.Segments.Single();

        var originalProposal = sourceItinerary.SubmitProposal(
            sourceSegment.Id,
            "owner",
            "Original title",
            "Original description",
            43,
            11).Value!;

        repository.Items.Add(sourceItinerary);
        repository.Items.Add(targetItinerary);

        var request = new SubmitExperienceProposalRequest(
            "Copied title",
            "Copied description",
            43,
            11,
            "Free",
            null,
            60,
            new List<ExperienceTimeSlotRequest?>
            {
                new(
                    "NotADay",
                    new TimeOnly(9, 0),
                    new TimeOnly(11, 0))
            });

        // Act
        var result = await service.CopyProposalAsync(
            sourceItinerary.Id,
            originalProposal.Id,
            targetItinerary.Id,
            targetSegment.Id,
            request,
            "owner");

        // Assert
        result.IsFailure.Should().BeTrue();
        targetItinerary.Proposals.Should().BeEmpty();
        repository.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task AC02_CopyRejectsOverlappingTimeSlots()
    {
        // Arrange
        var (service, repository, sourceItinerary, targetItinerary) =
            CreateSetup();

        var sourceSegment = sourceItinerary.Segments.Single();
        var targetSegment = targetItinerary.Segments.Single();

        var originalProposal = sourceItinerary.SubmitProposal(
            sourceSegment.Id,
            "owner",
            "Original title",
            "Original description",
            43,
            11).Value!;

        repository.Items.Add(sourceItinerary);
        repository.Items.Add(targetItinerary);

        var request = new SubmitExperienceProposalRequest(
            "Copied title",
            "Copied description",
            43,
            11,
            "Free",
            null,
            60,
            new List<ExperienceTimeSlotRequest?>
            {
                new(
                    "Tuesday",
                    new TimeOnly(9, 0),
                    new TimeOnly(11, 0)),
                new(
                    "Tuesday",
                    new TimeOnly(10, 0),
                    new TimeOnly(12, 0))
            });

        // Act
        var result = await service.CopyProposalAsync(
            sourceItinerary.Id,
            originalProposal.Id,
            targetItinerary.Id,
            targetSegment.Id,
            request,
            "owner");

        // Assert
        result.IsFailure.Should().BeTrue();
        targetItinerary.Proposals.Should().BeEmpty();
        repository.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task AC03_ValidCopyIsSavedAsNewPendingProposalWithoutChangingOriginal()
    {
        // Arrange
        var (service, repository, sourceItinerary, targetItinerary) =
            CreateSetup();

        var sourceSegment = sourceItinerary.Segments.Single();
        var targetSegment = targetItinerary.Segments.Single();

        var originalProposal = sourceItinerary.SubmitProposal(
            sourceSegment.Id,
            "owner",
            "Original museum tour",
            "Original museum description",
            43,
            11).Value!;

        var originalId = originalProposal.Id;
        var originalTitle = originalProposal.Title;
        var originalDescription = originalProposal.Description;
        var originalLatitude = originalProposal.Latitude;
        var originalLongitude = originalProposal.Longitude;
        var originalStatus = originalProposal.Status;

        repository.Items.Add(sourceItinerary);
        repository.Items.Add(targetItinerary);

        var request = new SubmitExperienceProposalRequest(
            "Copied museum tour",
            "Updated museum description",
            45.4642,
            9.1900,
            "Paid",
            25m,
            90);

        // Act
        var result = await service.CopyProposalAsync(
            sourceItinerary.Id,
            originalProposal.Id,
            targetItinerary.Id,
            targetSegment.Id,
            request,
            "owner");

        // Assert
        result.IsSuccess.Should().BeTrue();

        var copiedProposal = targetItinerary.Proposals.Single();

        // The copy must be a new proposal.
        copiedProposal.Id.Should().NotBe(originalId);

        // The copy must belong to the authenticated operator.
        copiedProposal.OperatorId.Should().Be("owner");

        // The copy must belong to the selected itinerary and segment.
        copiedProposal.ItineraryId.Should().Be(targetItinerary.Id);
        copiedProposal.SegmentId.Should().Be(targetSegment.Id);

        // The copy must contain the submitted data.
        copiedProposal.Title.Should().Be("Copied museum tour");
        copiedProposal.Description.Should().Be("Updated museum description");
        copiedProposal.Latitude.Should().Be(45.4642);
        copiedProposal.Longitude.Should().Be(9.1900);
        copiedProposal.PricingType.ToString().Should().Be("Paid");
        copiedProposal.Price.Should().Be(25m);
        copiedProposal.DurationMinutes.Should().Be(90);

        // The copy must be pending approval.
        copiedProposal.Status.Should().Be(ProposalStatus.PendingApproval);

        // The original proposal must remain unchanged.
        originalProposal.Id.Should().Be(originalId);
        originalProposal.Title.Should().Be(originalTitle);
        originalProposal.Description.Should().Be(originalDescription);
        originalProposal.Latitude.Should().Be(originalLatitude);
        originalProposal.Longitude.Should().Be(originalLongitude);
        originalProposal.Status.Should().Be(originalStatus);

        // The repository must save the new proposal.
        repository.SaveCount.Should().Be(1);
    }

    [Fact]
    public async Task AC04_CopyToSameSegmentIsRejected()
    {
        // Arrange
        var (service, repository, sourceItinerary, _) =
            CreateSetup();

        var sourceSegment = sourceItinerary.Segments.Single();

        var originalProposal = sourceItinerary.SubmitProposal(
            sourceSegment.Id,
            "owner",
            "Original museum tour",
            "Original museum description",
            43,
            11).Value!;

        repository.Items.Add(sourceItinerary);

        var request = new SubmitExperienceProposalRequest(
            "Copied museum tour",
            "Copied museum description",
            45.4642,
            9.1900,
            "Paid",
            25m,
            90);

        // Store original data to verify that it remains unchanged.
        var originalId = originalProposal.Id;
        var originalTitle = originalProposal.Title;
        var originalStatus = originalProposal.Status;

        // Act
        var result = await service.CopyProposalAsync(
            sourceItinerary.Id,
            originalProposal.Id,
            sourceItinerary.Id,
            sourceSegment.Id,
            request,
            "owner");

        // Assert
        result.IsFailure.Should().BeTrue();

        result.Errors.Should().Contain(
            "A proposal cannot be copied to the same segment as the original proposal.");

        // No new proposal must be created.
        sourceItinerary.Proposals.Should().HaveCount(1);

        // The original proposal must remain unchanged.
        originalProposal.Id.Should().Be(originalId);
        originalProposal.Title.Should().Be(originalTitle);
        originalProposal.Status.Should().Be(originalStatus);

        // No save operation must be performed.
        repository.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task AC05_CopyProposalNotOwnedByOperatorIsRejected()
    {
        // Arrange
        var (service, repository, sourceItinerary, targetItinerary) =
            CreateSetup();

        var sourceSegment = sourceItinerary.Segments.Single();
        var targetSegment = targetItinerary.Segments.Single();

        var originalProposal = sourceItinerary.SubmitProposal(
            sourceSegment.Id,
            "another-owner",
            "Original museum tour",
            "Original museum description",
            43,
            11).Value!;

        repository.Items.Add(sourceItinerary);
        repository.Items.Add(targetItinerary);

        var request = new SubmitExperienceProposalRequest(
            "Copied museum tour",
            "Copied museum description",
            45.4642,
            9.1900,
            "Paid",
            25m,
            90);

        // Act
        var result = await service.CopyProposalAsync(
            sourceItinerary.Id,
            originalProposal.Id,
            targetItinerary.Id,
            targetSegment.Id,
            request,
            "owner");

        // Assert
        result.IsFailure.Should().BeTrue();

        result.Errors.Should().Contain(
            "Only the proposal owner can copy it.");

        targetItinerary.Proposals.Should().BeEmpty();

        sourceItinerary.Proposals.Should().ContainSingle()
            .Which.Id.Should().Be(originalProposal.Id);

        repository.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task AC05_CopyToNonExistingSegmentIsRejected()
    {
        // Arrange
        var (service, repository, sourceItinerary, targetItinerary) =
            CreateSetup();

        var sourceSegment = sourceItinerary.Segments.Single();

        var originalProposal = sourceItinerary.SubmitProposal(
            sourceSegment.Id,
            "owner",
            "Original museum tour",
            "Original museum description",
            43,
            11).Value!;

        repository.Items.Add(sourceItinerary);
        repository.Items.Add(targetItinerary);

        var nonExistingSegmentId = Guid.NewGuid();

        var request = new SubmitExperienceProposalRequest(
            "Copied museum tour",
            "Copied museum description",
            45.4642,
            9.1900,
            "Paid",
            25m,
            90);

        // Act
        var result = await service.CopyProposalAsync(
            sourceItinerary.Id,
            originalProposal.Id,
            targetItinerary.Id,
            nonExistingSegmentId,
            request,
            "owner");

        // Assert
        result.IsFailure.Should().BeTrue();

        result.Errors.Should().Contain(
            "The specified segment does not belong to this itinerary.");

        targetItinerary.Proposals.Should().BeEmpty();

        sourceItinerary.Proposals.Should().ContainSingle()
            .Which.Id.Should().Be(originalProposal.Id);

        repository.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task AC05_CopyToClosedItineraryIsRejected()
    {
        // Arrange
        var (service, repository, sourceItinerary, targetItinerary) =
            CreateSetup();

        var sourceSegment = sourceItinerary.Segments.Single();
        var targetSegment = targetItinerary.Segments.Single();

        var originalProposal = sourceItinerary.SubmitProposal(
            sourceSegment.Id,
            "owner",
            "Original museum tour",
            "Original museum description",
            43,
            11).Value!;

        // Close participation on the target itinerary.
        var closeResult = targetItinerary.CloseParticipation("target-editor");
        closeResult.IsSuccess.Should().BeTrue();

        repository.Items.Add(sourceItinerary);
        repository.Items.Add(targetItinerary);

        var request = new SubmitExperienceProposalRequest(
            "Copied museum tour",
            "Copied museum description",
            45.4642,
            9.1900,
            "Paid",
            25m,
            90);

        // Act
        var result = await service.CopyProposalAsync(
            sourceItinerary.Id,
            originalProposal.Id,
            targetItinerary.Id,
            targetSegment.Id,
            request,
            "owner");

        // Assert
        result.IsFailure.Should().BeTrue();

        targetItinerary.Proposals.Should().BeEmpty();

        sourceItinerary.Proposals.Should().ContainSingle()
            .Which.Id.Should().Be(originalProposal.Id);

        repository.SaveCount.Should().Be(0);
    }

    // AC06:
    // La copia deve mantenere un riferimento alla proposta originale
    // e registrare la data e l'ora in cui è stata effettuata.
    [Fact]
    public async Task AC06_CopyPreservesOriginalReferenceAndCopyTimestamp()
    {
        // Arrange
        var (service, repository, sourceItinerary, targetItinerary) =
            CreateSetup();

        var sourceSegment = sourceItinerary.Segments.Single();
        var targetSegment = targetItinerary.Segments.Single();

        var originalProposal = sourceItinerary.SubmitProposal(
            sourceSegment.Id,
            "owner",
            "Original museum tour",
            "Original museum description",
            43,
            11).Value!;

        var originalId = originalProposal.Id;
        var originalStatus = originalProposal.Status;
        var originalTitle = originalProposal.Title;

        repository.Items.Add(sourceItinerary);
        repository.Items.Add(targetItinerary);

        var request = new SubmitExperienceProposalRequest(
            "Copied museum tour",
            "Copied museum description",
            45.4642,
            9.1900,
            "Paid",
            25m,
            90);

        // Act
        var result = await service.CopyProposalAsync(
            sourceItinerary.Id,
            originalProposal.Id,
            targetItinerary.Id,
            targetSegment.Id,
            request,
            "owner");

        // Assert
        result.IsSuccess.Should().BeTrue();

        var copiedProposal = targetItinerary.Proposals.Single();

        // La copia deve essere una nuova entità, distinta dall'originale.
        copiedProposal.Id.Should().NotBe(originalProposal.Id);

        // Deve essere conservato il riferimento alla proposta sorgente.
        copiedProposal.SourceProposalId.Should().Be(originalId);

        // Deve essere registrato il momento della copia.
        copiedProposal.CopiedAtUtc.Should().NotBeNull();
        copiedProposal.CopiedAtUtc!.Value.Kind.Should().Be(DateTimeKind.Utc);

        // La copia non deve modificare la proposta originale.
        originalProposal.Id.Should().Be(originalId);
        originalProposal.Title.Should().Be(originalTitle);
        originalProposal.Status.Should().Be(originalStatus);

        repository.SaveCount.Should().Be(1);
    }

    // AC06:
    // La copia e l'originale devono essere indipendenti.
    // Una modifica ai dati o alle fasce orarie della copia
    // non deve modificare quelli della proposta originale.
    [Fact]
    public async Task AC06_CopiedProposalHasIndependentDataAndTimeSlots()
    {
        // Arrange
        var (service, repository, sourceItinerary, targetItinerary) =
            CreateSetup();

        var sourceSegment = sourceItinerary.Segments.Single();
        var targetSegment = targetItinerary.Segments.Single();

        var originalProposal = sourceItinerary.SubmitProposal(
            sourceSegment.Id,
            "owner",
            "Original museum tour",
            "Original museum description",
            43,
            11,
            ExperiencePricingType.Paid,
            20m,
            60,
            timeSlots: new[]
            {
                ExperienceTimeSlot.Create(
                    "Tuesday",
                    new TimeOnly(9, 0),
                    new TimeOnly(11, 0)).Value!
            }).Value!;

        var originalSlot = originalProposal.TimeSlots.Single();
        var originalSlotId = originalSlot.Id;

        repository.Items.Add(sourceItinerary);
        repository.Items.Add(targetItinerary);

        var request = new SubmitExperienceProposalRequest(
            "Copied museum tour",
            "Copied museum description",
            45.4642,
            9.1900,
            "Paid",
            25m,
            90,
            new List<ExperienceTimeSlotRequest?>
            {
                new(
                    "Wednesday",
                    new TimeOnly(14, 0),
                    new TimeOnly(16, 0))
            });

        // Act
        var result = await service.CopyProposalAsync(
            sourceItinerary.Id,
            originalProposal.Id,
            targetItinerary.Id,
            targetSegment.Id,
            request,
            "owner");

        // Assert
        result.IsSuccess.Should().BeTrue();

        var copiedProposal = targetItinerary.Proposals.Single();
        var copiedSlot = copiedProposal.TimeSlots.Single();

        // La copia deve avere un ID diverso dall'originale.
        copiedProposal.Id.Should().NotBe(originalProposal.Id);

        // Anche la fascia oraria deve essere una nuova entità,
        // con un ID diverso da quello della fascia originale.
        copiedSlot.Id.Should().NotBe(originalSlotId);

        // La fascia oraria della copia deve contenere i dati inviati.
        copiedSlot.Day.Should().Be(DayOfWeek.Wednesday);
        copiedSlot.StartTime.Should().Be(new TimeOnly(14, 0));
        copiedSlot.EndTime.Should().Be(new TimeOnly(16, 0));

        // I dati della proposta originale devono restare invariati.
        originalProposal.Title.Should().Be("Original museum tour");
        originalProposal.Description.Should().Be("Original museum description");
        originalProposal.Latitude.Should().Be(43);
        originalProposal.Longitude.Should().Be(11);
        originalProposal.Price.Should().Be(20m);
        originalProposal.DurationMinutes.Should().Be(60);

        // Anche la fascia oraria originale deve restare invariata.
        originalProposal.TimeSlots.Should().ContainSingle();

        var unchangedOriginalSlot = originalProposal.TimeSlots.Single();

        unchangedOriginalSlot.Id.Should().Be(originalSlotId);
        unchangedOriginalSlot.Day.Should().Be(DayOfWeek.Tuesday);
        unchangedOriginalSlot.StartTime.Should().Be(new TimeOnly(9, 0));
        unchangedOriginalSlot.EndTime.Should().Be(new TimeOnly(11, 0));

        repository.SaveCount.Should().Be(1);
    }

    private static (
        ItineraryService,
        InMemoryItineraryRepository,
        Itinerary,
        Itinerary) CreateSetup()
    {
        var repository = new InMemoryItineraryRepository();

        var sourceItinerary = CreateOpenItinerary(
            "Source itinerary",
            "source-editor");

        var targetItinerary = CreateOpenItinerary(
            "Target itinerary",
            "target-editor");

        return (
            new ItineraryService(repository),
            repository,
            sourceItinerary,
            targetItinerary);
    }

    private static Itinerary CreateOpenItinerary(
        string title,
        string editorId)
    {
        var itinerary = Itinerary.CreateDraft(
            title,
            "Nature",
            "Route",
            "Italy",
            editorId).Value!;

        itinerary.AddStop("First", "Start", 41, 12);
        itinerary.AddStop("Second", "End", 42, 13);

        itinerary.Publish();
        itinerary.OpenParticipation(editorId);

        return itinerary;
    }
}
