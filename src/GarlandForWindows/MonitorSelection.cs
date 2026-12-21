namespace GarlandForWindows;

// Rectangles are physical desktop coordinates; keys identify surfaces in this snapshot.
internal readonly record struct MonitorSurface(string Key, Native.Rect Bounds, uint Dpi, bool Primary, Native.Rect Work = default, int? FrameBottom = null);

internal static class MonitorSelection
{
    internal static MonitorSurface? ForWindow(Native.Rect window, IEnumerable<MonitorSurface> surfaces, string? previousKey)
    {
        return surfaces.Select(surface => (Surface: surface, Area: Intersection(window, surface.Bounds)))
            .Where(item => item.Area > 0)
            .OrderByDescending(item => item.Area)
            .ThenByDescending(item => item.Surface.Key == previousKey)
            .ThenByDescending(item => item.Surface.Primary)
            .ThenBy(item => item.Surface.Key, StringComparer.Ordinal)
            .Select(item => (MonitorSurface?)item.Surface)
            .FirstOrDefault();
    }

    private static long Intersection(Native.Rect a, Native.Rect b)
    {
        long width = Math.Max(0L, (long)Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left));
        long height = Math.Max(0L, (long)Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top));
        return checked(width * height);
    }
}
