using ButlerDidIt.Ai;
using ButlerDidIt.Ai.Media;
using ButlerDidIt.Ai.Prompts;
using ButlerDidIt.Api.Data;
using ButlerDidIt.Api.Narration;
using ButlerDidIt.Api.Parties;
using ButlerDidIt.Api.Scale;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Parlor.Engine;
using Microsoft.Extensions.AI;

namespace ButlerDidIt.Api.Parlor;

/// <summary>
/// The AI host of a parlor evening (#168): the butler. It opens each round, reads out the results and says good night. A
/// round never waits for it: it writes its line while the game goes on, and the engine drops one that comes too late.
/// </summary>
public sealed class ParlorButler(PartyRuntime runtime, ParlorService parlor, AiGateway ai, MediaGateway media, LineRecorder recorder, ClusterLock cluster, ILogger<ParlorButler> log) : INarrator
{
    public GameKind Kind => GameKind.Parlor;

    /// <summary>What the butler can do on this server: speak at all (the Actor), and with a voice of its own (the Voice).</summary>
    public static async Task<AiHost> AvailableAsync(AiGateway ai, MediaGateway media, CancellationToken ct)
    {
        var on = await ai.IsConfiguredAsync(AiRole.Actor, ct);
        return new() { On = on, Voice = on && await media.VoicesConfiguredAsync(ct) };
    }

    /// <summary>The party's host lets the butler host, or sends it away.</summary>
    public async Task UseAsync(Guid partyId, bool on, CancellationToken ct)
    {
        var can = on ? await AvailableAsync(ai, media, ct) : new();
        if (on && !can.On) throw new GameRuleException("There's no AI set up on this site for the butler to speak with.");
        await parlor.ExecuteAsync(partyId, now => new UseAiHost(now, on, can.Voice), ct);
    }

    public async Task NarrateAsync(Guid partyId, CancellationToken ct)
    {
        // With several servers, only one speaks for a party at a time.
        await using var turn = await cluster.TryAcquireAsync($"narration:{partyId}", ct);
        if (turn is null) return;

        // Again after each line: a quick round may have ended while it was being written.
        for (var i = 0; i < 5; i++)
        {
            var (party, session) = await runtime.LoadAsync(partyId, ct);
            if (session is not ParlorSession { State: var state }) return;
            var now = runtime.Now;
            var cue = state.Cues.LastOrDefault(c => c is { Text: null, Skipped: false });
            if (cue is null) return;
            await parlor.ExecuteAsync(partyId, t => new SkipCues(t, cue.Id), ct);
            if (now - cue.At > EveningHost.TooLate || !EveningHost.Fits(state, cue) || await LineAsync(party, state, cue, (ParlorStageView)session.StageView(now), ct) is not { } line)
            {
                await parlor.ExecuteAsync(partyId, t => new SkipCues(t, cue.Id + 1), ct);
                continue;
            }
            // The words wait for the voice, so they arrive together (#132).
            var audio = state.AiHost.Voice ? await recorder.RecordAsync(party, line, VoiceCasting.For("parlor-butler", EveningHost.Voice), "parlor-host-voice", ct) : null;
            await parlor.ExecuteAsync(partyId, t => new SayLine(t, cue.Id, line, audio), ct);
        }
    }

    /// <summary>What it says, or null when the AI fails or says something that isn't fit for this party. Then it says nothing, and nobody misses it.</summary>
    private async Task<string?> LineAsync(Party party, ParlorState state, HostCue cue, ParlorStageView tv, CancellationToken ct)
    {
        try
        {
            var system = ParlorPrompts.HostLine(cue, tv, state.Cues.Where(c => c.Text is not null).Select(c => c.Text!));
            var text = await ai.CompleteAsync(AiRole.Actor, system, [new ChatMessage(ChatRole.User, "Say your line.")], new AiCallContext(party.HostUserId, party.Id, Purpose: "parlor-host"), 150, ct: ct, timeout: AiGateway.WhilePlayersWait);
            return EveningHost.Tidy(text) is var line && EveningHost.Suits(line, state.Rating) ? line : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "The butler's line for party {PartyId} failed", party.Id);
            return null;
        }
    }
}
