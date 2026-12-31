namespace Hearth.Core.Sim;

/// <summary>Derive the picture from active use, including residents outside the camera.
/// The short afterglow belongs to the display and is never saved.</summary>
public sealed class TelevisionPower
{
    double _remaining;
    long _world;

    public bool Update(SimSnapshot snapshot, string id, double seconds)
    {
        if (_world != snapshot.WorldVersion) _remaining = 0;
        _world = snapshot.WorldVersion;
        foreach (var person in snapshot.Agents)
        {
            if (person.Action != "use" || person.Clip != "watch" || person.ObjectId != id) continue;
            // Match the seated part of the enter and exit blends in Placing.SitOn.
            if (person.Stage == "enter" && person.StageTime < .364 * ObjectActions.ENTER_SECONDS["watch"]) continue;
            // A newly placed screen must not inherit someone leaving the previous one.
            if (person.Stage == "exit" && (_remaining <= 0 || person.StageTime > .244 * ObjectActions.EXIT_SECONDS["watch"])) continue;
            _remaining = .35;
            return true;
        }
        _remaining -= seconds;
        return _remaining > 0;
    }
}
