namespace GarlandForWindows;

// Requires two equal, current observations 50–150 ms apart before allowing a show.
internal sealed class PanelConfirmation<T> where T : struct, IEquatable<T>
{
    private T previous;
    private long firstSeen;
    private bool hasObservation, confirmed;
    internal bool Observe(T value, long now)
    {
        if (!hasObservation || !previous.Equals(value)) { previous = value; firstSeen = now; hasObservation = true; confirmed = false; return false; }
        if (confirmed) return true;
        long elapsed = now - firstSeen;
        if (elapsed is >= 50 and <= 150) return confirmed = true;
        if (elapsed > 150 || elapsed < 0) firstSeen = now;
        return false;
    }
    internal void Reset() { hasObservation = false; confirmed = false; }
}
