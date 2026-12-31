using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media;

namespace SquareDeck.Services;

public enum InstallPhase { Preparing, Downloading, Installing, Finishing, Done, Settling, Failed, Cancelled }

/// <summary>
/// An app being installed (a game store, or something from the Microsoft Store): how far along it is, for the page that
/// shows it (Screens/AppInstallScreen.cs). It carries on when that page is put away, and says so when it's finished.
/// </summary>
public sealed class AppInstallJob
{
    private readonly CancellationTokenSource _stop = new();
    private readonly object _gate = new();
    private long _markBytes;
    private DateTime _markAt;
    private bool _downloaded;

    public string Name { get; init; } = "";
    public ImageSource? Picture { get; init; }

    /// <summary>From the Microsoft Store: it gives one percentage for everything, and no download size.</summary>
    public bool FromMicrosoftStore { get; init; }

    public DateTime Started { get; } = DateTime.UtcNow;
    public InstallPhase Phase { get; private set; } = InstallPhase.Preparing;

    /// <summary>0 to 1 for this phase, or -1 while there's no telling.</summary>
    public double Fraction { get; private set; } = -1;
    public double DoneBytes { get; private set; }
    public double TotalBytes { get; private set; }
    /// <summary>Bytes a second, smoothed; 0 until known.</summary>
    public double Speed { get; private set; }

    /// <summary>The page is showing it now (so nothing pops up at the end).</summary>
    public bool Watched { get; set; }

    public bool Ended => Phase >= InstallPhase.Done;

    /// <summary>Stopping is only offered before the app's own installer has started.</summary>
    public bool CanCancel => Phase is InstallPhase.Preparing or InstallPhase.Downloading && !FromMicrosoftStore;

    /// <summary>What the page says at the end, its buttons, and what choosing one does (-1: closed with B).</summary>
    public string EndText { get; set; } = "";
    public (string Glyph, string Label)[] EndButtons { get; set; } = { ("\uE73E", "Done") };
    public Func<int, Task>? Chosen { get; set; }

    internal CancellationToken Token => _stop.Token;
    public void Cancel() { if (CanCancel) _stop.Cancel(); }

    internal void To(InstallPhase phase, double fraction = -1)
    {
        lock (_gate) { Phase = phase; Fraction = fraction; }
    }

    internal void Bytes(double done, double total)
    {
        lock (_gate)
        {
            var now = DateTime.UtcNow;
            if (Phase != InstallPhase.Downloading || Math.Abs(total - TotalBytes) > 1 || done < DoneBytes)
            {
                _markAt = now; // a new file
                _markBytes = (long)done;
                Speed = 0;
            }
            else if ((now - _markAt).TotalSeconds is >= 0.7 and var seconds)
            {
                double rate = (done - _markBytes) / seconds;
                Speed = Speed <= 0 ? rate : Speed * 0.6 + rate * 0.4;
                _markAt = now;
                _markBytes = (long)done;
            }
            Phase = InstallPhase.Downloading;
            DoneBytes = done;
            TotalBytes = total;
            Fraction = total > 0 ? Math.Clamp(done / total, 0, 1) : -1;
            _downloaded = total > 0 && done >= total;
        }
    }

    // ---------------------------------------------------------------- winget

