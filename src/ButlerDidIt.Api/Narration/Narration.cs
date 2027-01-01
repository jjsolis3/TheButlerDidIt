using System.Threading.Channels;
using ButlerDidIt.Ai;
using ButlerDidIt.Api.Data;
using ButlerDidIt.Api.Games;
using ButlerDidIt.Api.Media;
using ButlerDidIt.Api.Parties;

namespace ButlerDidIt.Api.Narration;

/// <summary>
/// The AI voice of a kind of game: an escape room's game master, or the butler of a parlor evening (#168). The engine
/// notes each moment worth a line; the narrator writes it, outside the party's lock, and hands it back as a command.
/// </summary>
public interface INarrator
{
    GameKind Kind { get; }

    /// <summary>Says something about the newest moment waiting in this party, if one is. Safe to call when none is.</summary>
    Task NarrateAsync(Guid partyId, CancellationToken ct);
}

/// <summary>
/// Parties with a moment waiting for a line, drained by <see cref="NarrationWorker"/>. Several lanes, so one party's slow
/// AI doesn't keep the others waiting; a party is always in the same one, so its moments are taken one at a time.
/// </summary>
public sealed class NarrationQueue
{
    public const int Lanes = 4;

    private readonly Channel<(Guid PartyId, GameKind Kind)>[] _lanes = Enumerable.Range(0, Lanes).Select(_ => Channel.CreateUnbounded<(Guid, GameKind)>()).ToArray();

    public void Enqueue(Party party) => _lanes[(uint)party.Id.GetHashCode() % Lanes].Writer.TryWrite((party.Id, party.Kind));
    public IAsyncEnumerable<(Guid PartyId, GameKind Kind)> ReadAllAsync(int lane, CancellationToken ct) => _lanes[lane].Reader.ReadAllAsync(ct);
}

/// <summary>
/// Notices, after every saved change, when a party has a new moment for its narrator. It runs after the commit, so the
/// narrator never reads a change that might still roll back, and it hears the ticker's changes (time's up) as well as
/// the players'.
/// </summary>
public sealed class NarrationTrigger(NarrationQueue queue) : IPartySavedHandler
{
    public void OnSaved(Party party, GameSession previous, GameSession next)
    {
        if (next.Moments > previous.Moments) queue.Enqueue(party);
    }
}

/// <summary>
/// Speaks for the parties in the background, so a slow AI never holds up a player's move. The queue lives in memory:
/// after a restart, waiting moments are simply stale.
/// </summary>
public sealed class NarrationWorker(NarrationQueue queue, IServiceScopeFactory scopes, ILogger<NarrationWorker> log) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(Enumerable.Range(0, NarrationQueue.Lanes).Select(lane => DrainAsync(lane, stoppingToken)));

    private async Task DrainAsync(int lane, CancellationToken ct)
    {
        await foreach (var (partyId, kind) in queue.ReadAllAsync(lane, ct))
        {
            try
            {
                using var scope = scopes.CreateScope();
                if (scope.ServiceProvider.GetServices<INarrator>().FirstOrDefault(n => n.Kind == kind) is { } narrator) await narrator.NarrateAsync(partyId, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The party may have been deleted meanwhile, or the AI is down: the game carries on without a line.
                log.LogWarning(ex, "The narrator couldn't speak for party {PartyId}", partyId);
            }
        }
    }
}

/// <summary>Records a narrator's line in its own voice.</summary>
public sealed class LineRecorder(MediaService media, ILogger<LineRecorder> log)
{
    /// <summary>How long a line waits for its recording before it's shown without one (and the TV's browser reads it).</summary>
    public static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(12);

    /// <summary>The recording's address, or null if it fails or takes longer than <see cref="MaxWait"/>.</summary>
    public async Task<string?> RecordAsync(Party party, string line, string voice, string purpose, CancellationToken ct)
    {
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
        wait.CancelAfter(MaxWait);
        try
        {
            return MediaStore.Url(await media.SpeechAsync(line, voice, new AiCallContext(party.HostUserId, party.Id, Purpose: purpose), wait.Token, party.Id));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            log.LogWarning("The narrator's voice for party {PartyId} took over {Seconds} s; showing the line without it", party.Id, MaxWait.TotalSeconds);
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Could not voice the narrator's line for party {PartyId}", party.Id);
            return null;
        }
    }
}
