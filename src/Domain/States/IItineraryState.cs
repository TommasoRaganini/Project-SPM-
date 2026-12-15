namespace Domain.States;

public interface IItineraryState
{
    ItineraryStatus Status { get; }
    bool IsVisibleInPublicCatalog { get; }
    bool CanEditStops { get; }
    bool CanManageParticipation { get; }
    bool CanPublish(int validStopsCount);
}


