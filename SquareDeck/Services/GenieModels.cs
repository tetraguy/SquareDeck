using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SquareDeck.Services;

/// <summary>
/// Who answers for the Genie: Google Gemini (the default, with the key built into this copy or your own), or Claude or
/// ChatGPT with a key of your own. Which model is used is read from each service's own list, since names change often.
/// </summary>
public static partial class GameGenie
{
    /// <param name="Maker">Whose servers the question goes to.</param>
    /// <param name="KeyPage">Where a key is made.</param>
    public sealed record Ai(string Id, string Name, string Maker, string Site, string KeyPage, string Hosts, string Cost);

    public static readonly Ai[] Ais =
    {
        new("gemini", "Gemini", "Google", "Google AI Studio", KeyPage, "google.com", "Google gives one out free with a Google account."),
        new("claude", "Claude", "Anthropic", "Claude Platform", "https://platform.claude.com/settings/keys", "claude.com,claude.ai,anthropic.com,google.com", "Anthropic charges for what you use, apart from any Claude subscription."),
        new("chatgpt", "ChatGPT", "OpenAI", "OpenAI Platform", "https://platform.openai.com/api-keys", "openai.com,chatgpt.com,google.com", "OpenAI charges for what you use, apart from any ChatGPT subscription."),
    };

    /// <summary>The one answering now: your choice, as long as it has a key; otherwise Gemini.</summary>
    public static Ai Current => Ais.FirstOrDefault(a => a.Id == _settings?.GenieAi && OwnKey(a.Id).Length > 0) ?? Ais[0];

    /// <summary>Your own key for one of them ("" when there's none).</summary>
    public static string OwnKey(string ai) => (ai switch
    {
        "claude" => _settings?.ClaudeApiKey,
        "chatgpt" => _settings?.OpenAiApiKey,
        _ => _settings?.GeminiApiKey == ApiKeys.Gemini ? "" : _settings?.GeminiApiKey
    } ?? "").Trim();

    /// <summary>Which of them a copied text looks like a key of, or null.</summary>
    public static Ai? KeyKind(string? text)
    {
        text = text?.Trim() ?? "";
        if (LooksLikeKey(text)) return Ais[0];
        if (text.Length is < 30 or > 300 || text.Any(char.IsWhiteSpace)) return null;
        if (text.StartsWith("sk-ant-", StringComparison.Ordinal)) return Ais[1];
        return text.StartsWith("sk-", StringComparison.Ordinal) ? Ais[2] : null;
    }

    /// <summary>Saves a key of your own and uses it from now on. "" removes it (Gemini goes back to the built-in one).</summary>
    public static void UseOwnKey(string ai, string key)
    {
        if (_settings == null) return;
        key = key.Trim();
        switch (ai)
        {
            case "claude": _settings.ClaudeApiKey = key; break;
            case "chatgpt": _settings.OpenAiApiKey = key; break;
            default: _settings.GeminiApiKey = key == ApiKeys.Gemini ? "" : key; break;
        }
        if (key.Length > 0) _settings.GenieAi = ai;
        else if (_settings.GenieAi == ai) _settings.GenieAi = "gemini";
        _settings.Save();
        _working = null;
        ModelFor.Clear();
    }

    private static readonly Dictionary<string, string> ModelFor = new(); // the model found for each, this session

