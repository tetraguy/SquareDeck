using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SquareDeck.Services;

/// <summary>
/// A recomp's settings file (INI, TOML or JSON). Only the lines of the keys that change are rewritten in an INI or TOML
/// file: comments, order and everything else stay. "Section/Key" is a key under [Section] (or inside a JSON object);
/// a key on its own is looked for anywhere in the file.
/// </summary>
public sealed class RecompConfigFile
{
    private readonly string _format, _newLine = "\r\n";
    private readonly Encoding _encoding = new UTF8Encoding(false);
    private readonly List<string> _lines = new();
    private readonly JsonObject? _json;
    private readonly bool _endsWithLine = true;
    private bool _changed;

    public string FilePath { get; }
    public bool Exists { get; }

    public RecompConfigFile(string path, string format)
    {
        FilePath = path;
        _format = format;
        Exists = File.Exists(path);
        if (!Exists) { if (format == "json") _json = new JsonObject(); return; }
        if (new FileInfo(path).Length > 16 << 20) throw new InvalidOperationException("Its settings file is too big to be one.");
        var bytes = File.ReadAllBytes(path);
        string text;
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE) (_encoding, text) = (Encoding.Unicode, Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2));
        else if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) (_encoding, text) = (new UTF8Encoding(true), Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3));
        else
        {
            try { text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes); }
            catch (DecoderFallbackException) { _encoding = Encoding.Latin1; text = Encoding.Latin1.GetString(bytes); } // every byte goes back as it was
        }
        if (format == "json")
        {
            // One that can't be read is never written over.
            _json = text.Trim().Length == 0 ? new JsonObject() : JsonNode.Parse(text) as JsonObject ?? throw new InvalidOperationException("Its settings file isn't in the expected form.");
            return;
        }
        _newLine = text.Contains("\r\n") ? "\r\n" : text.Contains('\n') ? "\n" : "\r\n";
        _endsWithLine = text.Length == 0 || text.EndsWith('\n');
        _lines.AddRange(text.Split('\n').Select(l => l.TrimEnd('\r')));
        if (_endsWithLine && _lines.Count > 0) _lines.RemoveAt(_lines.Count - 1);
    }

    private static (string? Section, string Key) Split(string key)
    {
        int at = key.IndexOf('/');
        return at > 0 && at < key.Length - 1 ? (key[..at].Trim(), key[(at + 1)..].Trim()) : (null, key.Trim());
    }

    private static string? Header(string line)
    {
        string t = line.Trim();
        return t.StartsWith('[') && !t.StartsWith("[[") && t.IndexOf(']') is > 0 and var end ? t[1..end].Trim() : null;
    }

    /// <summary>The lines a key can be on: from, up to (not including).</summary>
    private (int From, int To)? Range(string? section)
    {
        if (section == null) return (0, _lines.Count);
        var compare = _format == "ini" ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        int start = _lines.FindIndex(l => Header(l) is { } h && h.Equals(section, compare));
        if (start < 0) return null;
        int end = _lines.FindIndex(start + 1, l => l.TrimStart().StartsWith('['));
        return (start + 1, end < 0 ? _lines.Count : end);
    }

    private Regex KeyLine(string key, bool commented = false)
    {
        string name = Regex.Escape(key);
        if (_format == "toml") name = $"(?:{name}|\"{name}\")";
        return new Regex($@"^(?<head>\s*){(commented ? "[;#]+\\s*" : "")}(?<name>{name}\s*=\s*)(?<value>.*?)(?<tail>\s*)$", _format == "ini" ? RegexOptions.IgnoreCase : RegexOptions.None);
    }

    /// <summary>A TOML value without the comment after it; an INI value is the rest of the line.</summary>
    private (string Value, string After) Cut(string value)
    {
        if (_format != "toml") return (value, "");
        char quote = '\0';
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (quote != '\0') { if (c == '\\' && quote == '"') i++; else if (c == quote) quote = '\0'; }
            else if (c is '"' or '\'') quote = c;
            else if (c == '#') { string v = value[..i].TrimEnd(); return (v, value[v.Length..]); }
        }
        return (value, "");
    }

    /// <summary>The value as it's written in the file (text in TOML and JSON with its quotes), or null when it isn't there.</summary>
    public string? Get(string key)
    {
        if (_json != null)
        {
            JsonNode? node = _json;
            foreach (var part in key.Split('/'))
            {
                if (node is not JsonObject o || !o.TryGetPropertyValue(part, out node)) return null;
            }
            return node?.ToJsonString() ?? "null";
        }
        var (section, name) = Split(key);
        if (Range(section) is not var (from, to)) return null;
        var line = KeyLine(name);
        for (int i = from; i < to; i++)
            if (line.Match(_lines[i]) is { Success: true } m) return Cut(m.Groups["value"].Value).Value;
        return null;
    }

    public void Set(string key, string value)
    {
        if (value.Contains('\n') || value.Contains('\r') || key.Contains('\n')) return;
        if (Get(key) == value) return;
        _changed = true;
        if (_json != null)
        {
            var parts = key.Split('/');
            var at = _json;
            foreach (var part in parts[..^1])
            {
                if (at[part] is not JsonObject inner) at[part] = inner = new JsonObject();
                at = inner;
            }
            JsonNode? node;
            try { node = JsonNode.Parse(value); } catch (JsonException) { node = JsonValue.Create(value); }
            at[parts[^1]] = node;
            return;
        }
        var (section, name) = Split(key);
        if (Range(section) is not var (from, to))
        {
            if (_lines.Count > 0 && _lines[^1].Trim().Length > 0) _lines.Add("");
            _lines.Add($"[{section}]");
            _lines.Add(name + Equal() + value);
            return;
        }
        var live = KeyLine(name);
        for (int i = from; i < to; i++)
            if (live.Match(_lines[i]) is { Success: true } m)
            {
                _lines[i] = m.Groups["head"].Value + m.Groups["name"].Value + value + Cut(m.Groups["value"].Value).After;
                return;
            }
        var off = KeyLine(name, commented: true); // written out but switched off with a ; or #
        for (int i = from; i < to; i++)
            if (off.Match(_lines[i]) is { Success: true } m)
            {
                _lines[i] = m.Groups["head"].Value + m.Groups["name"].Value + value;
                return;
            }
        // A new one goes after the last line of its section (or, on its own, before the first section).
        if (section == null && _lines.FindIndex(l => l.TrimStart().StartsWith('[')) is >= 0 and var first) to = first;
        while (to > from && _lines[to - 1].Trim().Length == 0) to--;
        _lines.Insert(to, name + Equal() + value);
    }

    /// <summary>" = " or "=", as the file itself does it.</summary>
    private string Equal()
    {
        var sample = _lines.FirstOrDefault(l => l.Contains('=') && l.TrimStart() is { Length: > 0 } t && t[0] is not (';' or '#' or '['));
        if (sample == null) return _format == "toml" ? " = " : "=";
        int at = sample.IndexOf('=');
        return at > 0 && sample[at - 1] == ' ' ? " = " : "=";
    }

    public void Save()
    {
        if (!_changed) return;
        string text = _json != null ? _json.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping })
            : string.Join(_newLine, _lines) + (_endsWithLine ? _newLine : "");
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        string temp = FilePath + ".squaredeck";
        File.WriteAllText(temp, text, _encoding);
        File.Move(temp, FilePath, overwrite: true);
        _changed = false;
    }
}

