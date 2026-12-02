using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;

namespace SquareDeck.Services;

/// <summary>
/// 9.2.7: one connection setup for all of SquareDeck's web requests. Every part used to make its own (SteamGridDB a new
/// one for each lookup), each with its own connections, so the same servers were connected to again and again. Now they
/// share one pool of connections (kept warm, refreshed every few minutes so a changed address is picked up), with
/// compressed answers. It also notices when the internet is gone, so pages can say they're showing what was saved.
/// </summary>
public static class Net
{
    private static readonly Tracker Shared = new(new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        PooledConnectionIdleTimeout = TimeSpan.FromMinutes(2),
        ConnectTimeout = TimeSpan.FromSeconds(12),
        MaxConnectionsPerServer = 8,
        AutomaticDecompression = DecompressionMethods.All,
    });

    /// <summary>A client on the shared connections. Its own timeout and headers (none unless given, as before); disposing it leaves the connections alone.</summary>
    public static HttpClient Client(TimeSpan timeout, string userAgent = "")
    {
        var c = new HttpClient(Shared, disposeHandler: false) { Timeout = timeout };
        if (userAgent.Length > 0) c.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);
        return c;
    }

    // ---- offline

    private static DateTime _lastFailure = DateTime.MinValue, _lastSuccess = DateTime.MinValue;
    private static int _failStreak; // requests in a row that couldn't reach their server
    private static bool _offline;

    /// <summary>Raised (on any thread) when the internet goes away or comes back.</summary>
    public static event Action? OfflineChanged;

    static Net()
    {
        try { NetworkChange.NetworkAvailabilityChanged += (_, _) => Update(); } catch (Exception) { }
    }

    /// <summary>
    /// No internet: Windows has no network, or the last requests couldn't reach their servers (and none has since). Pages
    /// show what was saved then.
    /// </summary>
    public static bool Offline => _offline;

    private static void Update()
    {
        bool available;
        try { available = NetworkInterface.GetIsNetworkAvailable(); } catch (Exception) { available = true; }
        // One site being down isn't "offline": it takes two requests in a row failing, with none getting through since.
        bool now = !available || (_failStreak >= 2 && _lastFailure > _lastSuccess && DateTime.UtcNow - _lastFailure < TimeSpan.FromMinutes(2));
        if (now == _offline) return;
        _offline = now;
        try { OfflineChanged?.Invoke(); } catch (Exception) { }
    }

    /// <summary>Called once at startup, so Offline is right before the first request.</summary>
    public static void Init() => Update();

    /// <summary>Notes whether requests get through (any answer from the server counts, even an error page).</summary>
    private sealed class Tracker : DelegatingHandler
    {
        public Tracker(HttpMessageHandler inner) : base(inner) { }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            try
            {
                var response = await base.SendAsync(request, ct).ConfigureAwait(false);
                _lastSuccess = DateTime.UtcNow;
                _failStreak = 0;
                if (_offline) Update();
                return response;
            }
            catch (HttpRequestException)
            {
                _lastFailure = DateTime.UtcNow;
                Interlocked.Increment(ref _failStreak);
                Update();
                throw;
            }
        }
    }
}
