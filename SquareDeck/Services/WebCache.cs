using System.Collections.Concurrent;
using System.IO;

namespace SquareDeck.Services;

/// <summary>
/// 9.2.7: answers from the web kept on disk (news, review summaries, achievements, DLC names), so a game's page can
/// show them the moment it opens and bring them up to date in the background. One request per item is in flight at a
/// time: the page and the Home preload share it instead of asking twice. Counted and trimmed with the rest of the
/// downloaded art (Settings > Updates and data > Downloaded art and video).
/// </summary>
public static class WebCache
{
    public static string Dir => Path.Combine(Settings.DataDir, "webcache");

    private static readonly ConcurrentDictionary<string, Lazy<Task<string?>>> Inflight = new();

    private static string FileFor(string kind, string key)
    {
        var safe = string.Concat((kind + "-" + key).Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_'));
        return Path.Combine(Dir, safe + ".txt");
    }

    /// <summary>The kept copy, however old, or null.</summary>
    public static string? Peek(string kind, string key)
    {
        try
        {
            var file = FileFor(kind, key);
            return File.Exists(file) ? File.ReadAllText(file) : null;
        }
        catch (Exception) { return null; }
    }

    private static bool Fresh(string kind, string key, TimeSpan maxAge)
    {
        try
        {
            var file = FileFor(kind, key);
            return File.Exists(file) && DateTime.UtcNow - File.GetLastWriteTimeUtc(file) < maxAge;
        }
        catch (Exception) { return false; }
    }

    /// <summary>
    /// The kept copy straight away when there is one (asked for again in the background once it's older than
    /// <paramref name="maxAge"/>); otherwise fetched now. <paramref name="fetch"/> returns null when it fails.
    /// </summary>
    public static async Task<string?> GetAsync(string kind, string key, TimeSpan maxAge, Func<Task<string?>> fetch, CancellationToken ct)
    {
        var kept = Peek(kind, key);
        if (kept != null)
        {
            if (!Fresh(kind, key, maxAge)) _ = Refresh(kind, key, fetch);
            return kept;
        }
        return await Refresh(kind, key, fetch).WaitAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Always asks the web (sharing a request already on its way); the kept copy if that fails.</summary>
    public static async Task<string?> FetchAsync(string kind, string key, Func<Task<string?>> fetch, CancellationToken ct)
    {
        var text = await Refresh(kind, key, fetch).WaitAsync(ct).ConfigureAwait(false);
        return text ?? Peek(kind, key);
    }

    /// <summary>
    /// A page's text by its address, through <paramref name="http"/>: the kept copy straight away (refreshed in the
    /// background once older than <paramref name="maxAge"/>), else fetched now. Throws like GetStringAsync when there's
    /// neither, so callers handle it as before.
    /// </summary>
    public static async Task<string> TextAsync(System.Net.Http.HttpClient http, string kind, string url, TimeSpan maxAge, CancellationToken ct)
    {
        var key = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(url)))[..20];
        async Task<string?> Fetch()
        {
            try { return await http.GetStringAsync(url).ConfigureAwait(false); }
            catch (Exception) { return null; }
        }
        // A max age of zero: asked for now (a Refresh), the kept copy only if that fails.
        var text = maxAge <= TimeSpan.Zero ? await FetchAsync(kind, key, Fetch, ct).ConfigureAwait(false)
                                           : await GetAsync(kind, key, maxAge, Fetch, ct).ConfigureAwait(false);
        return text ?? throw new System.Net.Http.HttpRequestException("Couldn't reach " + new Uri(url).Host);
    }

    /// <summary>Fetches and keeps it when there's no copy younger than <paramref name="maxAge"/>.</summary>
    public static Task Warm(string kind, string key, TimeSpan maxAge, Func<Task<string?>> fetch) =>
        Fresh(kind, key, maxAge) ? Task.CompletedTask : Refresh(kind, key, fetch);

    private static Task<string?> Refresh(string kind, string key, Func<Task<string?>> fetch)
    {
        string id = kind + "|" + key;
        // Lazy: the request starts only once it's in the list, so it can always take itself off again.
        return Inflight.GetOrAdd(id, k => new Lazy<Task<string?>>(() => Task.Run(async () =>
        {
            try
            {
                var text = await fetch().ConfigureAwait(false);
                if (text != null)
                {
                    Directory.CreateDirectory(Dir);
                    var file = FileFor(kind, key);
                    var temp = file + ".tmp";
                    await File.WriteAllTextAsync(temp, text).ConfigureAwait(false);
                    File.Move(temp, file, overwrite: true);
                }
                return text;
            }
            catch (Exception) { return null; }
            finally { Inflight.TryRemove(id, out _); }
        }))).Value;
    }
}
