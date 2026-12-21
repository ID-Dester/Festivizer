namespace GarlandForWindows;

internal sealed class AnimationPhase
{
    private double last, rate;
    internal double Seconds { get; private set; }

    internal void Update(double now, int speed, bool running)
    {
        Seconds += (now - last) * rate;
        last = now;
        rate = running ? speed / 100.0 : 0;
    }

    internal void Align(double seconds) => Seconds = seconds;
}

internal static class Animation
{
    private static readonly int[] Classic = [0xff4137, 0x46e16e, 0xffd22d, 0x4196ff];
    private static readonly int[] Multi = [0xff4137, 0xff923d, 0xffd22d, 0x46e16e, 0x4196ff, 0xbe78ff];
    private static readonly int[] Warm = [0xffe1a6, 0xffcd86, 0xffefd0];
    private static readonly int[] Cold = [0xdceeff, 0xb9dbff, 0xf2faff];

    internal static ReadOnlySpan<int> Palette(Settings s)
    {
        int count = s.AnimationMode == "colorCycle" ? 3 : 1;
        return s.Theme switch {
            "warmWhite" => Warm.AsSpan(0, count),
            "coldWhite" => Cold.AsSpan(0, count),
            "multicolor" => Multi,
            _ => Classic
        };
    }

    internal static double Intensity(Settings s, double seconds, int index, int side, double distance)
        => s.BrightnessPercent / 100.0 * (s.AnimationMode switch {
            "twinkle" => .55 + .45 * (Math.Sin(seconds * 1.7 + index * 2.13 + side) + 1) / 2,
            "wave" => .35 + .65 * (Math.Cos(Math.Tau * (seconds / 6 - distance)) + 1) / 2,
            _ => 1
        });

    internal static int Cycle(ReadOnlySpan<int> palette, int offset, double seconds)
    {
        double position = seconds % 12 / 12 * palette.Length;
        int index = (offset + (int)position) % palette.Length;
        int a = palette[index], b = palette[(index + 1) % palette.Length];
        double t = position - (int)position;
        int Mix(int shift) => (int)Math.Round(((a >> shift) & 255) * (1 - t) + ((b >> shift) & 255) * t);
        return (Mix(16) << 16) | (Mix(8) << 8) | Mix(0);
    }
}
