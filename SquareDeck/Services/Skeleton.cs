using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace SquareDeck.Services;

/// <summary>
/// A soft sheen that sweeps across the place where a picture is still on its way (a cover, a store banner), instead
/// of an empty box. Taken away when the picture arrives, or by itself after a while if it never does.
/// </summary>
public static class Skeleton
{
    /// <summary>Settings > Look > Shimmer while pictures load.</summary>
    public static bool On => MainWindow.CurrentSettings?.LoadingSkeletons != false;

    /// <summary>The sheen itself: fills whatever it's put in. Still (no sweep) with Reduce motion.</summary>
    public static FrameworkElement Make()
    {
        var sheen = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0.35) };
        var quiet = Color.FromArgb(0x2A, 0x90, 0x98, 0xA4);
        sheen.GradientStops.Add(new GradientStop(quiet, 0));
        sheen.GradientStops.Add(new GradientStop(Color.FromArgb(0x66, 0xC8, 0xD0, 0xDC), 0.5));
        sheen.GradientStops.Add(new GradientStop(quiet, 1));
        var slide = new TranslateTransform(0, 0);
        sheen.RelativeTransform = slide;
        var face = new Rectangle { Fill = sheen, IsHitTestVisible = false };
        if (!Theme.ReduceMotion)
            slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-1, 1, TimeSpan.FromSeconds(1.3)) { RepeatBehavior = RepeatBehavior.Forever });
        return face;
    }

    /// <summary>
    /// Puts a sheen into <paramref name="panel"/> at <paramref name="index"/> (under the picture) and gives it back for
    /// <see cref="Stop"/>. Null when the setting is off.
    /// </summary>
    public static FrameworkElement? Start(Panel panel, int index = 0, double seconds = 20)
    {
        if (!On) return null;
        var face = Make();
        panel.Children.Insert(Math.Clamp(index, 0, panel.Children.Count), face);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        timer.Tick += (_, _) => { timer.Stop(); Stop(face); };
        timer.Start();
        return face;
    }

    public static void Stop(FrameworkElement? face)
    {
        if (face == null) return;
        if (face is Rectangle { Fill: LinearGradientBrush { RelativeTransform: TranslateTransform slide } }) slide.BeginAnimation(TranslateTransform.XProperty, null);
        (face.Parent as Panel)?.Children.Remove(face);
    }
}
