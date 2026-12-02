using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace SquareDeck.Services;

/// <summary>
/// Search for Recomp Zone. A forgiving match that ranks the results, instead of looking for the exact text:
/// <list type="bullet">
/// <item>Accents, case and punctuation don't matter: "pokemon" finds Pokémon, "majoras mask" finds Majora's Mask, and
/// "spiderman", "spider man" and "Spider-Man" are the same.</item>
/// <item>Words can be in any order and needn't be next to each other: "zelda majora", "mario kart 64".</item>
/// <item>The start of a word is enough ("ocar" finds Ocarina), Roman numerals and numbers are the same ("god of war 2"
/// finds God of War II), and short forms work ("oot", "sm64", "mk64", "gow").</item>
/// <item>A small typo still finds the game ("ocarnia", "banjo kazoie").</item>
/// </list>
/// Names count most (the recomp, the original game, the list's own title for it, and each game of a release with
/// several), then the console, the maker, the series, the genre and tags, then the description.
/// </summary>
public static class RecompSearch
{
    private sealed class Index
    {
        public string[] Strong = Array.Empty<string>(), Medium = Array.Empty<string>(), Weak = Array.Empty<string>();
        public string StrongText = "", StrongSquashed = "", NameText = "", GameText = "";
        public string[] Acronyms = Array.Empty<string>();
    }

    private static readonly ConditionalWeakTable<RecompGame, Index> Indexes = new();

    /// <summary>Words a search can leave out (or include) without changing what it finds.</summary>
    private static readonly HashSet<string> StopWords = new() { "the", "of", "a", "an", "and", "to", "in", "on", "for", "recomp", "recompiled", "recompilation", "port", "pc" };

    private static readonly Dictionary<string, string> Roman = new()
    {
        ["ii"] = "2", ["iii"] = "3", ["iv"] = "4", ["v"] = "5", ["vi"] = "6", ["vii"] = "7", ["viii"] = "8", ["ix"] = "9", ["x"] = "10",
        ["xi"] = "11", ["xii"] = "12", ["xiii"] = "13"
    };

    /// <summary>Lower case, no accents, '&amp;' as "and", apostrophes dropped ("majora's" is "majoras"), other punctuation as spaces.</summary>
    public static string Fold(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var sb = new StringBuilder(text.Length);
        foreach (char c in text.Normalize(NormalizationForm.FormD))
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(c);
            if (cat == UnicodeCategory.NonSpacingMark) continue;
            if (c is '\'' or '’' or '‘' or '`') continue;
            if (c == '&') { sb.Append(" and "); continue; }
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            else sb.Append(' ');
        }
        // "mario64" and "mario 64" alike: a break between letters and digits.
        var spaced = new StringBuilder(sb.Length + 8);
        for (int i = 0; i < sb.Length; i++)
        {
            if (i > 0 && sb[i] != ' ' && sb[i - 1] != ' ' && char.IsDigit(sb[i]) != char.IsDigit(sb[i - 1])) spaced.Append(' ');
            spaced.Append(sb[i]);
        }
        return string.Join(' ', spaced.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private static string Canon(string word) => Roman.TryGetValue(word, out var n) ? n : word;

    private static string[] Words(string text) => Fold(text).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Canon).ToArray();