    /// <summary>The newest small, quick model on the service's list (look-up answers don't need more), or a known one.</summary>
    private static async Task<string> SmallModelAsync(Ai ai, string key, CancellationToken ct)
    {
        if (ModelFor.TryGetValue(ai.Id, out var known)) return known;
        bool claude = ai.Id == "claude";
        string model = claude ? "claude-haiku-5-5" : "gpt-6-luna";
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, claude ? "https://api.anthropic.com/v1/models?limit=200" : "https://api.openai.com/v1/models");
            Sign(request, ai, key);
            using var response = await Http.SendAsync(request, ct);
            if (response.IsSuccessStatusCode && JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))?["data"] is JsonArray data)
            {
                var ids = data.OfType<JsonObject>().Select(m => Str(m["id"])).ToList();
                string? best = claude
                    ? ids.Where(i => i.StartsWith("claude-haiku-", StringComparison.Ordinal)).OrderByDescending(ClaudeVersion).FirstOrDefault()
                    : ids.Where(i => Regex.IsMatch(i, @"^gpt-\d+(\.\d+)?-(luna|mini)$"))
                        .OrderByDescending(i => double.Parse(Regex.Match(i, @"\d+(\.\d+)?").Value, CultureInfo.InvariantCulture)).FirstOrDefault();
                if (best != null) model = best;
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception) { }
        return ModelFor[ai.Id] = model;

        static int ClaudeVersion(string id)
        {
            var m = Regex.Match(id, @"^claude-haiku-(\d+)(?:-(\d{1,2})(?!\d))?");
            return m.Success ? int.Parse(m.Groups[1].Value) * 100 + (m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : 0) : 0;
        }
    }

    private static void Sign(HttpRequestMessage request, Ai ai, string key)
    {
        if (ai.Id == "claude")
        {
            request.Headers.TryAddWithoutValidation("x-api-key", key);
            request.Headers.TryAddWithoutValidation("anthropic-version", "2023-06-01");
        }
        else request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + key);
    }

    /// <summary>One request to Claude or ChatGPT, streamed so each part can be shown as it's written.</summary>
    private static async Task<string> GenerateElsewhereAsync(Ai ai, string prompt, CancellationToken ct, Action<string>? partial)
    {
        string key = OwnKey(ai.Id);
        bool claude = ai.Id == "claude";
        string model = await SmallModelAsync(ai, key, ct);
        for (int attempt = 0; ; attempt++)
        {
            var body = new JsonObject
            {
                ["model"] = model,
                ["stream"] = true,
                ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = prompt })
            };
            body[claude ? "max_tokens" : "max_completion_tokens"] = 16000;
            if (!claude) body["response_format"] = new JsonObject { ["type"] = "json_object" };
            // As little thinking as it takes; a model that doesn't know the setting is asked again without it.
            if (attempt == 0)
            {
                if (claude) body["output_config"] = new JsonObject { ["effort"] = "low" };
                else body["reasoning_effort"] = "low";
            }
            using var request = new HttpRequestMessage(HttpMethod.Post, claude ? "https://api.anthropic.com/v1/messages" : "https://api.openai.com/v1/chat/completions")
            { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
            Sign(request, ai, key);
            HttpResponseMessage response;
            try { response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) { throw new GenieException($"SquareDeck couldn't reach {ai.Maker} ({ex.Message}). Check the internet connection."); }
            using (response)
            {
                if (response.IsSuccessStatusCode)
                {
                    string text;
                    try { text = await ReadStreamAsync(response, partial ?? (_ => { }), ct, claude ? ClaudeText : ChatText); }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                    catch (Exception ex) { throw new GenieException($"The connection to {ai.Maker} dropped ({ex.Message}). Try again."); }
                    return text.Length > 0 ? text : throw new GenieException(ai.Name + " didn't send an answer. Try again.");
                }
                int code = (int)response.StatusCode;
                string json = await response.Content.ReadAsStringAsync(ct), message = ErrorMessage(json);
                if (code == 400 && attempt == 0 && (message.Contains("effort", StringComparison.OrdinalIgnoreCase) || message.Contains("output_config"))) continue;
                // OpenAI's own words for a refused key repeat part of it, so those aren't shown.
                throw code switch
                {
                    401 => new GenieException($"{ai.Maker} didn't accept your {ai.Name} API key.", keyProblem: true),
                    403 => new GenieException($"Your {ai.Name} API key isn't allowed to do this.", keyProblem: true),
                    402 => new GenieException($"Your {ai.Name} API account is out of credit.", keyProblem: true),
                    400 when message.Contains("credit", StringComparison.OrdinalIgnoreCase) => new GenieException($"Your {ai.Name} API account is out of credit.", keyProblem: true),
                    429 when json.Contains("insufficient_quota") => new GenieException($"Your {ai.Name} API account is out of credit.", keyProblem: true),
                    429 => new GenieException($"Your {ai.Name} API key has reached its limit for now. Try again in a minute.", keyProblem: true),
                    _ => new GenieException($"{ai.Name} answered with an error ({code}{(message.Length > 0 ? ": " + message : "")}).")
                };
            }
        }
    }

    private static string ClaudeText(string json)
    {
        try
        {
            var node = JsonNode.Parse(json);
            return Str(node?["type"]) == "content_block_delta" && Str(node?["delta"]?["type"]) == "text_delta" ? node?["delta"]?["text"]?.GetValue<string>() ?? "" : "";
        }
        catch (Exception) { return ""; }
    }

    private static string ChatText(string json)
    {
        try { return JsonNode.Parse(json)?["choices"] is JsonArray { Count: > 0 } c ? c[0]?["delta"]?["content"]?.GetValue<string>() ?? "" : ""; }
        catch (Exception) { return ""; }
    }
}
