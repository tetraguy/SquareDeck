using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>
/// How a UI layout draws the Switch-style pages, their sub-menus and pop-ups (9.1.2): every page built from the shared
/// pieces (rows, the list of sections, tiles, page titles, menus and sliders) takes the design of the layout in use,
/// so the Game library, Captures, News, Friends, Stores, Multimedia, Settings and the rest all change together.
/// </summary>
/// <param name="Focus">The highlight: rim (Classic's card with the colored rim), lift (grows with a shadow), outline (a
/// solid frame), liftline (grows with a thin frame), glow (the highlight color glowing), underline (a bar under it),
/// tint (filled with the highlight color), glass (frosted white), bar (a bar down its left side).</param>
/// <param name="Corner">Rounding of rows and cards.</param>
/// <param name="TileCorner">Rounding of tiles.</param>
/// <param name="Rows">Between rows: line, none, or card (each row on its own card).</param>
/// <param name="RowHeight">The rows' height.</param>
/// <param name="Nav">The section you're in on the left: bar, pill, underline, block or dot.</param>
/// <param name="Dialog">Where pop-ups and menus appear: center, compact, sheet (from the bottom), side (on the right),
/// left, top (dropping from the top), banner (across the middle) or glass.</param>
/// <param name="Title">Page titles: normal, big, caps (spaced capitals) or small.</param>
/// <param name="TitleLine">The thin line under the title.</param>
/// <param name="Tint">How strongly "tint" fills (0 to 1).</param>
/// <param name="Shell">9.1.3: where a page's sections go: left, right, top (tabs), bottom (a dock) or drawer (a slim
/// handle on the left that slides open when it has the highlight).</param>
/// <param name="Pages">How pages open (Motion's page animations).</param>
/// <param name="TileMotion">How the highlighted tile moves (Motion's tile highlights).</param>
/// <param name="ButtonMotion">How highlighted buttons move (Motion's button animations).</param>
/// <param name="TileScale">How big the pages' tiles are.</param>
public sealed record PageDesign(string Focus, double Corner, double TileCorner, string Rows, double RowHeight, string Nav, string Dialog,
                                string Title, bool TitleLine = true, double Tint = 0.45,
                                string Shell = "left", string Pages = "slide", string TileMotion = "pulse", string ButtonMotion = "grow", double TileScale = 1);

public static class PageDesigns
{
    private static readonly PageDesign Classic = new("rim", 10, 14, "line", 64, "bar", "center", "normal");

    private static readonly Dictionary<string, PageDesign> ByLayout = new()
    {
        ["cinema"] = new("underline", 4, 4, "none", 64, "underline", "banner", "caps", TitleLine: false, Shell: "drawer", Pages: "focus", TileMotion: "glow", ButtonMotion: "grow", TileScale: 1.15),
    };

    /// <summary>
    /// Motion (page, tile and button animations) the layout's way while the setting is at its default ("slide",
    /// "pulse", "grow"): a choice of your own in Settings > Animations always wins. Off while the animation previews run.
    /// </summary>
    public static string Motion(string kind, string chosen)
    {
        if (IsClassic || SquareDeck.Motion.Previewing) return chosen;
        var d = Current;
        return kind switch
        {
            "page" when chosen == "slide" => d.Pages,
            "tile" when chosen == "pulse" => d.TileMotion,
            "button" when chosen == "grow" => d.ButtonMotion,
            _ => chosen
        };
    }

    /// <summary>The design in use: the UI layout's, or Classic's (also with any UI style but Switch).</summary>
    public static PageDesign Current => ByLayout.TryGetValue(UiLayouts.Current, out var d) ? d : Classic;

    public static bool IsClassic => !ByLayout.ContainsKey(UiLayouts.Current);

    // ---------------------------------------------------------------- the shared styles, drawn the layout's way

    private static readonly Dictionary<string, Style> Made = new();

    /// <summary>A row, a section on the left or a tile for this layout (null for Classic: the original styles stay).</summary>
    public static Style? StyleFor(string kind)
    {
        if (IsClassic) return null;
        string key = UiLayouts.Current + "|" + kind;
        if (Made.TryGetValue(key, out var made)) return made;
        try { made = (Style)XamlReader.Parse(Xaml(kind, Current)); }
        catch (Exception ex)
        {
            // Never a broken page: the Classic style instead (and a note in the crash log to fix it).
            CrashLog.Write("Page design " + key, ex);
            return null;
        }
        Made[key] = made;
        return made;
    }

