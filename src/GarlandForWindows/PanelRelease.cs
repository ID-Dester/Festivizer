namespace GarlandForWindows;

internal static class PanelRelease
{
    // Hide and close are independent: an exception in one must not skip the other.
    internal static bool TryRelease(Action hide, Action close, Func<bool> hasLiveHandle, Action<Exception> onError)
    {
        try { hide(); } catch (Exception e) { onError(e); }
        try { close(); } catch (Exception e) { onError(e); }
        try { return !hasLiveHandle(); } catch (Exception e) { onError(e); return false; }
    }
}
