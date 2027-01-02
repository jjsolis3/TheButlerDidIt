using System.Diagnostics;
using System.Text;
using System.Text.Json;
using ButlerDidIt.Game;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace ButlerDidIt.Ai;

/// <summary>
/// The single door every AI request goes through. It:
///   1. looks up which provider and model the role uses,
///   2. checks the host's budget before spending anything,
///   3. makes the call (streamed, so long answers don't hit HTTP timeouts),
///   4. records tokens used, cost and duration, even when the call fails,
///   5. turns vendor errors, timeouts and half-finished answers into a friendly <see cref="AiException"/>.
/// </summary>
public sealed class AiGateway(
    IAiSettingsSource settings,
    IChatClientFactory factory,
    IAiUsageSink usage,
    IAiBudget budget,
    TimeProvider clock,
    ILogger<AiGateway> log)
{
    /// <summary>
    /// How long to wait for an answer somebody at the party is waiting for. An AI service that hangs can otherwise hold
    /// a question for ten minutes or more. Twice this is still less than GameEngine.AnswerTimeout.
    /// </summary>
    public static readonly TimeSpan WhilePlayersWait = TimeSpan.FromSeconds(75);

    public async Task<bool> IsConfiguredAsync(AiRole role, CancellationToken ct = default) =>
        await settings.GetRoleAsync(role, ct) is not null;

    /// <summary>
    /// Asks the model and returns its reply as text. <paramref name="onText"/>, when given,
    /// is called with the reply so far each time more of it arrives, so a screen can show
    /// the answer being "typed". A failing callback never breaks the call.
    /// </summary>
    /// <param name="maxOutputTokens">Room for the answer itself; <see cref="BuildOptions"/> adds room to think.</param>
    /// <param name="timeout">Give up after this long. Without one, only the vendor's own limits apply.</param>
    public async Task<string> CompleteAsync(
        AiRole role,
        string systemPrompt,
        IEnumerable<ChatMessage> conversation,
        AiCallContext context,
        int maxOutputTokens = 1024,
        bool jsonOutput = false,
        CancellationToken ct = default,
        Func<string, Task>? onText = null,
        TimeSpan? timeout = null)
    {
        var config = await settings.GetRoleAsync(role, ct)
            ?? throw new AiUnavailableException($"No AI is set up for the {role} role yet. An admin can configure it under Admin → AI.");
        await budget.EnsureWithinBudgetAsync(context.HostUserId, ct);

        var client = factory.Create(config.Provider, config.Model, config.RefusalFallbackModel);
        var options = BuildOptions(config, maxOutputTokens, jsonOutput);
        List<ChatMessage> messages = [new(ChatRole.System, systemPrompt), .. conversation];

        // Two reasons to stop, in one token: the caller went away (ct), or this took too long.
        using var tooLong = new CancellationTokenSource(timeout ?? Timeout.InfiniteTimeSpan, clock);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(ct, tooLong.Token);
        var stopwatch = Stopwatch.StartNew();
        try
        {
            var response = onText is null
                ? await client.GetStreamingResponseAsync(messages, options, either.Token).ToChatResponseAsync(either.Token)
                : await StreamAsync(client, messages, options, onText, either.Token);
            // A safety refusal (stop_reason "refusal") comes back as a normal reply that stopped early.
            if (response.FinishReason == ChatFinishReason.ContentFilter)
            {
                await RecordAsync(config, context, response.Usage, stopwatch, success: false, error: "The model declined the request (refusal).", ct);
                throw new AiCallFailedException(
                    $"The AI ({config.Provider.Name}) declined this request. Try rewording it, or an admin can set a fallback model for the {role} role under Admin → AI.");
            }
            // Out of room mid-answer. It still counts as a success in the log, because its tokens were paid for.
            var cutOff = response.FinishReason == ChatFinishReason.Length;
            await RecordAsync(config, context, response.Usage, stopwatch, success: true,
                error: cutOff ? $"Cut off: it used all {options.MaxOutputTokens} tokens before finishing." : null, ct);

            var text = response.Text.Trim();
            if (cutOff)
            {
                // Half a JSON object is no use to anybody. An answer to a guest can end at its last whole sentence.
                text = jsonOutput ? "" : UpToLastSentence(text);
                if (text.Length == 0)
                    throw new AiCallFailedException("The AI ran out of room before it finished. Please try again; if it keeps happening, an admin can set a lower effort or another model under Admin → AI.");
            }
            if (text.Length == 0) throw new AiCallFailedException("The AI returned an empty answer. Please try again.");
            return text;
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            // Our own time limit, or the HTTP client's. Nobody asked us to stop, so to the caller it's an AI failure like
            // any other. (Passed on as a cancellation, it would look like the server shutting down and end a background worker.)
            log.LogWarning("AI call for role {Role} using {Provider}/{Model} timed out", role, config.Provider.Name, config.Model);
            await RecordAsync(config, context, null, stopwatch, success: false, error: "Timed out.", ct);
            throw new AiCallFailedException($"The AI ({config.Provider.Name}) took too long to answer. Please try again.", ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not AiException)
        {
            log.LogWarning(ex, "AI call failed for role {Role} using {Provider}/{Model}", role, config.Provider.Name, config.Model);
            await RecordAsync(config, context, null, stopwatch, success: false, error: ex.Message, ct);
            throw new AiCallFailedException($"The AI ({config.Provider.Name}) didn't respond properly. Please try again in a moment.", ex);
        }
    }

    /// <summary>Asks for JSON and parses it into <typeparamref name="T"/>, tolerating code fences and chatter around it.</summary>
    public async Task<T> CompleteJsonAsync<T>(
        AiRole role,
        string systemPrompt,
        IEnumerable<ChatMessage> conversation,
        AiCallContext context,
        int maxOutputTokens,
        CancellationToken ct = default,
        TimeSpan? timeout = null)
    {
        var text = await CompleteAsync(role, systemPrompt, conversation, context, maxOutputTokens, jsonOutput: true, ct, timeout: timeout);
        return JsonExtraction.Parse<T>(text);
    }

    /// <summary>Collects the streamed updates into one response, reporting the text so far after each piece.</summary>
    private async Task<ChatResponse> StreamAsync(IChatClient client, List<ChatMessage> messages, ChatOptions options, Func<string, Task> onText, CancellationToken ct)
    {
        List<ChatResponseUpdate> updates = [];
        var text = new StringBuilder();
        await foreach (var update in client.GetStreamingResponseAsync(messages, options, ct))
        {
            updates.Add(update);
            if (string.IsNullOrEmpty(update.Text)) continue;
            text.Append(update.Text);
            try
            {
                await onText(text.ToString());
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Showing progress is cosmetic: the full answer still arrives at the end.
                log.LogDebug(ex, "Progress callback failed");
            }
        }
        return updates.ToChatResponse();
    }

    /// <summary>"I was in the pantry. I heard a cra" → "I was in the pantry." Empty when not even one sentence was finished.</summary>
    private static string UpToLastSentence(string text)
    {
        var end = text.LastIndexOfAny(['.', '!', '?', '…']);
        while (end >= 0 && end + 1 < text.Length && text[end + 1] is '"' or '”' or '’' or '\'' or ')') end++;
        return text[..(end + 1)];
    }

    /// <summary>
    /// Current models think before they answer, and the thinking counts towards the same limit as the answer. With room
    /// for the answer alone, a model could spend it all on thinking and say nothing. So every call gets extra: as much
    /// again as the answer, within sensible bounds. It's a ceiling, not a cost: only tokens really used are charged.
    /// </summary>
    private static int WithRoomToThink(int answer) => answer + Math.Clamp(answer, 4_000, 16_000);

    /// <param name="maxOutputTokens">Room for the answer itself, without the model's thinking.</param>
    public static ChatOptions BuildOptions(AiRoleSettings config, int maxOutputTokens, bool jsonOutput)
    {
        var limit = WithRoomToThink(maxOutputTokens);
        var options = new ChatOptions
        {
            ModelId = config.Model,
            MaxOutputTokens = config.MaxOutputTokens is { } cap ? Math.Min(cap, limit) : limit,
        };

        // Current Claude models reject sampling settings like temperature, so only
        // send one when the admin set it and the provider accepts it.
        if (config.Temperature is { } t && config.Provider.Kind != AiProviderKind.Anthropic) options.Temperature = t;

        // Claude's effort (#63): the Anthropic client sends it as output_config.effort, with adaptive thinking.
        if (config.Provider.Kind == AiProviderKind.Anthropic && AiEffort.Parse(config.Effort) is { } effort)
            options.Reasoning = new ReasoningOptions { Effort = effort };

        // OpenAI-style APIs (OpenAI, Gemini, Ollama) have a "JSON mode" that forces valid
        // JSON. For Claude the prompt asks for JSON and JsonExtraction copes with the rest.
        if (jsonOutput && config.Provider.Kind is AiProviderKind.OpenAI or AiProviderKind.Gemini or AiProviderKind.Ollama)
            options.ResponseFormat = ChatResponseFormat.Json;

        return options;
    }

    private async Task RecordAsync(AiRoleSettings config, AiCallContext context, UsageDetails? details, Stopwatch stopwatch, bool success, string? error, CancellationToken ct)
    {
        try
        {
            await usage.RecordAsync(new AiUsageRecord(
                clock.GetUtcNow(), config.Role, config.Provider.Kind, config.Provider.Name, config.Model,
                details?.InputTokenCount ?? 0, details?.OutputTokenCount ?? 0, stopwatch.ElapsedMilliseconds,
                success, error is null ? null : error[..Math.Min(error.Length, 500)], context), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Usage logging must never break the game itself.
            log.LogError(ex, "Failed to record AI usage");
        }
    }
}

public static class JsonExtraction
{
    /// <summary>
    /// Models sometimes wrap JSON in ```json fences or add a sentence before it.
    /// Take the outermost {...} block and parse that.
    /// </summary>
    public static T Parse<T>(string text)
    {
        var json = JsonPart(text);
        try
        {
            return JsonSerializer.Deserialize<T>(json, GameJson.Options)
                ?? throw new AiCallFailedException("The AI returned empty JSON.");
        }
        catch (JsonException ex)
        {
            throw new AiCallFailedException($"The AI returned JSON that couldn't be read: {ex.Message}", ex);
        }
    }

    /// <summary>The outermost {...} block of the text, without parsing it.</summary>
    public static string JsonPart(string text)
    {
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        if (start < 0 || end <= start) throw new AiCallFailedException("The AI didn't return JSON.");
        return text[start..(end + 1)];
    }
}