    /// <summary>First letters of the words (numbers kept whole): "Super Mario 64" is "sm64", "Gears of War" is "gow".</summary>
    private static IEnumerable<string> AcronymsOf(string text)
    {
        var raw = Fold(text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (raw.Length < 2) yield break;
        string Make(IEnumerable<string> words) => string.Concat(words.Select(w => char.IsDigit(w[0]) ? w : w[..1]));
        yield return Make(raw);                                         // with "of", "the": "tlozoot", "gow"
        yield return Make(raw.Where(w => !StopWords.Contains(w)));      // without: "lzoot"
        yield return Make(raw.Select(Canon));                           // numerals as numbers: "ff10"
    }

    private static Index IndexOf(RecompGame g) => Indexes.GetValue(g, Build);

    private static Index Build(RecompGame g)
    {
        var strongTexts = new List<string> { g.Name, g.Game, g.TitleName };
        strongTexts.AddRange(g.PackGames);
        var mediumTexts = new List<string> { g.ConsoleName, g.Origin, g.Developer, g.AboutSeries, g.AboutDeveloper, g.AboutPublisher, g.GenreName };
        mediumTexts.AddRange(g.Tags);
        mediumTexts.AddRange(g.AboutGenres);
        var folded = strongTexts.Where(t => t.Length > 0).Select(Fold).ToList();
        var strongText = string.Join("|", folded);
        return new Index
        {
            Strong = strongTexts.SelectMany(Words).Distinct().ToArray(),
            Medium = mediumTexts.SelectMany(Words).Distinct().ToArray(),
            Weak = Words(g.Blurb + " " + g.Summary).Distinct().ToArray(),
            StrongText = strongText,
            StrongSquashed = string.Join("|", folded.Select(f => f.Replace(" ", ""))),
            NameText = Fold(g.Name),
            GameText = Fold(g.Game),
            Acronyms = strongTexts.Where(t => t.Length > 0).SelectMany(AcronymsOf).Where(a => a.Length >= 2).Distinct().ToArray()
        };
    }

    /// <summary>How well one search word matches a list of words: 10 the same, 7 the start, 4 inside, 3 a typo away.</summary>
    private static int WordScore(string q, string[] words)
    {
        int best = 0;
        // Short words and numbers count only whole: "re" isn't the start of every "Recompiled", nor "4" of "48".
        bool wholeOnly = q.Length <= 2 || q.All(char.IsDigit);
        foreach (var w in words)
        {
            if (w == q) return 10;
            if (wholeOnly) continue;
            if (w.StartsWith(q, StringComparison.Ordinal)) best = Math.Max(best, 7);
            else if (q.Length >= 4 && w.Contains(q, StringComparison.Ordinal)) best = Math.Max(best, 4);
            else if (best < 3 && q.Length >= 4 && Math.Abs(w.Length - q.Length) <= 2 && !char.IsDigit(q[0]))
            {
                int limit = q.Length >= 8 ? 2 : 1;
                if (Distance(q, w.Length > q.Length + limit ? w[..(q.Length + limit)] : w, limit) <= limit) best = 3;
            }
        }
        return best;
    }

    /// <summary>Edit distance (with swapped letters as one edit), stopping early once it passes <paramref name="limit"/>.</summary>
    private static int Distance(string a, string b, int limit)
    {
        if (Math.Abs(a.Length - b.Length) > limit) return limit + 1;
        var d = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (int j = 0; j <= b.Length; j++) d[0, j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            int rowMin = int.MaxValue;
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                int v = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) v = Math.Min(v, d[i - 2, j - 2] + 1);
                d[i, j] = v;
                rowMin = Math.Min(rowMin, v);
            }
            if (rowMin > limit) return limit + 1;
        }
        return d[a.Length, b.Length];
    }

    /// <summary>How well a recomp matches the search; 0 when it doesn't.</summary>
    public static int Score(RecompGame g, string query)
    {
        var folded = Fold(query);
        if (folded.Length == 0) return 1;
        var ix = IndexOf(g);
        var words = folded.Split(' ').Select(Canon).ToArray();
        var needed = words.Where(w => !StopWords.Contains(w)).ToArray();
        if (needed.Length == 0) needed = words;

        int score = 0;
        bool all = true;
        foreach (var q in needed)
        {
            int s = WordScore(q, ix.Strong) * 3;
            if (s < 30) s = Math.Max(s, WordScore(q, ix.Medium) * 2);
            if (s == 0 && q.Length >= 4) s = WordScore(q, ix.Weak) >= 7 ? 5 : 0; // the description: whole words or starts only
            if (s == 0) { all = false; break; }
            score += s;
        }

        string squashed = folded.Replace(" ", "");
        // Short forms typed as one word: "oot", "sm64", "mk64", "re4". The whole short form counts most.
        int acronym = 0;
        if (!query.Trim().Any(char.IsWhiteSpace) && squashed.Length is >= 2 and <= 7)
        {
            if (ix.Acronyms.Contains(squashed)) acronym = 60;
            else if (squashed.Length >= 3 && ix.Acronyms.Any(a => a.EndsWith(squashed, StringComparison.Ordinal))) acronym = 45;
        }
        if (!all)
        {
            // "spiderman" for "Spider-Man", "supermario64" for "Super Mario 64": the letters run together.
            if (squashed.Length >= 4 && ix.StrongSquashed.Contains(squashed, StringComparison.Ordinal)) score = 20 + squashed.Length;
            else if (acronym > 0) score = acronym;
            else return 0;
        }
        else score = Math.Max(score, acronym);

        // The whole search as written, in a name: better still; the name itself: best.
        if (ix.StrongText.Contains(folded, StringComparison.Ordinal)) score += 15;
        if (ix.NameText == folded || ix.GameText == folded) score += 30;
        else if (ix.NameText.StartsWith(folded, StringComparison.Ordinal) || ix.GameText.StartsWith(folded, StringComparison.Ordinal)) score += 12;
        return Math.Max(1, score);
    }

    /// <summary>The recomps that match, best first (then the most-starred).</summary>
    public static List<(RecompGame Game, int Score)> Find(IEnumerable<RecompGame> games, string query) =>
        games.Select(g => (Game: g, Score: Score(g, query)))
             .Where(x => x.Score > 0)
             .OrderByDescending(x => x.Score).ThenByDescending(x => x.Game.Stars)
             .ToList();
}
