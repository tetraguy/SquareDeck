using System.Windows;
using System.Windows.Controls;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// "Customize the hero artwork" on Home (HeroLook): both pictures that can show it, the styles' (HeroImage) and the
/// layouts' (_uiArt), sit in a holder of their own, and only the holder is shaped, moved and faded.
/// </summary>
public partial class MainWindow
{
    private Grid? _heroHolder, _uiArtHolder;
    private double _uiArtSide; // what the layout keeps free at the left (Desktop's sidebar)
    private string _heroLookKey = "";

    /// <summary>Puts a holder around something in the window's grid, in the same place.</summary>
    private static Grid? HoldArt(FrameworkElement art)
    {
        if (art.Parent is not Grid parent) return null;
        int index = parent.Children.IndexOf(art);
        parent.Children.Remove(art);
        var holder = new Grid { IsHitTestVisible = false };
        Place(holder, Grid.GetRow(art), Grid.GetRowSpan(art));
        Place(art, 0);
        holder.Children.Add(art);
        parent.Children.Insert(index, holder);
        return holder;
    }

    /// <summary>The styles' artwork gets its holder once, after its cache layer is around it.</summary>
    private void HoldHeroArt()
    {
        if (_heroHost == null || _heroHolder != null) return;
        _heroHolder = HoldArt(_heroHost);
        RootGrid.SizeChanged += (_, _) => ApplyHeroLook();
        ApplyHeroLook();
    }

    /// <summary>The layout was just applied: what it keeps free at the left is noted, then the look goes on.</summary>
    private void HeroLookAfterLayout()
    {
        _uiArtSide = _uiArt?.Margin.Left ?? 0;
        ApplyHeroLook();
    }

    private void ApplyHeroLook()
    {
        bool on = Settings.HeroCustom;
        double height = RootGrid.Height > 0 ? RootGrid.Height : 720, width = RootGrid.Width > 0 ? RootGrid.Width : 1280;
        Shape(_heroHolder, 0);
        Shape(_uiArtHolder, _uiArtSide);
        HeroImage.HorizontalAlignment = on ? HeroLook.Part(Settings) : HorizontalAlignment.Stretch;
        HeroImage.VerticalAlignment = on ? VerticalAlignment.Center : VerticalAlignment.Stretch;
        if (_uiArt != null)
        {
            _uiArt.HorizontalAlignment = HeroImage.HorizontalAlignment;
            _uiArt.VerticalAlignment = HeroImage.VerticalAlignment;
            _uiArt.Margin = new Thickness(on ? 0 : _uiArtSide, 0, 0, 0); // customized, the holder keeps clear of the side instead
            if (_uiArtHolder != null) _uiArtHolder.Opacity = HeroLook.Strength(Settings, 1);
        }

        // A different blur or strength: the picture is made and faded in again.
        string key = on ? Settings.HeroSoftness + "|" + Settings.HeroStrength : "";
        if (key == _heroLookKey) return;
        _heroLookKey = key;
        _heroKey = null;
        _uiArtKey = null;
        ApplyHeroBlur(UiStyles.Current);

        void Shape(Grid? holder, double side)
        {
            if (holder == null) return;
            if (on)
            {
                var at = HeroLook.Place(Settings, width - side, height);
                at.X += side;
                HeroLook.Shape(holder, Settings, at);
                return;
            }
            holder.Width = holder.Height = double.NaN;
            holder.HorizontalAlignment = HorizontalAlignment.Stretch;
            holder.VerticalAlignment = VerticalAlignment.Stretch;
            holder.Margin = new Thickness(0);
            holder.Clip = null;
            holder.OpacityMask = null;
        }
    }

    /// <summary>The live blur on the styles' artwork, and the room it needs past the edges.</summary>
    private void ApplyHeroBlur(UiStyle s)
    {
        double blur = HeroLook.Blur(Settings, s.HeroBlur);
        HeroBlur.Radius = blur;
        // Performance mode: no live blur; the artwork is loaded tiny and stretched, which softens it for free.
        HeroImage.Effect = blur > 0 && !Perf.Active && !_heroPreBlurred ? HeroBlur : null;
        HeroImage.Margin = new Thickness(blur > 0 ? -40 : 0);
    }

    /// <summary>For the preview in Settings: the blur and strength Home has without a choice of its own.</summary>
    internal (double Height, double Blur, double Strength) HeroLookNow()
    {
        double height = RootGrid.Height > 0 ? RootGrid.Height : 720;
        return UiLayouts.Active && UiArtKind ? (height, 0, 1) : (height, UiStyles.Current.HeroBlur, UiStyles.Current.HeroOpacity);
    }
}
