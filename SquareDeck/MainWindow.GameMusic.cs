using System;
using System.Linq;
using System.Threading.Tasks;
using SquareDeck.Services;

namespace SquareDeck;

/// <summary>
/// Music of a game's own (its profile, Sound): Spotify plays it as the game starts, and stops when the game closes or is
/// suspended. Music you started yourself is never stopped: only what the game's profile put on.
/// </summary>
public partial class MainWindow
{
    private string? _musicGame;      // the running game already looked at
    private string? _musicPlaying;   // what was put on for it, while it's believed to play
    private int _musicTurn;
    private SpotifyClient? _gameSpotify;

    /// <summary>Called every second or two with the running game (null: none, closed or suspended).</summary>
    private void UpdateGameMusic(Game? running)
    {
        string? key = running?.Actual.IsSuspended == true ? null : running?.Actual.Key;
        if (key == _musicGame) return;
        _musicGame = key;
        int turn = ++_musicTurn;
        var profile = key == null ? null : Library.Find(key)?.Profile;
        if (profile?.SpotifyUri is { Length: > 0 } uri) _ = StartGameMusicAsync(uri, profile.SpotifyShuffle, turn);
        else if (_musicPlaying != null) _ = StopGameMusicAsync();
    }

    private async Task StartGameMusicAsync(string uri, bool shuffle, int turn)
    {
        try
        {
            var client = _gameSpotify ??= new SpotifyClient(Settings);
            if (!client.IsSignedIn || client.NeedsNewSignIn || Net.Offline) return;
            await Task.Delay(1500); // the game's first seconds are the busiest
            if (turn != _musicTurn) return;
            bool here = false;
            if (Settings.SpotifyInLauncher && await SpotifyPlayer.EnsureStartedAsync(this, Settings) is string device)
            {
                here = true;
                try { await client.TransferAsync(device, default, play: false); } catch (Exception) { }
                await Task.Delay(500); // Spotify takes a moment to switch devices
            }
            if (turn != _musicTurn) return;
            try { await client.ShuffleAsync(shuffle, default); } catch (Exception) { }
            string? problem;
            if (uri == "squaredeck:liked")
            {
                var songs = await client.LikedTracksAsync(default);
                problem = songs.Count == 0 ? "Liked Songs is empty" : await client.PlayTracksAsync((shuffle ? songs.OrderBy(_ => Random.Shared.Next()) : songs.AsEnumerable()).Select(s => s.Uri), default);
            }
            else problem = uri.Contains(":track:") ? await client.PlayTracksAsync(new[] { uri }, default) : await client.PlayContextAsync(uri, default);
            if (problem == null)
            {
                _musicPlaying = uri;
                if (turn != _musicTurn) await StopGameMusicAsync(); // the game closed while it was starting
            }
            else if (problem is "premium" or "signin" || here)
                ShowToast("SPOTIFY", "The game's music couldn't start", problem switch { "premium" => "Spotify only allows this with Premium.", "signin" => "Sign in to Spotify again on the Spotify page.", "nodevice" => "Spotify isn't ready yet.", _ => problem }, "", "info", remember: false);
        }
        catch (Exception) { }
    }

    private async Task StopGameMusicAsync()
    {
        _musicPlaying = null;
        try { if (_gameSpotify is { } client) await client.PauseAsync(default); }
        catch (Exception) { }
    }
}