    private static readonly Regex Sizes = new(@"(\d+(?:[.,]\d+)?)\s*([KMGT]?B)\s*/\s*(\d+(?:[.,]\d+)?)\s*([KMGT]?B)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex Percent = new(@"(?<![\d.,])(\d{1,3})\s?%", RegexOptions.Compiled);

    /// <summary>
    /// One piece of what winget prints. Its words come in Windows' own language, so only what looks the same in every
    /// language counts: the address it downloads from, "12.3 MB / 120 MB", a percentage, and a line of text after those.
    /// </summary>
    internal void Read(string piece)
    {
        if (Sizes.Match(piece) is { Success: true } m)
        {
            Bytes(Amount(m.Groups[1].Value, m.Groups[2].Value), Amount(m.Groups[3].Value, m.Groups[4].Value));
            return;
        }
        if (Percent.Match(piece) is { Success: true } p && int.TryParse(p.Groups[1].Value, out int percent) && percent <= 100)
        {
            To(InstallPhase.Installing, percent / 100.0);
            return;
        }
        if (piece.Count(char.IsLetter) < 4) return; // the turning line, or an empty bar
        if (FromMicrosoftStore) return;
        if (piece.Contains("://", StringComparison.Ordinal) && Phase is InstallPhase.Preparing or InstallPhase.Installing && Regex.IsMatch(piece, @"https?://\S+\.(exe|msi|msix\w*|appx\w*|zip)\b", RegexOptions.IgnoreCase))
        {
            lock (_gate) { DoneBytes = TotalBytes = 0; _downloaded = false; }
            To(InstallPhase.Downloading);
            return;
        }
        // Text after the download: checked, and the app's own installer is starting.
        if (Phase == InstallPhase.Downloading && (_downloaded || TotalBytes <= 0)) To(InstallPhase.Installing);
    }

    private static double Amount(string number, string unit)
    {
        double value = double.TryParse(number.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
        return value * char.ToUpperInvariant(unit[0]) switch { 'K' => 1024d, 'M' => 1024d * 1024, 'G' => 1024d * 1024 * 1024, 'T' => 1024d * 1024 * 1024 * 1024, _ => 1 };
    }

    /// <summary>Runs winget and follows what it prints. True when it says it worked. Stopping ends winget.</summary>
    public async Task<bool> WingetAsync(string arguments)
    {
        if (FromMicrosoftStore) To(InstallPhase.Installing);
        var start = new ProcessStartInfo("winget", arguments)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        using var p = Process.Start(start) ?? throw new InvalidOperationException("Could not start winget");
        var errors = p.StandardError.ReadToEndAsync();
        using var stop = Token.Register(() => { try { p.Kill(true); } catch (Exception) { } });
        var buffer = new char[512];
        var piece = new StringBuilder();
        int n;
        // The bar is redrawn over itself (a return without a new line), so a piece ends at either.
        while ((n = await p.StandardOutput.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) > 0)
            for (int i = 0; i < n; i++)
            {
                if (buffer[i] is not ('\r' or '\n')) { if (piece.Length < 2000) piece.Append(buffer[i]); continue; }
                if (piece.Length > 0) Read(piece.ToString());
                piece.Clear();
            }
        await p.WaitForExitAsync().ConfigureAwait(false);
        await errors.ConfigureAwait(false);
        Token.ThrowIfCancellationRequested();
        return p.ExitCode == 0;
    }
}

public static class AppInstalls
{
    /// <summary>The one under way (Windows installs one at a time), or null.</summary>
    public static AppInstallJob? Current { get; private set; }

    /// <summary>
    /// Runs a job to its end. The work says how it went (Done, Settling: finished but not there yet, or Failed) and
    /// fills in the words and buttons for the end. Call on the interface thread.
    /// </summary>
    public static async Task RunAsync(MainWindow host, AppInstallJob job, Func<AppInstallJob, Task<InstallPhase>> work)
    {
        Current = job;
        var end = InstallPhase.Failed;
        try { end = await work(job); }
        catch (OperationCanceledException) { end = InstallPhase.Cancelled; }
        catch (Exception ex) { CrashLog.Write("Installing " + job.Name, ex); }
        finally
        {
            job.To(end, end == InstallPhase.Done ? 1 : -1);
            Current = null;
        }
        if (job.Watched || end == InstallPhase.Cancelled) return;
        host.ShowToast("DOWNLOAD", job.Name, Loc.T(end switch
        {
            InstallPhase.Done => "has finished installing",
            InstallPhase.Settling => "is still setting up",
            _ => "couldn't be installed"
        }), "", "app", job.Picture);
    }
}
