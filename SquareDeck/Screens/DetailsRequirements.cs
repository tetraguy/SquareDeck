using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SquareDeck.Services;

namespace SquareDeck.Screens;

// "System requirements" on a game's Details page: what the store says the game needs (minimum and recommended), each
// line beside what this device has. Memory, storage and Windows are checked and marked met or not met. The processor
// and graphics are shown side by side without a verdict: the store names them in free text ("GTX 1060 or RX 580"), and
// nothing here can rank one chip against another reliably, so a tick there would be a guess.
public sealed partial class DetailsScreen
{
    private sealed record Need(string Label, string Text);

    // A place of its own straight after the achievements, which come after news and DLC (the other sections are added
    // as they load, so anything put among them lands wherever it happens to arrive).
    private readonly StackPanel _requirementsPanel = new();

    private static readonly Color MetColor = Color.FromRgb(0x3C, 0xC8, 0x6E), NotMetColor = Color.FromRgb(0xE8, 0x5A, 0x5A);

    private static string CleanRequirement(string html)
    {
        string text = Regex.Replace(html, @"<br\s*/?>|</li>|</p>", " ", RegexOptions.IgnoreCase);
        text = WebUtility.HtmlDecode(Regex.Replace(text, "<[^>]+>", ""));
        text = Regex.Replace(text, @"\s+", " ").Trim().TrimStart(':').Trim();
        return text.Length > 260 ? text[..257].TrimEnd() + "…" : text;
    }

    /// <summary>The store's list ("<strong>Memory:</strong> 8 GB RAM", one after another) as label and text pairs.</summary>
    private static List<Need> ParseRequirements(string html)
    {
        var list = new List<Need>();
        if (string.IsNullOrWhiteSpace(html)) return list;
        foreach (Match m in Regex.Matches(html, @"<strong>(.*?)</strong>(.*?)(?=<strong>|\z)", RegexOptions.Singleline | RegexOptions.IgnoreCase))
        {
            string label = CleanRequirement(m.Groups[1].Value).TrimEnd(':', '*').Trim();
            string text = CleanRequirement(m.Groups[2].Value);
            if (label.Length == 0 || label.Length > 40 || text.Length == 0) continue;
            if (label.StartsWith("Minimum", StringComparison.OrdinalIgnoreCase) || label.StartsWith("Recommended", StringComparison.OrdinalIgnoreCase)) continue;
            list.Add(new Need(label, text));
        }
        return list;
    }

    private static string KindOf(string label)
    {
        string l = label.ToLowerInvariant();
        if (l == "os" || l.StartsWith("os ") || l.Contains("operating system")) return "os";
        if (l.Contains("processor") || l.Contains("cpu")) return "cpu";
        if (l.Contains("memory") || l == "ram") return "memory";
        if (l.Contains("graphics") || l.Contains("video")) return "gpu";
        if (l.Contains("storage") || l.Contains("hard d") || l.Contains("disk")) return "storage";
        if (l.Contains("directx")) return "directx";
        return "";
    }

    private static double? SizeIn(string text)
    {
        var m = Regex.Match(text, @"(\d+(?:[.,]\d+)?)\s*(TB|GB|MB)", RegexOptions.IgnoreCase);
        if (!m.Success || !double.TryParse(m.Groups[1].Value.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double n)) return null;
        return n * (m.Groups[2].Value.ToUpperInvariant() switch { "TB" => 1024.0 * 1024 * 1024 * 1024, "MB" => 1024.0 * 1024, _ => 1024.0 * 1024 * 1024 });
    }

