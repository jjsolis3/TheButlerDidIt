using ButlerDidIt.Ai;
using ButlerDidIt.Ai.Media;
using ButlerDidIt.Ai.Prompts;
using ButlerDidIt.Api.Data;
using ButlerDidIt.Api.Narration;
using ButlerDidIt.Api.Parties;
using ButlerDidIt.Api.Scale;
using ButlerDidIt.Escape.Engine;
using ButlerDidIt.Escape.Rooms;
using Microsoft.Extensions.AI;

namespace ButlerDidIt.Api.Escape;

/// <summary>
/// The escape room's AI game master. Like the mystery's AI actions, the engine reserves what's
/// needed first (the hint is paid for at once), the AI is called outside the party's lock so the
/// room never freezes, and the result comes back as a command the engine checks.
/// </summary>
public sealed class EscapeGameMaster(EscapeService escape, AiGateway ai, LineRecorder recorder, ClusterLock cluster, ILogger<EscapeGameMaster> log) : INarrator
{
    public GameKind Kind => GameKind.EscapeRoom;

    /// <summary>A moment older than this isn't worth narrating any more: the group has moved on.</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(60);

    /// <summary>
    /// A hint for <paramref name="puzzleId"/>. Without AI hints it's simply the room's next written hint.
    /// With them, the AI writes one for where the group is stuck; if it fails, or its hint gives the
    /// answer away, the written hint is shown instead. Either way the time is spent once.
    /// </summary>
    public async Task RequestHintAsync(Guid partyId, Guid? seatId, string puzzleId, CancellationToken ct = default)
    {
        var id = Guid.NewGuid();
        var (party, session) = await escape.RunAsync(partyId, (s, now) =>
            s.State.Ai.Hints ? new BeginEscapeHint(now, id, seatId, puzzleId) : new RequestEscapeHint(now, seatId, puzzleId), ct);
        if (session.State.AiHints.FirstOrDefault(h => h.Id == id) is not { } hint) return; // a written hint, or the hint ended the game

        try
        {
            var system = EscapePrompts.Hint(session.Room, session.State, puzzleId, hint.Index, escape.Now);
            var puzzle = EscapeEngine.RoomFor(session.State, session.Room).FindPuzzle(puzzleId)!;
            var context = new AiCallContext(party.HostUserId, partyId, Purpose: "escape-hint");

            var text = await ai.CompleteAsync(AiRole.Inspector, system, [new ChatMessage(ChatRole.User, "We're stuck. A hint, please.")], context, 200, ct: ct, timeout: AiGateway.WhilePlayersWait);
            if (EscapeHintGuard.Rejects(text, puzzle))
            {
                // The model gave too much away. Ask once more; the engine checks again and falls back if it still does.
                text = await ai.CompleteAsync(AiRole.Inspector, system,
                    [new ChatMessage(ChatRole.User, "We're stuck. Give us a nudge that contains no numbers, codes or answers at all.")], context, 200, ct: ct, timeout: AiGateway.WhilePlayersWait);
            }
            await escape.ExecuteAsync(partyId, (_, now) => new CompleteEscapeHint(now, id, text), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The written hint shows instead, so the group still gets what it paid for.
            log.LogWarning(ex, "The AI hint for party {PartyId} failed; showing the written hint", partyId);
            await escape.ExecuteAsync(partyId, (_, now) => new CancelEscapeHint(now, id), CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            await escape.ExecuteAsync(partyId, (_, now) => new CancelEscapeHint(now, id), CancellationToken.None);
            throw;
        }
    }

    /// <summary>
    /// Gives the newest moment waiting in this party its line (and recording), and passes over the
    /// ones before it. Repeats until nothing is waiting, since the group may do more while it speaks.
    /// Narration is a bonus: if the AI fails, the moment is passed over and the ticker still says what happened.
    /// </summary>
    public async Task NarrateAsync(Guid partyId, CancellationToken ct)
    {
        // With several servers, only one speaks for a party at a time.
        await using var turn = await cluster.TryAcquireAsync($"narration:{partyId}", ct);
        if (turn is null) return;

        for (var round = 0; round < 5; round++)
        {
            var (party, session) = await escape.LoadAsync(partyId, ct);
            var now = escape.Now;
            if (!session.State.Ai.GameMaster) return;
            var cue = session.State.Cues.LastOrDefault(c => c.Text is null && !c.Skipped);
            if (cue is null || now - cue.At > StaleAfter) return;

            await escape.ExecuteAsync(partyId, (_, t) => new SkipCues(t, cue.Id), ct);
            string text;
            try
            {
                text = await ai.CompleteAsync(AiRole.Actor, EscapePrompts.Narration(session.Room, session.State, cue, now),
                    [new ChatMessage(ChatRole.User, "Say your line.")], new AiCallContext(party.HostUserId, partyId, Purpose: "escape-narration"), 150, ct: ct, timeout: AiGateway.WhilePlayersWait);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogWarning(ex, "The game master's line for party {PartyId} failed", partyId);
                await escape.ExecuteAsync(partyId, (_, t) => new SkipCues(t, cue.Id + 1), ct);
                continue;
            }
            // With a voice, the line waits for its recording, so the TV shows the words as it starts saying them
            // (#132): shown first, the group read it aloud before the voice caught up, seconds later.
            var voice = VoiceCasting.For($"game-master:{session.Room.Id}", session.Room.Host.Voice);
            var audio = session.State.Ai.Voice ? await recorder.RecordAsync(party, EscapeEngine.CutLine(text), voice, "escape-voice", ct) : null;
            await escape.ExecuteAsync(partyId, (_, t) => new SetCueNarration(t, cue.Id, text, audio), ct);
        }
    }
}