public sealed record RecompChoice(string Label, Dictionary<string, string> Set, List<string>? Args);

/// <summary>One thing the player can change on a recomp's Game settings page.</summary>
public sealed class RecompSetting
{
    public string Id = "", Label = "", Help = "", Group = "", In = "main";
    public bool Advanced;
    public List<RecompChoice> Choices = new();
    public Dictionary<string, string> Defaults = new(), When = new();
    public bool IsArgs => In == "args";
}

/// <summary>
/// A recomp's own settings (resolution, V-Sync, frame rate…), changed from SquareDeck: Recomp Zone's list says which file
/// they're in and what each choice writes. Read when the page opens, written as soon as something is chosen.
/// </summary>
public sealed class RecompConfig
{
    private sealed record Source(string Path, string Format, Dictionary<string, string> New, bool CanCreate);

    private static readonly HashSet<string> SettingsFiles = new(StringComparer.OrdinalIgnoreCase) { ".ini", ".json", ".toml", ".cfg", ".conf", ".txt", ".properties", "" };

    private readonly Dictionary<string, Source> _sources = new();
    private readonly Dictionary<string, RecompConfigFile> _files = new();
    public RecompInstall Install { get; }
    public List<RecompSetting> Settings { get; } = new();
    /// <summary>The game makes its settings file the first time it runs, and it hasn't yet.</summary>
    public bool StartFirst { get; private set; }

