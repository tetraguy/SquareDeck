using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace SquareDeck.Services;

/// <summary>
/// HowLongToBeat's own page, opened out of sight in SquareDeck's web view, asked when the site doesn't answer a plain
/// request: the search is made by the page itself, as when you type in its search box. If the site shows something a
/// person has to answer, it's left at that. The page is closed again after a couple of minutes without a question.
/// </summary>
public static class HltbPage
{
    private const string Site = "https://howlongtobeat.com/";
    private static WebView2? _web;
    private static Task<bool>? _opening;
    private static int _asked;
    private static readonly Dictionary<int, TaskCompletionSource<string?>> Waiting = new();
    private static DispatcherTimer? _rest;

    /// <summary>The site's answer (JSON) for some words, or null when the page couldn't be used. From any thread.</summary>
    public static async Task<string?> SearchAsync(string terms, CancellationToken ct)
    {
        if (Application.Current?.MainWindow is not MainWindow host) return null;
        return await await host.Dispatcher.InvokeAsync(() => AskAsync(host, terms, ct));
    }

    private static async Task<string?> AskAsync(MainWindow host, string terms, CancellationToken ct)
    {
        try
        {
            if (!await (_opening ??= OpenAsync(host))) { Close(); return null; }
            if (_web?.CoreWebView2 is not { } core) return null;
            _rest?.Stop();
            int id = ++_asked;
            var answer = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
            Waiting[id] = answer;
            await core.ExecuteScriptAsync(Script.Replace("%ID%", id.ToString()).Replace("%TERMS%", JsonSerializer.Serialize(terms)));
            var done = await Task.WhenAny(answer.Task, Task.Delay(TimeSpan.FromSeconds(25), ct));
            Waiting.Remove(id);
            _rest?.Start();
            return done == answer.Task ? await answer.Task : null;
        }
        catch (Exception) { Close(); return null; }
    }

    private static async Task<bool> OpenAsync(MainWindow host)
    {
        var environment = await CoreWebView2Environment.CreateAsync(null, System.IO.Path.Combine(Settings.DataDir, "HltbPage"));
        // A 2-pixel view just outside the window: it has to be part of the window to run, but nobody sees it.
        _web = new WebView2
        {
            Width = 2, Height = 2, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(-40, -40, 0, 0), IsHitTestVisible = false, Focusable = false
        };
        Panel.SetZIndex(_web, -100);
        host.RootGrid.Children.Add(_web);
        await _web.EnsureCoreWebView2Async(environment);
        var core = _web.CoreWebView2;
        core.IsMuted = true;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.NewWindowRequested += (_, e) => e.Handled = true;
        core.DownloadStarting += (_, e) => e.Cancel = true;
        // Only its words are needed: pictures, video and adverts stay unloaded.
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.Image);
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.Media);
        core.WebResourceRequested += (_, e) => e.Response = core.Environment.CreateWebResourceResponse(null, 204, "No Content", "");
        core.WebMessageReceived += (_, e) =>
        {
            try
            {
                using var doc = JsonDocument.Parse(e.TryGetWebMessageAsString());
                if (Waiting.TryGetValue(doc.RootElement.GetProperty("id").GetInt32(), out var one))
                    one.TrySetResult(doc.RootElement.TryGetProperty("text", out var t) ? t.GetString() : null);
            }
            catch (Exception) { }
        };
        var loaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        core.NavigationCompleted += (_, e) => loaded.TrySetResult(e.IsSuccess);
        core.Navigate(Site);
        var first = await Task.WhenAny(loaded.Task, Task.Delay(TimeSpan.FromSeconds(25)));
        if (_rest == null)
        {
            _rest = new DispatcherTimer { Interval = TimeSpan.FromMinutes(2) };
            _rest.Tick += (_, _) => Close();
        }
        return first == loaded.Task && await loaded.Task;
    }

    private static void Close()
    {
        _rest?.Stop();
        _opening = null;
        foreach (var one in Waiting.Values.ToList()) one.TrySetResult(null);
        Waiting.Clear();
        if (_web == null) return;
        var web = _web;
        _web = null;
        try { (web.Parent as Panel)?.Children.Remove(web); web.Dispose(); } catch (Exception) { }
    }

    // The same steps as HowLongToBeat.cs: the search address from the page's scripts, its short-lived key, then the search.
    private const string Script = """
        (async () => {
          const send = text => window.chrome.webview.postMessage(JSON.stringify({ id: %ID%, text }));
          try {
            if (!window.sdPath) {
              window.sdPath = 'search/site';
              const find = /fetch\s*\(\s*["']\/api\/([a-zA-Z0-9_\/]+)[^"']*["']\s*,\s*\{[^}]*method:\s*["']POST["'][^}]*\}/is;
              for (const s of [...document.querySelectorAll('script[src*="/_next/static/chunks/"]')].map(x => x.src)) {
                const m = (await fetch(s).then(r => r.text())).match(find);
                if (m) { window.sdPath = m[1].replace(/\/$/, ''); break; }
              }
            }
            const url = '/api/' + window.sdPath;
            let token = null, key = null, value = null;
            try {
              const auth = await fetch(url + '/init?t=' + Date.now()).then(r => r.json());
              for (const [k, v] of Object.entries(auth)) {
                const l = k.toLowerCase();
                if (l === 'token') token = String(v); else if (l.includes('key')) key = String(v); else if (l.includes('val')) value = String(v);
              }
            } catch (e) { }
            const body = {
              searchType: 'games', searchTerms: %TERMS%.split(' ').filter(x => x), searchPage: 1, size: 20,
              searchOptions: {
                games: { userId: 0, platform: '', sortCategory: 'popular', rangeCategory: 'main', rangeTime: { min: 0, max: 0 },
                         gameplay: { perspective: '', flow: '', genre: '', difficulty: '' }, rangeYear: { max: '', min: '' }, modifier: 'hide_dlc' },
                users: { sortCategory: 'postcount' }, lists: { sortCategory: 'follows' }, filter: '', sort: 0, randomizer: 0
              },
              useCache: true
            };
            if (key && value !== null) body[key] = value;
            const headers = { 'Content-Type': 'application/json' };
            if (token !== null) headers['x-auth-token'] = token;
            if (key !== null) headers['x-hp-key'] = key;
            if (value !== null) headers['x-hp-val'] = value;
            const answer = await fetch(url, { method: 'POST', headers, body: JSON.stringify(body) });
            send(answer.ok ? await answer.text() : null);
          } catch (e) { send(null); }
        })();
        """;
}
