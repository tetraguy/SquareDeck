using System.Windows.Controls;
using SquareDeck.Services;

namespace SquareDeck.Screens;

/// <summary>"Open a program" for a button: everything in the Start menu, or any program or shortcut on the drive.</summary>
public sealed class ProgramPickerScreen : ListScreen
{
    private readonly TaskCompletionSource<string?> _done = new();
    private readonly CancellationTokenSource _icons = new();
    private List<InstalledApp>? _apps;
    private string? _error;

    public ProgramPickerScreen() : base("Open a program") { }

    /// <summary>The action for the chosen program, or null when none was chosen.</summary>
    public Task<string?> Result => _done.Task;

    public override void OnShown()
    {
        Rebuild();
        _ = ScanAsync();
    }

    public override void OnClosed()
    {
        _icons.Cancel();
        _done.TrySetResult(null);
    }

    private async Task ScanAsync()
    {
        try { _apps = await Task.Run(() => InstalledApps.ScanAsync()); }
        catch (Exception ex) { _apps = new(); _error = "Couldn't list installed apps: " + ex.Message; }
        if (Host.IsTop(this)) Rebuild();
    }

    private void Choose(string target, string name)
    {
        _done.TrySetResult(OpenProgram.Action(target, name));
        Host.Pop(this);
    }

    protected override void Build()
    {
        AddNote("If the program is already open, the button brings it to the front instead of opening it again.");
        AddRow("Choose a file\u2026", null, "\uE8E5", click: () => _ = BrowseAsync(), subtitle: "Any program or shortcut on this PC");
        AddHeader("Installed on this PC");
        if (_apps == null) { AddNote("Scanning installed apps\u2026"); return; }
        if (_error != null) AddNote(_error);
        var pending = new List<(Image View, string AppId)>();
        foreach (var app in _apps)
        {
            var a = app;
            var icon = new Image();
            AddRow(a.Name, null, icon: icon, click: () => Choose(a.AppId, a.Name));
            pending.Add((icon, a.AppId));
        }
        var ct = _icons.Token;
        Task.Run(() =>
        {
            foreach (var (view, id) in pending)
            {
                if (ct.IsCancellationRequested) return;
                var source = ShellThumb.ForApp(id, 48);
                if (source != null) Dispatcher.BeginInvoke(new Action(() => view.Source = source));
            }
        }, ct);
    }

    private async Task BrowseAsync()
    {
        var path = await Host.PickFileAsync("Choose a program", new[] { ".exe", ".lnk", ".bat", ".cmd", ".url" });
        if (string.IsNullOrEmpty(path)) return;
        string name = System.IO.Path.GetFileNameWithoutExtension(path);
        try { if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && System.Diagnostics.FileVersionInfo.GetVersionInfo(path).FileDescription is { Length: > 0 } d) name = d; }
        catch (Exception) { }
        Choose(path, name);
    }

    /// <summary>
    /// An action picked from a list, ready to be kept: "Open a program" asks which one first. Null when that was cancelled.
    /// </summary>
    public static async Task<string?> FinishAsync(MainWindow host, string action)
    {
        if (action != "program") return action;
        var picker = new ProgramPickerScreen();
        host.Push(picker);
        return await picker.Result;
    }
}