    private RecompConfig(RecompInstall install) => Install = install;

    /// <summary>The part of a listing that describes settings, or null: the developer's own, or the list's.</summary>
    public static JsonObject? Describe(JsonObject listing) =>
        listing["launcher"] is JsonObject l && l["settings"] is JsonArray { Count: > 0 } ? l
        : listing["boot"] is JsonObject b && b["settings"] is JsonObject s && s["settings"] is JsonArray { Count: > 0 } ? s : null;

    /// <summary>Reads what can be changed and the values now. Call it off the interface thread. Null when the list has nothing for it.</summary>
    public static RecompConfig? Load(RecompInstall install)
    {
        if (RecompZone.Listing(install.Id) is not { } listing || Describe(listing) is not { } from) return null;
        var c = new RecompConfig(install);
        bool madeOnFirstStart = from["made_on_first_start"] is JsonValue mv && mv.TryGetValue<bool>(out var made) && made;
        foreach (var node in (from["config"] as JsonArray)?.OfType<JsonObject>() ?? Enumerable.Empty<JsonObject>())
        {
            string id = Text(node["id"]) is { Length: > 0 } i ? i : "main", format = Text(node["format"]).ToLowerInvariant();
            if (format is not ("ini" or "toml" or "json") || Pick(node["file"], install) is not var (path, canCreate) || path == null) continue;
            if (!SettingsFiles.Contains(Path.GetExtension(path))) continue; // the list comes from the web: settings files only
            c._sources[id] = new Source(path, format, Values(node["new"]), canCreate);
        }
        var advanced = ((from["groups"] as JsonArray)?.OfType<JsonObject>() ?? Enumerable.Empty<JsonObject>())
            .Where(g => g["advanced"] is JsonValue av && av.TryGetValue<bool>(out var on) && on).Select(g => Text(g["id"])).ToHashSet();
        foreach (var node in ((JsonArray)from["settings"]!).OfType<JsonObject>())
        {
            var s = new RecompSetting
            {
                Id = Text(node["id"]), Label = Text(node["label"]), Help = Text(node["help"]), Group = Text(node["group"]),
                In = Text(node["in"]) is { Length: > 0 } where ? where : Text(node["config"]) is { Length: > 0 } other ? other : "main",
                Defaults = Values(node["defaults"]), When = Values(node["when"])
            };
            s.Advanced = advanced.Contains(s.Group) || (node["advanced"] is JsonValue av && av.TryGetValue<bool>(out var on) && on);
            if (s.Id.Length == 0 || s.Label.Length == 0) continue;
            if (!s.IsArgs && !c._sources.ContainsKey(s.In)) continue;
            if (node["choices"] is JsonArray choices)
                foreach (var choice in choices.OfType<JsonObject>())
                {
                    var args = choice["args"] is JsonArray a ? a.Select(Text).ToList() : null;
                    if (s.IsArgs && (args == null || args.Any(x => x.Contains('{')))) continue; // needs something SquareDeck doesn't set up
                    var set = Values(choice["set"]);
                    if (!s.IsArgs && (set.Count == 0 || set.Values.Any(v => v.Contains("{input") || v.Contains("{install}") || v.Contains("{data}")))) continue;
                    s.Choices.Add(new RecompChoice(Text(choice["label"]), set, args));
                }
            else if (node["slider"] is JsonObject slider) AddSteps(s, slider, node["args"] as JsonArray);
            if (s.Choices.Count > 1) c.Settings.Add(s);
        }
        if (madeOnFirstStart && c._sources.Count > 0 && c._sources.Values.All(x => !File.Exists(x.Path))) c.StartFirst = true;
        // A file that isn't there and isn't SquareDeck's to make: its settings can't be offered yet.
        else if (c._sources.Values.Any(x => !File.Exists(x.Path) && !x.CanCreate))
        {
            int before = c.Settings.Count;
            c.Settings.RemoveAll(s => !s.IsArgs && c._sources[s.In] is { CanCreate: false } x && !File.Exists(x.Path));
            if (c.Settings.Count == 0 && before > 0) c.StartFirst = true;
        }
        return c.Settings.Count > 0 || c.StartFirst ? c : null;
    }

