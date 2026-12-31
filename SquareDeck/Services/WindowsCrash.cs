using System.Diagnostics.Eventing.Reader;
using System.Text;

namespace SquareDeck.Services;

/// <summary>
/// What Windows itself wrote down about SquareDeck crashing. A crash inside Windows' own code (a bad read of memory in a
/// native library) ends the program on the spot: nothing in SquareDeck gets to run, so crash.log has nothing about it.
/// Windows' Application log does: which library it happened in, and often what SquareDeck was doing (from .NET).
/// </summary>
public static class WindowsCrash
{
    /// <summary>When the run before this one started, if it ended without closing properly (set at startup).</summary>
    public static DateTime? LastRunStarted { get; set; }

    private static string? _found;

    /// <summary>The newest records of SquareDeck crashing in the run that ended badly; "" when there are none.</summary>
    public static string Describe()
    {
        if (_found != null) return _found;
        if (LastRunStarted is not { } since) return _found = "";
        var text = new StringBuilder();
        try
        {
            string from = since.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.000Z", System.Globalization.CultureInfo.InvariantCulture);
            var query = new EventLogQuery("Application", PathType.LogName,
                $"*[System[Provider[@Name='Application Error' or @Name='.NET Runtime'] and TimeCreated[@SystemTime>='{from}']]]") { ReverseDirection = true };
            using var reader = new EventLogReader(query);
            int looked = 0, kept = 0;
            while (looked++ < 60 && kept < 2 && reader.ReadEvent() is { } record)
                using (record)
                {
                    var values = record.Properties.Select(p => p.Value?.ToString() ?? "").ToList();
                    string when = record.TimeCreated?.ToString("yyyy-MM-dd HH:mm:ss") ?? "";
                    if (record.ProviderName == "Application Error")
                    {
                        // Program, version, date, library, its version, its date, exception code, address.
                        if (values.Count < 8 || !values[0].StartsWith("SquareDeck.exe", StringComparison.OrdinalIgnoreCase)) continue;
                        text.AppendLine($"{when}  {values[3]} {values[4]}, exception {values[6]}, offset {values[7]}");
                    }
                    else
                    {
                        string message = string.Join("\n", values).Trim();
                        if (!message.Contains("SquareDeck.exe", StringComparison.OrdinalIgnoreCase)) continue;
                        if (message.Length > 2500) message = message[..2500] + "\n…";
                        text.AppendLine($"{when}  .NET").AppendLine(message);
                    }
                    kept++;
                }
        }
        catch (Exception) { } // the log can't be read: the report goes without it
        return _found = text.ToString().Trim();
    }
}
