using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Markup;

namespace SquareDeck.Services;

/// <summary>
/// SquareDeck in other languages. The English text is the key: Lang\(code).json maps each English line to its
/// translation. Lines built from parts ("At 30%", "12 stories") are matched against templates with {0}, {1}...
/// ("At {0}%"), and the parts are put back in, translated too when they are lines of their own.
///
/// Text is translated where it is shown: every TextBlock (and plain-text content) is checked when it appears and
/// whenever its text changes, so screens don't each have to ask. Text that comes from data (game names, file names)
/// is left alone: anything filled in by a binding is skipped, and game names are never translated.
/// The language follows Windows unless one is chosen in Settings > System > Language; a change applies after a restart.
/// </summary>
public static class Loc
{
    /// <summary>The languages SquareDeck speaks: code, name in English, name in its own language.</summary>
    public static readonly (string Code, string English, string Native)[] Languages =
    {
        ("en", "English", "English"),
        ("es", "Spanish", "Español"),
        ("pt-BR", "Portuguese (Brazil)", "Português (Brasil)"),
        ("fr", "French", "Français"),
        ("de", "German", "Deutsch"),
        ("it", "Italian", "Italiano"),
        ("ja", "Japanese", "日本語"),
        ("zh-Hans", "Chinese (Simplified)", "简体中文"),
        ("ko", "Korean", "한국어"),
    };

    private static Dictionary<string, string> _exact = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, List<Template>> _byFirst = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, List<Template>> _byLast = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, string?> _cache = new(StringComparer.Ordinal);
    private static readonly HashSet<string> _protected = new(StringComparer.Ordinal);
    private static readonly object Gate = new();
    private static bool _hooked;

    /// <summary>The language in use ("en" when nothing is translated).</summary>
    public static string Current { get; private set; } = "en";

    public static bool IsEnglish => Current == "en";

    /// <summary>The language Windows is set to, if SquareDeck speaks it (otherwise English).</summary>
    public static string Detected => Match(CultureInfo.CurrentUICulture);

    public static string NativeName(string code) => Languages.FirstOrDefault(l => l.Code == code).Native ?? code;

    /// <summary>The languages that have a translation file next to SquareDeck (English always).</summary>
    public static (string Code, string English, string Native)[] Available => Languages.Where(l => HasFile(l.Code)).ToArray();

    private static bool HasFile(string code) =>
        code == "en" || File.Exists(Path.Combine(AppContext.BaseDirectory, "Lang", code + ".json"));

    private sealed record Template(Regex Pattern, string Translation, int Literal);

    private static string Match(CultureInfo culture)
    {
        for (var c = culture; !string.IsNullOrEmpty(c.Name); c = c.Parent)
        {
            string name = c.Name;
            string? found = null;
            if (name.StartsWith("zh", StringComparison.OrdinalIgnoreCase)) found = "zh-Hans";
            else if (name.StartsWith("pt", StringComparison.OrdinalIgnoreCase)) found = "pt-BR";
            else foreach (var l in Languages)
                if (string.Equals(l.Code, name, StringComparison.OrdinalIgnoreCase)) { found = l.Code; break; }
            if (found != null) return HasFile(found) ? found : "en";
        }
        return "en";
    }

