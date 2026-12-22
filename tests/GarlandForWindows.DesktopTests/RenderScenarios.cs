using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GarlandForWindows;

internal static class RenderScenarios
{
    internal static void Run()
    {
        const int width = 400, height = 180;
        var visual = new GarlandVisual(true);
        visual.RenderFailed += error => throw error;
        byte[] Draw(FrameDrawing drawing)
        {
            visual.SetDrawing(drawing);
            visual.Measure(new Size(width, height));
            visual.Arrange(new Rect(0, 0, width, height));
            visual.UpdateLayout();
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            var pixels = new byte[width * height * 4];
            bitmap.CopyPixels(pixels, width * 4, 0);
            return pixels;
        }
        static bool Painted(byte[] pixels, int left, int top, int right, int bottom)
        {
            for (int y = top; y < bottom; y++)
                for (int x = left; x < right; x++)
                    if (pixels[(y * width + x) * 4 + 3] != 0) return true;
            return false;
        }
        var fitted = new FrameDrawing(FrameMode.Fitted, 96, new() { Right = width, Bottom = height },
            new() { Left = 240, Right = width, Bottom = 44 }, 4, 0);
        var restored = fitted with { Mode = FrameMode.Restored, InsetDip = 12, RadiusDip = 8 };
        var max = fitted with { Mode = FrameMode.Maximized,
            Clip = new() { Top = 48, Right = width - 20, Bottom = height - 20 } };
        var sides = Draw(max);
        if (!Painted(sides, 0, 48, 12, 150) || !Painted(sides, 365, 48, 380, 150) ||
            Painted(sides, 0, 0, width, 48) || Painted(sides, 380, 0, width, height) ||
            Painted(sides, 0, 160, width, height) || Painted(sides, 60, 120, 330, height))
            throw new Exception("W-T3 maximized tabs, scroll and taskbar exclusions");
        var unreserved = Draw(max with { Clip = max.Clip with { Bottom = height } });
        if (!Painted(unreserved, 50, 170, 330, height)) throw new Exception("W-T3 hidden taskbar did not restore bottom");
        var first = Draw(restored);
        var edge = Draw(fitted);
        if (!Painted(edge, 0, 0, 240, 6) || Painted(edge, 240, 0, width, 44) ||
            !Painted(edge, 393, 50, width, height) || first.SequenceEqual(edge))
            throw new Exception("Fitted edge or caption mask incorrect");
        var cropped = Draw(fitted with { Clip = fitted.Clip with { Left = 8, Right = 391 } });
        if (Painted(cropped, 0, 0, 8, height) || Painted(cropped, 391, 0, width, height) ||
            !Painted(cropped, 8, 0, 200, 12)) throw new Exception("Glow outside Work");
        if (!Draw(restored).SequenceEqual(first) || Draw(restored with { RadiusDip = 0 }).SequenceEqual(first))
            throw new Exception("Corner or mode cache stale");
        visual.Configure(new Settings { Theme = "warmWhite" });
        var warm = Draw(restored);
        if (warm.SequenceEqual(first)) throw new Exception("Theme cache stale");
        visual.Animate(1);
        if (Draw(restored).SequenceEqual(warm)) throw new Exception("Retained Twinkle did not advance");
        visual.Configure(new Settings { AnimationMode = "wave", BulbDensityPercent = 150 });
        var wave = Draw(restored);
        visual.Animate(2.5);
        if (Draw(restored).SequenceEqual(wave)) throw new Exception("Retained Wave did not advance");
        visual.Animate(1);
        if (!Draw(restored).SequenceEqual(wave)) throw new Exception("Wave phase drift");
        visual.Configure(new Settings { Theme = "warmWhite", AnimationMode = "colorCycle" });
        visual.Phase = 0;
        var start = Draw(restored);
        visual.Animate(4);
        if (Draw(restored).SequenceEqual(start)) throw new Exception("Cycle did not change shared brushes");
        visual.Phase = 12;
        visual.InvalidateVisual();
        if (!Draw(restored).SequenceEqual(start)) throw new Exception("Cycle seam");
        visual.Configure(new Settings { Theme = "warmWhite", AnimationMode = "colorCycle", BrightnessPercent = 50 });
        var dim = Draw(restored);
        visual.Animate(4);
        if (dim.SequenceEqual(start) || dim.SequenceEqual(Draw(restored)) ||
            dim.Where((_, i) => i % 4 == 2).Sum(p => (int)p) >= start.Where((_, i) => i % 4 == 2).Sum(p => (int)p))
            throw new Exception("Cycle brightness or retained phase");
        VisualTreeHelper.SetRootDpi(visual, new DpiScale(2, 2));
        var scaled = Draw(fitted with { Dpi = 192 });
        if (Painted(scaled, 200, 0, width, height) || !Painted(scaled, 0, 0, 100, 8))
            throw new Exception("DPI clip was not rescaled");
        visual.SetDrawing(restored with { Dpi = 192 });
        visual.Arrange(new Rect(0, 0, 35, 38));
        var small = new RenderTargetBitmap(40, 40, 96, 96, PixelFormats.Pbgra32);
        visual.UpdateLayout();
        small.Render(visual);
        var data = new byte[40 * 40 * 4];
        small.CopyPixels(data, 160, 0);
        if (!data.Any(b => b != 0)) throw new Exception("Small rounded contour missing");
    }
}