    /// <summary>Whether this device meets one line (null = not something that can be judged here), and what it has.</summary>
    private (bool? Met, string Yours) CheckRequirement(Need need)
    {
        var pc = Hardware.Info;
        const double Gb = 1024.0 * 1024 * 1024;
        switch (KindOf(need.Label))
        {
            case "memory":
            {
                if (pc.MemoryBytes == 0) return (null, "");
                string yours = $"{Math.Round(pc.MemoryBytes / Gb):0} GB";
                // A little short of the round figure still counts (16 GB is reported as slightly less).
                return SizeIn(need.Text) is double wanted ? (pc.MemoryBytes >= wanted * 0.93, yours) : (null, yours);
            }
            case "storage":
            {
                if (_game.IsInstalled && _game.IsGame) return (true, "Already installed");
                try
                {
                    string root = Path.GetPathRoot(SteamLibrary.FindSteamPath() ?? Environment.SystemDirectory) ?? "C:\\";
                    var drive = new DriveInfo(root);
                    string yours = $"{SystemStats.Bytes(drive.AvailableFreeSpace)} free on {root.TrimEnd('\\')}";
                    return SizeIn(need.Text) is double wanted ? (drive.AvailableFreeSpace >= wanted, yours) : (null, yours);
                }
                catch (Exception) { return (null, ""); }
            }
            case "os":
            {
                bool eleven = Environment.OSVersion.Version.Build >= 22000;
                string yours = (eleven ? "Windows 11" : "Windows 10") + (Environment.Is64BitOperatingSystem ? ", 64-bit" : "");
                string t = need.Text.ToLowerInvariant();
                if (!t.Contains("windows")) return (null, yours);
                // Asks for Windows 11 and nothing older, on Windows 10.
                bool onlyEleven = t.Contains("windows 11") && !Regex.IsMatch(t, @"windows\s*(10|8|7|xp|vista)") && !Regex.IsMatch(t, @"\b10\s*(/|or|,)\s*11\b");
                return (!(onlyEleven && !eleven), yours);
            }
            case "cpu":
                return (null, pc.CpuName.Length > 0 ? $"{pc.CpuName} ({pc.Cores} cores)" : "");
            case "gpu":
                return (null, string.Join(", ", pc.Gpus.Select(g => g.Name).Where(n => n.Length > 0).Distinct()));
            default:
                return (null, "");
        }
    }

    private void AddRequirements(StoreDetails details)
    {
        try
        {
            var minimum = ParseRequirements(details.MinimumRequirements);
            var recommended = ParseRequirements(details.RecommendedRequirements);
            if (minimum.Count == 0 && recommended.Count == 0) return;

            var failed = new List<string>();
            bool anyChecked = false;
            Button Level(string title, List<Need> needs, bool counts)
            {
                var rows = new StackPanel { Width = 470 };
                rows.Children.Add(Line(title, 17, "FgBrush", bold: true));
                foreach (var need in needs)
                {
                    var (met, yours) = CheckRequirement(need);
                    if (counts && met != null)
                    {
                        anyChecked = true;
                        if (met == false) failed.Add(need.Label.ToLowerInvariant());
                    }
                    var mark = Ui.Glyph(met switch { true => "\uE73E", false => "\uE711", _ => "\uE9CE" }, 16, "SubtleBrush");
                    if (met != null) mark.Foreground = new SolidColorBrush(met == true ? MetColor : NotMetColor);
                    mark.Margin = new Thickness(0, 3, 12, 0);
                    mark.VerticalAlignment = VerticalAlignment.Top;
                    DockPanel.SetDock(mark, Dock.Left);
                    var text = new StackPanel();
                    text.Children.Add(Line(need.Label, 14, "FgBrush", bold: true));
                    text.Children.Add(Line(need.Text, 14, wrap: true));
                    if (yours.Length > 0)
                    {
                        var mine = Line(Loc.F("This device: {0}", yours), 13, met == false ? "FgBrush" : "AccentBrush", wrap: true);
                        mine.Margin = new Thickness(0, 1, 0, 0);
                        text.Children.Add(mine);
                    }
                    var row = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
                    row.Children.Add(mark);
                    row.Children.Add(text);
                    rows.Children.Add(row);
                }
                return CardButton(Card(rows, new Thickness(20, 16, 20, 18)), "req:" + title, () => ProcessUtil.Open("steam://store/" + _storeId));
            }

            var wrap = new WrapPanel();
            if (minimum.Count > 0) wrap.Children.Add(Level("Minimum", minimum, counts: true));
            if (recommended.Count > 0) wrap.Children.Add(Level("Recommended", recommended, counts: minimum.Count == 0));

            string verdict = failed.Count > 0
                ? Loc.F("This device falls short of the {0} on: {1}.", minimum.Count > 0 ? "minimum" : "recommended", string.Join(", ", failed.Distinct()))
                : anyChecked ? "This device meets everything that can be checked here: memory, storage and Windows."
                : "Nothing here could be checked automatically.";
            _page.Children.Remove(_requirementsPanel);
            int after = _page.Children.IndexOf(_achSection);
            if (after >= 0) _page.Children.Insert(after + 1, _requirementsPanel); else _page.Children.Add(_requirementsPanel);
            _requirementsPanel.Children.Clear();
            _requirementsPanel.Children.Add(SectionTitle("System requirements"));
            var summary = Line(verdict + " The processor and graphics are shown beside yours to compare, without a verdict.", 14, failed.Count > 0 ? "FgBrush" : "SubtleBrush", wrap: true);
            summary.Margin = new Thickness(2, -6, 0, 8);
            _requirementsPanel.Children.Add(summary);
            _requirementsPanel.Children.Add(wrap);
        }
        catch (Exception ex) { CrashLog.Write("Requirements", ex); }
    }
}
