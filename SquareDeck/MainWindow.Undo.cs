using System.Reflection;
using System.Text.Json;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// Undo after a big change (a new theme, a section put back to its defaults): for a minute, Settings shows "Undo …" at
/// the top of every section, and a notice says so.
/// </summary>
public partial class MainWindow
{
    public sealed record PendingUndo(string What, Action Undo, DateTime Until);

    private PendingUndo? _undo;

    /// <summary>The change that can still be undone (null when there's none, or it's too late).</summary>
    public PendingUndo? Undoable => _undo != null && DateTime.Now < _undo.Until ? _undo : null;

    public void OfferUndo(string what, Action undo)
    {
        _undo = new PendingUndo(what, undo, DateTime.Now.AddMinutes(1));
        ShowToast("UNDO", what, "Changed your mind? Undo it from the top of Settings within a minute.", "", "info", remember: false);
    }

    public void RunUndo()
    {
        if (Undoable is not { } u) return;
        _undo = null;
        try { u.Undo(); }
        catch (Exception ex) { CrashLog.Write("Undo", ex); }
        ShowToast("UNDO", "Undone", u.What, "", "info", remember: false);
    }



}
