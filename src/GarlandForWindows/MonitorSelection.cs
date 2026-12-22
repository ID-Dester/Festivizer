namespace GarlandForWindows;

// Rectangles are physical desktop coordinates; keys identify surfaces in this snapshot.
internal readonly record struct MonitorSurface(string Key, Native.Rect Bounds, uint Dpi, bool Primary, Native.Rect Work = default, int? FrameBottom = null);

internal static class MonitorSelection
{
    internal static MonitorSurface? ForWindow(Native.Rect window, IReadOnlyList<MonitorSurface> surfaces, string? previousKey)
    {
        MonitorSurface? best = null;
        long largest = 0;
        for (int i = 0; i < surfaces.Count; i++) {
            var candidate = surfaces[i];
            long area = Intersection(window, candidate.Bounds);
            if (area == 0 || area < largest) continue;
            if (area == largest && best is { } current) {
                if (current.Key == previousKey) continue;
                if (candidate.Key != previousKey && (candidate.Primary != current.Primary
                    ? current.Primary : string.CompareOrdinal(candidate.Key, current.Key) >= 0)) continue;
            }
            best = candidate;
            largest = area;
        }
        return best;
    }

    private static long Intersection(Native.Rect a, Native.Rect b)
    {
        long width = Math.Max(0L, (long)Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left));
        long height = Math.Max(0L, (long)Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top));
        return checked(width * height);
    }
}