    /// <summary>A slider as up to about twenty steps to choose from.</summary>
    private static void AddSteps(RecompSetting s, JsonObject slider, JsonArray? args)
    {
        double Number(string name, double other) => slider[name] is JsonValue v && double.TryParse(v.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : other;
        double min = Number("min", 0), max = Number("max", 0), step = Number("step", 1);
        string key = Text(slider["key"]), format = Text(slider["format"]) is { Length: > 0 } f ? f : "%g";
        if (!(max > min) || !(step > 0) || (!s.IsArgs && key.Length == 0) || (s.IsArgs && args == null)) return;
        double count = Math.Floor((max - min) / step + 1e-6);
        int every = (int)Math.Max(1, Math.Ceiling(count / 20));
        if (count > 100_000) return;
        for (int i = 0; ; i += every)
        {
            bool last = i >= count;
            double value = last ? max : min + i * step;
            string shown = Math.Round(value, 4).ToString("0.####", CultureInfo.InvariantCulture), written = format.Contains("{value}") ? format.Replace("{value}", shown) : Print(format, value);
            s.Choices.Add(new RecompChoice(shown, s.IsArgs ? new() : new() { [key] = written },
                s.IsArgs ? args!.Select(a => Text(a).Replace("{value}", written)).ToList() : null));
            if (last) break;
        }
    }

    /// <summary>A number the way the setting asks for it: "%.2f", "%d", "%g" (text around it stays).</summary>
    private static string Print(string format, double value) => Regex.Replace(format, @"%0?(?:\.(\d+))?([fgdi])", m => m.Groups[2].Value switch
    {
        "f" => value.ToString("F" + (m.Groups[1].Success ? m.Groups[1].Value : "6"), CultureInfo.InvariantCulture),
        "d" or "i" => ((long)Math.Round(value)).ToString(CultureInfo.InvariantCulture),
        _ => Math.Round(value, 6).ToString("0.######", CultureInfo.InvariantCulture)
    }).Replace("%%", "%");

    private static string Text(JsonNode? n) => n is JsonValue v ? (v.TryGetValue<string>(out var s) ? s : v.ToString()) : "";

    private static Dictionary<string, string> Values(JsonNode? n) =>
        n is JsonObject o ? o.Where(p => p.Value is JsonValue).ToDictionary(p => p.Key, p => p.Value is JsonValue v && v.TryGetValue<string>(out var s) ? s : p.Value!.ToJsonString()) : new();

    /// <summary>The settings file in use: the first place whose condition is there, or the one without a condition.</summary>
    private static (string? Path, bool CanCreate)? Pick(JsonNode? places, RecompInstall install)
    {
        foreach (var node in places is JsonArray a ? a.ToList() : new List<JsonNode?> { places })
        {
            string path = node is JsonObject o ? Text(o["path"]) : Text(node), condition = node is JsonObject c ? Text(c["if"]) : "";
            if (condition.Length > 0 && (RecompPaths.Resolve(condition, install) is not { } there || !(File.Exists(there) || Directory.Exists(there)))) continue;
            if (path.Contains('*') || RecompPaths.Resolve(path, install) is not { } full) continue;
            return (full, !path.TrimStart().StartsWith("{home}", StringComparison.OrdinalIgnoreCase) && !path.TrimStart().StartsWith('%'));
        }
        return null;
    }

    private RecompConfigFile FileFor(string id)
    {
        if (_files.TryGetValue(id, out var open)) return open;
        var source = _sources[id];
        return _files[id] = new RecompConfigFile(source.Path, source.Format);
    }

    private static bool Same(string? a, string? b)
    {
        if (a == null || b == null) return false;
        a = a.Trim().Trim('"'); b = b.Trim().Trim('"'); // text has its quotes in the file, and not always in the list
        if (a.Equals(b, StringComparison.OrdinalIgnoreCase)) return true;
        return double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out var y) && Math.Abs(x - y) < 1e-6;
    }

