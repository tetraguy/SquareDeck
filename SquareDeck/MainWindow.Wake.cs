using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Threading;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// Waking from sleep. For some seconds the controller, Wi-Fi, Bluetooth, sound and SD card are still starting, so
/// SquareDeck puts off what it looks at every few seconds, and the time asleep doesn't count as idle time (the screen
/// saver used to start on waking and take the first press). For the first minute anything that holds the window up is
/// written to wake.log, with how long it took.
/// </summary>
public partial class MainWindow
{
    private DateTime _lastBeat = DateTime.UtcNow, _wokeAt = DateTime.MinValue;
    private bool _displayWasOff;

    /// <summary>
    /// Called by the timers before anything else: a long gap since the last call means the device was asleep. (Handhelds
    /// with Modern Standby aren't always told that they slept.)
    /// </summary>
    private void NoticeWake()
    {
        var now = DateTime.UtcNow;
        var gap = now - _lastBeat;
        _lastBeat = now;
        if (gap <= TimeSpan.FromSeconds(25)) return;
        // Starting up with the device still busy can take that long by itself. Nobody slept then.
        try
        {
            using var me = System.Diagnostics.Process.GetCurrentProcess();
            if (_boot != null || !IsLoaded || DateTime.Now - me.StartTime < TimeSpan.FromSeconds(90)) return;
        }
        catch (Exception) { }
        OnWoke();
    }

    private bool WokeWithin(double seconds)
    {
        NoticeWake();
        double since = (DateTime.UtcNow - _wokeAt).TotalSeconds;
        return since >= 0 && since < seconds;
    }

    private void OnWoke()
    {
        var now = DateTime.UtcNow;
        _lastBeat = now;
        _lastInput = now;
        DrawAfterWake("woke");
        if ((now - _wokeAt).TotalSeconds is >= 0 and < 5) return; // told twice
        _wokeAt = now;
        StopScreensaver(); // it was on before the sleep: straight back to where you were
        WatchAfterWake();
    }

    // ---------------------------------------------------------------- what held the window up

    private bool _wakeWatching;
    private readonly Stack<(DispatcherOperation Op, long At)> _wakeRunning = new();

    private void WatchAfterWake()
    {
        if (_wakeWatching) return;
        _wakeWatching = true;
        var hooks = Dispatcher.Hooks;
        var woke = _wokeAt;
        var lines = new List<string>();
        DispatcherHookEventHandler started = (_, e) => _wakeRunning.Push((e.Operation, Environment.TickCount64));
        DispatcherHookEventHandler completed = (_, e) =>
        {
            while (_wakeRunning.Count > 0)
            {
                var (op, at) = _wakeRunning.Pop();
                if (op != e.Operation) continue; // one that was stopped halfway
                long took = Environment.TickCount64 - at;
                if (took >= 250 && lines.Count < 40)
                    lines.Add($"  {(DateTime.UtcNow - woke).TotalSeconds,5:0.0} s after waking: {took} ms in {WhatRan(op)}");
                return;
            }
        };
        hooks.OperationStarted += started;
        hooks.OperationCompleted += completed;
        var end = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
        end.Tick += (_, _) =>
        {
            end.Stop();
            hooks.OperationStarted -= started;
            hooks.OperationCompleted -= completed;
            _wakeRunning.Clear();
            _wakeWatching = false;
            string text = $"{woke.ToLocalTime():yyyy-MM-dd HH:mm:ss}  Woke (SquareDeck {Updater.Current})\r\n" +
                          (lines.Count == 0 ? "  Nothing held the window up\r\n" : string.Join("\r\n", lines) + "\r\n");
            _ = Task.Run(() =>
            {
                try
                {
                    string path = Path.Combine(Settings.DataDir, "wake.log");
                    if (File.Exists(path) && new FileInfo(path).Length > 100_000) File.Delete(path);
                    File.AppendAllText(path, text);
                }
                catch (Exception) { }
            });
        };
        end.Start();
    }

    /// <summary>The name of what an operation ran, as far as WPF lets it be seen.</summary>
    private static string WhatRan(DispatcherOperation op)
    {
        try
        {
            const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            var method = typeof(DispatcherOperation).GetField("_method", Any)?.GetValue(op) as Delegate;
            var args = typeof(DispatcherOperation).GetField("_args", Any)?.GetValue(op);
            if (method?.Target is DispatcherTimer timer)
            {
                var tick = typeof(DispatcherTimer).GetField("Tick", Any)?.GetValue(timer) as Delegate;
                return $"timer ({timer.Interval.TotalSeconds:0.##} s) {tick?.Method.DeclaringType?.Name}.{tick?.Method.Name}";
            }
            if (args is Delegate { Target: { } state }) return $"{op.Priority} {state.GetType()}"; // the rest of an async method
            return $"{op.Priority} {method?.Method.DeclaringType?.Name}.{method?.Method.Name}";
        }
        catch (Exception) { return op.Priority.ToString(); }
    }
}