    internal static IEnumerable<string> Layouts => ByLayout.Keys;

    private static string N(double v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static string Xaml(string kind, PageDesign d)
    {
        bool row = kind == "row", nav = kind == "nav", tile = kind == "tile";
        bool tabs = nav && d.Shell is "top" or "bottom"; // the sections as tabs across the page
        double r = tile ? d.TileCorner : d.Corner;
        double border = d.Focus is "outline" ? 4 : d.Focus is "liftline" ? 2 : d.Focus is "glass" ? 1.5 : d.Focus is "glow" ? 2 : 3;
        string cardMargin = tile ? "0" : nav ? "14,2,0,2" : d.Rows == "card" ? "0,3,0,3" : "-2,-1,-2,-1";
        string pad = tile ? "8,8,8,10" : tabs ? "24,8,24,8" : nav ? "40,10,18,10" : "26,10,26,10";
        if (tabs) cardMargin = "0,4,0,4";
        double height = tabs ? 46 : nav ? Math.Max(52, d.RowHeight - 2) : d.RowHeight;

        // Under the content: a line between rows, a card behind each row, the marks for the section you're in.
        var parts = new System.Text.StringBuilder();
        if (row && d.Rows == "line")
            parts.Append("""<Border x:Name="Line" Height="1" VerticalAlignment="Bottom" Margin="14,0,14,0" Background="{DynamicResource S2Line}"/>""");
        if (row && d.Rows == "card")
            parts.Append($"""<Border x:Name="Base" CornerRadius="{N(r)}" Margin="0,3,0,3" Background="{"{DynamicResource S2Card}"}" Opacity="0.55"/>""");
        parts.Append($"""<Border x:Name="Sel" CornerRadius="{N(r)}" Margin="{cardMargin}" Background="{"{DynamicResource AccentBrush}"}" Opacity="0"/>""");
        parts.Append($"""<Border x:Name="Card" CornerRadius="{N(r)}" BorderThickness="{N(border)}" BorderBrush="Transparent" Background="Transparent" Margin="{cardMargin}"/>""");
        parts.Append($"""<Border x:Name="Under" Height="4" CornerRadius="2" VerticalAlignment="Bottom" Margin="{(tabs ? "24,0,24,4" : nav ? "40,0,18,6" : tile ? "14,0,14,2" : "26,0,26,4")}" Background="{"{DynamicResource AccentBrush}"}" Opacity="0"/>""");
        parts.Append($"""<Border x:Name="Bar" Width="5" CornerRadius="2.5" HorizontalAlignment="Left" Margin="{(nav ? "0,12,0,12" : "4,10,0,10")}" Background="{"{DynamicResource AccentBrush}"}" Opacity="0"/>""");
        parts.Append($"""<Ellipse x:Name="Dot" Width="8" Height="8" HorizontalAlignment="Left" VerticalAlignment="Center" Margin="{(tabs ? "8,0,0,0" : "22,0,0,0")}" Fill="{"{DynamicResource AccentBrush}"}" Opacity="0"/>""");

        // The highlight.
        string grow(double k) => $"""<Setter TargetName="Root" Property="RenderTransform"><Setter.Value><ScaleTransform ScaleX="{N(k)}" ScaleY="{N(k)}"/></Setter.Value></Setter><Setter Property="Panel.ZIndex" Value="5"/>""";
        string shadow = """<Setter TargetName="Card" Property="Effect"><Setter.Value><DropShadowEffect BlurRadius="22" ShadowDepth="6" Opacity="0.45"/></Setter.Value></Setter>""";
        string lineOff = row && d.Rows == "line" ? """<Setter TargetName="Line" Property="Opacity" Value="0"/>""" : "";
        string focus = d.Focus switch
        {
            "lift" => grow(tile ? 1.07 : 1.025) + shadow + """<Setter TargetName="Card" Property="Background" Value="{DynamicResource S2Card}"/>""" + lineOff,
            "liftline" => grow(tile ? 1.08 : 1.02) + """<Setter TargetName="Card" Property="Background" Value="{DynamicResource S2Card}"/><Setter TargetName="Card" Property="BorderBrush" Value="{DynamicResource FgBrush}"/>""" + lineOff,
            "outline" => """<Setter TargetName="Card" Property="Background" Value="{DynamicResource S2Card}"/><Setter TargetName="Card" Property="BorderBrush" Value="{DynamicResource FgBrush}"/>""" + lineOff,
            "glow" => """<Setter TargetName="Card" Property="BorderBrush" Value="{DynamicResource AccentBrush}"/><Setter TargetName="Card" Property="Effect" Value="{DynamicResource S2Glow}"/>""" + lineOff,
            "underline" => """<Setter TargetName="Under" Property="Opacity" Value="1"/><Setter Property="Foreground" Value="{DynamicResource AccentBrush}"/>""",
            "tint" => $"""<Setter TargetName="Sel" Property="Opacity" Value="{N(d.Tint)}"/>""" + lineOff,
            "glass" => """<Setter TargetName="Card" Property="Background" Value="#38FFFFFF"/><Setter TargetName="Card" Property="BorderBrush" Value="#A0FFFFFF"/>""" + lineOff,
            "bar" => """<Setter TargetName="Bar" Property="Opacity" Value="1"/><Setter TargetName="Card" Property="Background" Value="{DynamicResource S2Card}"/>""" + lineOff,
            _ => """<Setter TargetName="Card" Property="Background" Value="{DynamicResource S2Card}"/><Setter TargetName="Card" Property="BorderBrush" Value="{DynamicResource S2Rim}"/><Setter TargetName="Card" Property="Effect" Value="{DynamicResource S2Glow}"/>""" + lineOff,
        };
        // The section you're in (the list of sections only).
        string selected = !nav ? "" : "<Trigger Property=\"Tag\" Value=\"selected\">" + (d.Nav switch
        {
            "pill" => """<Setter TargetName="Sel" Property="Opacity" Value="0.2"/><Setter Property="Foreground" Value="{DynamicResource AccentBrush}"/>""",
            "underline" => """<Setter TargetName="Under" Property="Opacity" Value="1"/><Setter Property="Foreground" Value="{DynamicResource AccentBrush}"/>""",
            "block" => """<Setter TargetName="Sel" Property="Opacity" Value="0.55"/>""",
            "dot" => """<Setter TargetName="Dot" Property="Opacity" Value="1"/><Setter Property="Foreground" Value="{DynamicResource AccentBrush}"/>""",
            _ => """<Setter TargetName="Bar" Property="Opacity" Value="1"/><Setter Property="Foreground" Value="{DynamicResource AccentBrush}"/>""",
        }) + "</Trigger>";
        string content = tile ? "<ContentPresenter/>" : """<ContentPresenter HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}" VerticalAlignment="Center"/>""";

        return $$"""
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:sd="clr-namespace:SquareDeck;assembly=SquareDeck" TargetType="Button">
          <Setter Property="Foreground" Value="{DynamicResource FgBrush}"/>
          {{(tile ? "" : $"<Setter Property=\"FontSize\" Value=\"{(nav ? 19 : 20)}\"/>")}}
          <Setter Property="Margin" Value="{{(tile ? "0,0,8,10" : "0")}}"/>
          {{(tile && Math.Abs(d.TileScale - 1) > 0.01 ? $"<Setter Property=\"LayoutTransform\"><Setter.Value><ScaleTransform ScaleX=\"{N(d.TileScale)}\" ScaleY=\"{N(d.TileScale)}\"/></Setter.Value></Setter>" : "")}}
          {{(tile ? "" : $"<Setter Property=\"MinHeight\" Value=\"{N(height)}\"/><Setter Property=\"HorizontalContentAlignment\" Value=\"Stretch\"/>")}}
          <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
          <Setter Property="Cursor" Value="Hand"/>
          <Setter Property="Template">
            <Setter.Value>
              <ControlTemplate TargetType="Button">
                <Grid x:Name="Root" RenderTransformOrigin="0.5,0.5" Background="Transparent">
                  {{parts}}
                  <Border Padding="{{pad}}">
                    {{content}}
                  </Border>
                </Grid>
                <ControlTemplate.Triggers>
                  {{selected}}
                  <Trigger Property="IsKeyboardFocused" Value="True">
                    {{focus}}
                  </Trigger>
                  <MultiTrigger>
                    <MultiTrigger.Conditions>
                      <Condition Property="IsMouseOver" Value="True"/>
                      <Condition Property="sd:PointerMode.Active" Value="True"/>
                    </MultiTrigger.Conditions>
                    <Setter TargetName="Card" Property="Background" Value="{DynamicResource S2Card}"/>
                  </MultiTrigger>
                </ControlTemplate.Triggers>
              </ControlTemplate>
            </Setter.Value>
          </Setter>
        </Style>
        """;
    }

    // ---------------------------------------------------------------- pop-ups and menus

    /// <summary>
    /// Puts a pop-up's card where the layout wants it and shapes it: in the middle, smaller, as a sheet from the bottom,
    /// a panel down the right or left side, dropping from the top, a banner across the middle, or frosted glass.
    /// </summary>
    public static void PlaceDialog(Border box, Panel? shade)
    {
        if (IsClassic) return;
        var d = Current;
        // The card may sit in a holder (the UI style's artwork frame): that's what moves; the card itself is shaped.
        FrameworkElement place = box.Parent is Grid holder && !ReferenceEquals(holder, shade) ? holder : box;
        double normalWidth = !double.IsNaN(place.Width) && place.Width > 0 ? place.Width : 640;
        place.Margin = new Thickness(0);
        place.Width = normalWidth;
        place.HorizontalAlignment = HorizontalAlignment.Center;
        place.VerticalAlignment = VerticalAlignment.Center;
        box.CornerRadius = new CornerRadius(Math.Max(6, d.Corner + 6));
        switch (d.Dialog)
        {
            case "compact":
                place.Width = Math.Min(normalWidth, 480);
                box.CornerRadius = new CornerRadius(22);
                break;
            case "sheet":
                place.Width = double.NaN;
                place.HorizontalAlignment = HorizontalAlignment.Stretch;
                place.VerticalAlignment = VerticalAlignment.Bottom;
                place.Margin = new Thickness(120, 0, 120, 0);
                box.CornerRadius = new CornerRadius(28, 28, 0, 0);
                box.Padding = new Thickness(40, 26, 40, 30);
                break;
            case "side":
            case "left":
            {
                bool right = d.Dialog == "side";
                double c = Math.Min(18, d.Corner + 4);
                place.Width = 470;
                place.HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                place.VerticalAlignment = VerticalAlignment.Stretch;
                box.CornerRadius = right ? new CornerRadius(c, 0, 0, c) : new CornerRadius(0, c, c, 0);
                box.Padding = new Thickness(30, 60, 30, 30);
                break;
            }
            case "top":
                place.VerticalAlignment = VerticalAlignment.Top;
                box.CornerRadius = new CornerRadius(0, 0, 20, 20);
                break;
            case "banner":
            {
                double side = Math.Max(60, (1280 - normalWidth) / 2);
                place.Width = double.NaN;
                place.HorizontalAlignment = HorizontalAlignment.Stretch;
                box.CornerRadius = new CornerRadius(0);
                box.Padding = new Thickness(side, 30, side, 26);
                break;
            }
            case "glass":
                box.Background = new LinearGradientBrush(Color.FromArgb(0xC0, 0x3A, 0x40, 0x52), Color.FromArgb(0xA8, 0x2A, 0x2E, 0x3C), 45);
                box.BorderBrush = new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF));
                box.BorderThickness = new Thickness(1.2);
                box.CornerRadius = new CornerRadius(30);
                if (shade != null) shade.Background = new SolidColorBrush(Color.FromArgb(0x30, 0, 0, 0));
                break;
        }
        if (Perf.Active) return;
        // A soft shadow round the sheets and panels.
        if (d.Dialog is "sheet" or "side" or "left" or "top")
            place.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 40, ShadowDepth = 0, Opacity = 0.5 };
    }

    // ---------------------------------------------------------------- page titles

    /// <summary>A page's title in the layout's way: its size and case, and whether the thin line runs under it.</summary>
    public static void StyleTitle(TextBlock title, FrameworkElement? icon)
    {
        if (IsClassic) return;
        switch (Current.Title)
        {
            case "big":
                title.FontSize = 42;
                title.FontWeight = FontWeights.SemiBold;
                if (icon != null) icon.Visibility = Visibility.Collapsed;
                break;
            case "caps":
                title.Text = string.Join(" ", title.Text.ToUpperInvariant().ToCharArray());
                title.FontSize = 26;
                title.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
                break;
            case "small":
                title.FontSize = 26;
                if (icon is TextBlock glyph) glyph.FontSize = 24;
                break;
        }
    }
}