    private string? Value(RecompSetting s, string key) => FileFor(s.In).Get(key) ?? s.Defaults.GetValueOrDefault(key);

    /// <summary>The choice in use, or -1 when the file has something else.</summary>
    public int Current(RecompSetting s)
    {
        if (s.IsArgs)
        {
            string? picked = RecompPrefs.Current.ArgPicks.GetValueOrDefault(Install.Id)?.GetValueOrDefault(s.Id);
            return picked == null ? s.Choices.FindIndex(c => c.Args!.Count == 0) : s.Choices.FindIndex(c => c.Label == picked);
        }
        return s.Choices.FindIndex(c => c.Set.All(p => Same(Value(s, p.Key), p.Value)));
    }

    /// <summary>What's shown for it: the choice's name, or the file's own value when it's none of them.</summary>
    public string Shown(RecompSetting s)
    {
        int at = Current(s);
        if (at >= 0) return s.Choices[at].Label;
        if (s.IsArgs) return "Game's own";
        string? value = Value(s, s.Choices[0].Set.Keys.First());
        return value is { Length: > 0 and < 40 } ? value.Trim('"') : "Not set";
    }

    /// <summary>It does something now (some settings only count while another has a certain value).</summary>
    public bool Applies(RecompSetting s)
    {
        if (s.IsArgs || s.When.Count == 0) return true;
        return s.When.All(w =>
        {
            string? now = FileFor(s.In).Get(w.Key) ?? s.Defaults.GetValueOrDefault(w.Key)
                          ?? Settings.Where(o => o.In == s.In).Select(o => o.Defaults.GetValueOrDefault(w.Key)).FirstOrDefault(v => v != null);
            return Same(now, w.Value);
        });
    }

    /// <summary>Writes a choice (or keeps it, for one passed to the program when it starts).</summary>
    public void Choose(RecompSetting s, int choice)
    {
        var picked = s.Choices[choice];
        if (s.IsArgs)
        {
            var prefs = RecompPrefs.Current;
            if (!prefs.ArgPicks.TryGetValue(Install.Id, out var picks)) prefs.ArgPicks[Install.Id] = picks = new();
            picks[s.Id] = picked.Label;
            prefs.StartArgs[Install.Id] = Settings.Where(x => x.IsArgs && picks.ContainsKey(x.Id)).SelectMany(x => x.Choices.FirstOrDefault(c => c.Label == picks[x.Id])?.Args ?? new()).ToList();
            prefs.Save();
            return;
        }
        Write(s.In, picked.Set);
    }

    /// <summary>Everything back to the developer's defaults.</summary>
    public void Reset()
    {
        foreach (var group in Settings.Where(s => !s.IsArgs).GroupBy(s => s.In))
            Write(group.Key, group.SelectMany(s => s.Defaults.Where(d => s.Choices.Any(c => c.Set.ContainsKey(d.Key)))).GroupBy(d => d.Key).ToDictionary(g => g.Key, g => g.First().Value));
        if (RecompPrefs.Current.ArgPicks.Remove(Install.Id) | RecompPrefs.Current.StartArgs.Remove(Install.Id)) RecompPrefs.Current.Save();
    }

    private void Write(string id, Dictionary<string, string> values)
    {
        _files.Remove(id); // as it is on disk now: the game may have saved it meanwhile
        var file = FileFor(id);
        try
        {
            if (!file.Exists) foreach (var (key, value) in _sources[id].New) if (!value.Contains('{')) file.Set(key, value);
            foreach (var (key, value) in values) file.Set(key, value);
            file.Save();
        }
        finally { _files.Remove(id); }
    }
}