    /// <summary>
    /// Reads the chosen language ("" follows Windows) and its translations. Called once, before the first window.
    /// </summary>
    public static void Init(string? chosen)
    {
        string code = string.IsNullOrWhiteSpace(chosen) ? Detected : chosen!;
        if (!Languages.Any(l => l.Code == code)) code = "en";
        Current = code;
        if (code == "en") return;
        foreach (var l in Languages) _protected.Add(l.Native);
        try
        {
            string file = Path.Combine(AppContext.BaseDirectory, "Lang", code + ".json");
            if (!File.Exists(file)) { Current = "en"; return; }
            var map = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file, Encoding.UTF8)) ?? new();
            Load(map);
        }
        catch (Exception ex)
        {
            CrashLog.Write("Language", ex);
            Current = "en";
            return;
        }
        // The right Chinese, Japanese or Korean letter shapes, dates and numbers for the language.
        try
        {
            var culture = CultureInfo.GetCultureInfo(code);
            FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
                new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(culture.IetfLanguageTag)));
        }
        catch (Exception) { }
        Hook();
    }

    private static void Load(Dictionary<string, string> map)
    {
        var exact = new Dictionary<string, string>(map.Count, StringComparer.Ordinal);
        foreach (var (en, tr) in map)
        {
            if (string.IsNullOrEmpty(en) || string.IsNullOrEmpty(tr) || en.StartsWith("//", StringComparison.Ordinal)) continue;
            if (Regex.IsMatch(en, @"(?<!\{)\{\d+\}(?!\})"))
            {
                var t = new Template(ToPattern(en), tr, Regex.Replace(en, @"\{\d+\}", "").Length);
                var (first, last) = Ends(en);
                if (first.Length > 0) Add(_byFirst, first, t);
                else if (last.Length > 0) Add(_byLast, last, t);
                else Add(_byFirst, "", t);
            }
            else exact[en] = tr;
        }
        _exact = exact;
    }

    private static void Add(Dictionary<string, List<Template>> index, string key, Template t)
    {
        if (!index.TryGetValue(key, out var list)) index[key] = list = new();
        list.Add(t);
    }

    // The first word before {0} and the last word after the last {n}, to find templates quickly.
    private static (string First, string Last) Ends(string template)
    {
        int open = template.IndexOf('{');
        string head = open < 0 ? template : template[..open];
        string first = head.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        int close = template.LastIndexOf('}');
        string tail = close < 0 ? "" : template[(close + 1)..];
        string last = tail.Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? "";
        return (first, last);
    }

    private static Regex ToPattern(string template)
    {
        var sb = new StringBuilder("^");
        int i = 0;
        // {{ and }} are literal braces ("{{Select}}  Use" is shown as "{Select}  Use").
        static string Lit(string s) => Regex.Escape(s.Replace("{{", "{").Replace("}}", "}"));
        var seen = new HashSet<string>();
        foreach (Match m in Regex.Matches(template, @"(?<!\{)\{(\d+)\}"))
        {
            sb.Append(Lit(template[i..m.Index]));
            string n = m.Groups[1].Value;
            // A part used twice must be the same text both times.
            sb.Append(seen.Add(n) ? "(?<p" + n + ">.+?)" : "\\k<p" + n + ">");
            i = m.Index + m.Length;
        }
        sb.Append(Lit(template[i..])).Append('$');
        return new Regex(sb.ToString(), RegexOptions.Singleline | RegexOptions.CultureInvariant);
    }

    /// <summary>A game name, never translated (a game called "Control" stays "Control").</summary>
    public static void Protect(string? name)
    {
        // A name that is also one of SquareDeck's own words (an app called "Settings") isn't held back: the word
        // is translated everywhere else, and names on tiles come through bindings, which are never translated.
        if (IsEnglish || string.IsNullOrEmpty(name) || _exact.ContainsKey(name)) return;
        lock (Gate) { if (_protected.Add(name)) _cache.Remove(name); }
    }

    /// <summary>Game names, never translated (a game called "Control" stays "Control").</summary>
    public static void Protect(IEnumerable<string> names)
    {
        if (IsEnglish) return;
        lock (Gate)
        {
            foreach (var n in names) if (!string.IsNullOrEmpty(n) && !_exact.ContainsKey(n)) _protected.Add(n);
            _cache.Clear();
        }
    }

    /// <summary>The text in the chosen language (the same text when there is no translation).</summary>
    public static string T(string? text)
    {
        if (text == null) return "";
        if (IsEnglish || text.Length == 0) return text;
        return Find(text, 0) ?? text;
    }

    /// <summary>Formats an English template with the parts, then translates it ("{0} stories").</summary>
    public static string F(string template, params object?[] parts)
    {
        string tr = IsEnglish ? template : (_exact.TryGetValue(template, out var t) ? t : template);
        try { return string.Format(CultureInfo.CurrentCulture, tr, parts.Select(p => p is string s ? T(s) : p).ToArray()); }
        catch (FormatException) { return string.Format(CultureInfo.CurrentCulture, template, parts); }
    }

    private static string? Find(string text, int depth)
    {
        lock (Gate)
        {
            if (_cache.TryGetValue(text, out var hit)) return hit;
        }
        string? result = Lookup(text, depth);
        lock (Gate)
        {
            if (_cache.Count > 20000) _cache.Clear();
            _cache[text] = result;
        }
        return result;
    }

    private static string? Lookup(string text, int depth)
    {
        if (_protected.Contains(text)) return null;
        if (_exact.TryGetValue(text, out var tr)) return tr;
        // Whitespace around the text kept as it was ("  Settings ").
        string trimmed = text.Trim();
        if (trimmed.Length != text.Length && trimmed.Length > 0 && _exact.TryGetValue(trimmed, out tr))
            return text[..text.IndexOf(trimmed[0])] + tr + text[(text.IndexOf(trimmed[0]) + trimmed.Length)..];
        // Several lines: each translated on its own.
        if (text.Contains('\n') && depth < 2)
        {
            var lines = text.Split('\n');
            bool any = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].TrimEnd('\r');
                if (line.Length == 0) continue;
                var t = Find(line, depth + 1);
                if (t != null) { lines[i] = t + (lines[i].EndsWith('\r') ? "\r" : ""); any = true; }
            }
            if (any) return string.Join('\n', lines);
        }
        if (depth > 3 || trimmed.Length == 0) return null;
        string first = trimmed.Split(' ', 2)[0];
        string last = trimmed[(trimmed.LastIndexOf(' ') + 1)..];
        var candidates = new List<Template>();
        if (_byFirst.TryGetValue(first, out var a)) candidates.AddRange(a);
        // "At{0}": the first word glued to the part.
        for (int n = Math.Min(first.Length - 1, 12); n >= 1; n--)
            if (_byFirst.TryGetValue(first[..n], out var g)) candidates.AddRange(g);
        if (_byLast.TryGetValue(last, out var b)) candidates.AddRange(b);
        for (int n = 1; n < Math.Min(last.Length, 12); n++)
            if (_byLast.TryGetValue(last[n..], out var g)) candidates.AddRange(g);
        if (_byFirst.TryGetValue("", out var c)) candidates.AddRange(c);
        // The template that explains most of the text wins ("You're about to leave {0}'s playground…" over
        // "You're about to leave {0}").
        Template? best = null; Match? bestMatch = null;
        foreach (var t in candidates)
        {
            if (best != null && t.Literal <= best.Literal) continue;
            var m = t.Pattern.Match(trimmed);
            if (m.Success) { best = t; bestMatch = m; }
        }
        if (best != null && bestMatch != null)
        {
            var (t, m) = (best, bestMatch);
            string result = Regex.Replace(t.Translation, @"\{\{|\}\}|\{(\d+)\}", x =>
            {
                if (x.Value == "{{") return "{";
                if (x.Value == "}}") return "}";
                var g = m.Groups["p" + x.Groups[1].Value];
                if (!g.Success) return x.Value;
                return Find(g.Value, depth + 1) ?? g.Value;
            });
            return trimmed.Length == text.Length ? result : text.Replace(trimmed, result);
        }
        return null;
    }

    // ---------------------------------------------------------------- applying it to what's on screen

    private static readonly DependencyProperty DoneProperty =
        DependencyProperty.RegisterAttached("LocDone", typeof(string), typeof(Loc), new PropertyMetadata(null));

    /// <summary>Marks an element whose text must never be translated (names, file names, typed text).</summary>
    public static readonly DependencyProperty KeepProperty =
        DependencyProperty.RegisterAttached("Keep", typeof(bool), typeof(Loc), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static void SetKeep(DependencyObject d, bool value) => d.SetValue(KeepProperty, value);
    public static bool GetKeep(DependencyObject d) => (bool)d.GetValue(KeepProperty);

    private static void Hook()
    {
        if (_hooked) return;
        _hooked = true;
        EventManager.RegisterClassHandler(typeof(TextBlock), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnTextLoaded));
        EventManager.RegisterClassHandler(typeof(ContentControl), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnContentLoaded));
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnWindowLoaded));
    }

    private static readonly System.ComponentModel.DependencyPropertyDescriptor TextDescriptor =
        System.ComponentModel.DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));

    private static void OnTextLoaded(object sender, RoutedEventArgs e)
    {
        if (Quiet || sender is not TextBlock tb) return;
        Translate(tb);
        if (tb.GetValue(DoneProperty) is not "hooked")
        {
            tb.SetValue(DoneProperty, "hooked");
            TextDescriptor.AddValueChanged(tb, OnTextChanged);
            tb.Unloaded += OnTextUnloaded;
        }
    }

    private static void OnTextUnloaded(object sender, RoutedEventArgs e)
    {
        if (sender is not TextBlock tb) return;
        TextDescriptor.RemoveValueChanged(tb, OnTextChanged);
        tb.Unloaded -= OnTextUnloaded;
        tb.ClearValue(DoneProperty);
    }

    [ThreadStatic] private static bool _busy;

    /// <summary>Set on a thread whose windows have nothing to translate (the startup animation's).</summary>
    [ThreadStatic] internal static bool Quiet;

    private static void OnTextChanged(object? sender, EventArgs e)
    {
        if (_busy || sender is not TextBlock tb) return;
        Translate(tb);
    }

    private static void Translate(TextBlock tb)
    {
        if (GetKeep(tb) || BindingOperations.IsDataBound(tb, TextBlock.TextProperty)) return;
        _busy = true;
        try
        {
            // Text made of formatted pieces: each piece on its own, keeping the formatting.
            if (tb.Inlines.Count > 1 || tb.Inlines.FirstInline is not Run and not null)
            {
                foreach (var run in Runs(tb.Inlines))
                {
                    if (BindingOperations.IsDataBound(run, Run.TextProperty)) continue;
                    string t = T(run.Text);
                    if (!ReferenceEquals(t, run.Text) && t != run.Text) run.Text = t;
                }
                return;
            }
            string text = tb.Text;
            if (string.IsNullOrEmpty(text)) return;
            string tr = T(text);
            if (tr != text) tb.Text = tr;
        }
        catch (Exception) { }
        finally { _busy = false; }
    }

    private static IEnumerable<Run> Runs(InlineCollection inlines)
    {
        foreach (var inline in inlines)
        {
            if (inline is Run r) yield return r;
            else if (inline is Span s) foreach (var inner in Runs(s.Inlines)) yield return inner;
        }
    }

    private static void OnContentLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not ContentControl cc || GetKeep(cc)) return;
        // A button's name (shown under round buttons and read for the footer's hints).
        if (cc.ToolTip is string tip && tip.Length > 0 && !BindingOperations.IsDataBound(cc, FrameworkElement.ToolTipProperty))
        {
            string tt = T(tip);
            if (tt != tip) cc.ToolTip = tt;
        }
        if (cc.Content is not string s || s.Length == 0) return;
        if (BindingOperations.IsDataBound(cc, ContentControl.ContentProperty)) return;
        string t = T(s);
        if (t != s) cc.Content = t;
    }

    private static void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is Window w && !string.IsNullOrEmpty(w.Title)) w.Title = T(w.Title);
    }
}
