using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace ButlerDidIt.Api.Data;

/// <summary>A host account. Guests never need one; they join with a party code.</summary>
public sealed class AppUser : IdentityUser
{
    [MaxLength(60)]
    public string DisplayName { get; set; } = "";

    public bool IsAdmin { get; set; }

    /// <summary>The host's usual party settings as jsonb (see Endpoints.HostPreferences), or null for the defaults.</summary>
    public string? Preferences { get; set; }

    /// <summary>
    /// When the account was made. Accounts from before it was recorded were given the date of their first grant or
    /// party, the earliest sign of them there is; null when there was none.
    /// </summary>
    public DateTimeOffset? CreatedAt { get; set; }

    /// <summary>
    /// The host's customer at the payment provider (Stripe's <c>cus_…</c>), made at their first checkout (#101).
    /// Every payment and subscription of theirs hangs off it, which is how a webhook finds the host.
    /// </summary>
    [MaxLength(255)]
    public string? BillingCustomerId { get; set; }

    /// <summary>
    /// When the host agreed to the terms and privacy policy (#103): at sign-up, where the form says that creating an
    /// account means agreeing. Null for accounts made before it was recorded.
    /// </summary>
    public DateTimeOffset? TermsAcceptedAt { get; set; }
}

/// <summary>
/// Settings the admin changes on the admin hub (#102) rather than in the server's environment, so a change needs no
/// redeploy and reaches every server at once. There is one row (Id 1), and it may not exist yet: each setting is null
/// until the admin sets it, and null means "as the server's configuration says".
/// </summary>
public sealed class SiteSettingsEntity
{
    public const int SingleId = 1;

    public int Id { get; set; } = SingleId;

    /// <summary>Whether anyone may sign up (true) or only people with an invite (false). Overrides Auth:AllowRegistration.</summary>
    public bool? AllowRegistration { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// A one-time link the admin sends so someone can create a host account while sign-ups are
/// closed. Like a seat token, only a hash of the token is kept, so a copy of the database
/// can't be used to sign up.
/// </summary>
public sealed class InviteEntity
{
    public Guid Id { get; set; }

    [MaxLength(64)]
    public required string TokenHash { get; set; }

    /// <summary>When set, only this email address can use the invite.</summary>
    [MaxLength(256)]
    public string? Email { get; set; }

    /// <summary>Who it's for, so the admin's list makes sense ("Ana, my sister").</summary>
    [MaxLength(80)]
    public string? Note { get; set; }

    [MaxLength(450)]
    public required string CreatedByUserId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>Set in the same transaction that creates the account, so an invite makes exactly one.</summary>
    [MaxLength(450)]
    public string? UsedByUserId { get; set; }

    public DateTimeOffset? UsedAt { get; set; }

    /// <summary>The account gets free access for good, instead of the free trial (#100).</summary>
    public bool FreeAccess { get; set; }

    /// <summary>Which games the account gets, free for good (#189) or on its free trial (#194). What it pays for later is its own.</summary>
    public GameAccess Games { get; set; } = GameAccess.All;
}

/// <summary>Which games a grant covers. A host may start a game when any grant in effect covers it.</summary>
[Flags]
public enum GameAccess
{
    None = 0,
    Mysteries = 1,
    EscapeRooms = 2,
    Parlor = 4,
    All = Mysteries | EscapeRooms | Parlor,
}

public enum GrantKind
{
    /// <summary>A new host's free trial of every game (Plans:TrialDays).</summary>
    Trial,

    /// <summary>Free access the admin gave, or an invite carried. Usually for good.</summary>
    Comp,

    /// <summary>A one-off party pass: one game for a few days (bought through Stripe, #101).</summary>
    Pass,

    /// <summary>A paid plan, kept up to date by the payment provider (#101).</summary>
    Subscription,
}

/// <summary>A paid grant's state at the payment provider, as the host's pages tell it (#101).</summary>
public enum PaidStatus
{
    /// <summary>Paid up, and renews at <see cref="AccessGrantEntity.RenewsAt"/>.</summary>
    Active,

    /// <summary>A subscription in its free days (bought during the site's free trial): the first payment is at <see cref="AccessGrantEntity.RenewsAt"/>.</summary>
    Trialing,

    /// <summary>Cancelled, but paid until <see cref="AccessGrantEntity.EndsAt"/>.</summary>
    Ending,

    /// <summary>A renewal payment failed. The provider retries the card; access lasts the grace days meanwhile.</summary>
    PastDue,

    /// <summary>Over: cancelled, never paid, or given up on after failed payments.</summary>
    Ended,

    /// <summary>A party pass whose payment was refunded in full (#147): it ended then, not at its usual time.</summary>
    Refunded,
}

/// <summary>
/// Access to start games (#100). A host's access is every grant in effect now put together, so a
/// trial, a party pass and a subscription can overlap without special cases (see Plans/Access.cs).
/// Grants are never edited into something else: they end, or are revoked, and new ones are added.
/// The one exception is a subscription's grant, which mirrors the subscription at the payment provider
/// (#101): its games, dates and status follow every renewal, plan change and cancellation there.
/// </summary>
public sealed class AccessGrantEntity
{
    public Guid Id { get; set; }

    [MaxLength(450)]
    public required string UserId { get; set; }

    public GameAccess Games { get; set; }
    public GrantKind Kind { get; set; }
    public DateTimeOffset StartsAt { get; set; }

    /// <summary>When it stops counting; null for good.</summary>
    public DateTimeOffset? EndsAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    /// <summary>Why it exists, for the admin ("Given by the admin", "From an invite").</summary>
    [MaxLength(200)]
    public string? Note { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// A paid grant's id at the payment provider (#101): the subscription (<c>sub_…</c>), or the checkout a party pass
    /// was bought with (<c>cs_…</c>). Unique, so the same payment can never make two grants, however often it's reported.
    /// </summary>
    [MaxLength(255)]
    public string? ExternalId { get; set; }

    /// <summary>A paid grant's state at the provider; null for grants nobody paid for (trials, free access).</summary>
    public PaidStatus? Status { get; set; }

    /// <summary>When a subscription renews next; null when it won't (cancelled, payment failed, or a pass).</summary>
    public DateTimeOffset? RenewsAt { get; set; }

    /// <summary>
    /// When the time being paid for began (#147): a pass's payment, or the start of a subscription's current period
    /// (its first payment or its last renewal). Refunds count from here, and so do the games the admin sees started
    /// with it. Null for grants nobody paid for, and for a subscription still in its free days.
    /// </summary>
    public DateTimeOffset? PeriodStart { get; set; }
}

/// <summary>
/// A game a host started (#147): a mystery's evening begun, or an escape room's clock started. The refund policy gives
/// a payment back only if no game was started with it, and the admin checks that here. It's kept apart from the party
/// because a host can delete an unfinished party, and the start still counts. Goes with the host's account.
/// </summary>
public sealed class GameStartEntity
{
    public Guid Id { get; set; }

    [MaxLength(450)]
    public required string HostUserId { get; set; }

    public GameKind Kind { get; set; }

    /// <summary>Not a foreign key: the record stays when the party is deleted.</summary>
    public Guid PartyId { get; set; }

    public DateTimeOffset At { get; set; }
}

/// <summary>
/// A webhook event from the payment provider that was handled (#101). Stripe sends an event again until it hears back,
/// and now and then twice anyway, so the ids are kept and a repeat is answered without doing anything. They also tell
/// the admin when the last one arrived, the first thing to check when payments don't seem to reach the site.
/// </summary>
public sealed class BillingEventEntity
{
    /// <summary>The provider's event id (Stripe's <c>evt_…</c>).</summary>
    [Key, MaxLength(255)]
    public required string Id { get; set; }

    [MaxLength(100)]
    public required string Type { get; set; }

    [MaxLength(255)]
    public string? CustomerId { get; set; }

    public DateTimeOffset ReceivedAt { get; set; }
}

/// <summary>
/// Something the admin should look at (#103), raised by <c>AlertWorker</c>: AI spending or failed payments that jumped.
/// Emailed to the admin and shown on the admin hub's overview; kept 90 days.
/// </summary>
public sealed class AlertEntity
{
    public Guid Id { get; set; }

    /// <summary>What kind of jump, e.g. "ai-spend": one of a kind a day at most.</summary>
    [MaxLength(40)]
    public required string Kind { get; set; }

    [MaxLength(500)]
    public required string Message { get; set; }

    public DateTimeOffset RaisedAt { get; set; }
}

public sealed class ThemeEntity
{
    [Key, MaxLength(80)]
    public required string Slug { get; set; }

    [MaxLength(120)]
    public required string Name { get; set; }

    /// <summary>The full theme.json, stored as Postgres jsonb.</summary>
    public required string Document { get; set; }

    public int SortOrder { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public enum ScenarioSource
{
    Handwritten,
    AiGenerated,

    /// <summary>A host's own copy, made with "Duplicate & edit". Editable, and never touched by the content seeder.</summary>
    Custom,
}

public sealed class ScenarioEntity
{
    [Key, MaxLength(120)]
    public required string Id { get; set; }

    [MaxLength(80)]
    public required string ThemeSlug { get; set; }

    [MaxLength(200)]
    public required string Title { get; set; }

    public int MinPlayers { get; set; }
    public int MaxPlayers { get; set; }
    public ButlerDidIt.Game.Scenarios.ContentRating ContentRating { get; set; }
    public ScenarioSource Source { get; set; }

    /// <summary>For AI-generated mysteries: the host who generated it. Only they (and admins) can play it.</summary>
    [MaxLength(450)]
    public string? OwnerUserId { get; set; }

    /// <summary>The complete scenario (including the solution) as jsonb. Never sent to browsers as-is.</summary>
    public required string Document { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>
    /// Set when a host deletes a mystery that finished parties have already played:
    /// it disappears from every list, but those parties' recaps still work.
    /// </summary>
    public DateTimeOffset? ArchivedAt { get; set; }

    /// <summary>For a version of a hand-written story (same place, different killer): the original's id.</summary>
    [MaxLength(120)]
    public string? VariantOf { get; set; }

    /// <summary>
    /// The admin shared it with every host: it's on everyone's shelf and anyone can host it, like a hand-written
    /// mystery. Only the admin can edit it. This is how an improved copy of a built-in mystery reaches everyone.
    /// </summary>
    public bool Shared { get; set; }
}

/// <summary>
/// A built-in escape room or hand-written mystery the admin took off the shelf, usually because an improved,
/// shared copy takes its place. Nothing is deleted: parties, recaps and leaderboards that use it keep working.
/// A table rather than a flag, because built-in rooms aren't database rows and the mystery seeder rewrites its rows.
/// </summary>
public sealed class HiddenContentEntity
{
    public GameKind Kind { get; set; }

    [MaxLength(120)]
    public required string ContentId { get; set; }

    public DateTimeOffset HiddenAt { get; set; }
}

public enum PartyMode
{
    /// <summary>A TV or laptop shows the stage; guests use their phones. The classic dinner party.</summary>
    SharedScreen,

    /// <summary>Guests are on a video call. The host screen-shares the stage; everyone uses their own device.</summary>
    Remote,

    /// <summary>One device is passed around the table.</summary>
    PassAndPlay,
}

/// <summary>Which game a party plays. Each kind has its own rules engine and screens (see Games/GameModules.cs).</summary>
public enum GameKind
{
    /// <summary>A murder mystery: the original game.</summary>
    Mystery,

    /// <summary>An escape room (#67).</summary>
    EscapeRoom,

    /// <summary>An evening of parlor games (#156): quick games for the whole room, each round one of them.</summary>
    Parlor,
}

public enum PartyStatus
{
    Lobby,
    InProgress,
    Finished,
}

public sealed class Party
{
    public Guid Id { get; set; }

    [MaxLength(8)]
    public required string Code { get; set; }

    [MaxLength(450)]
    public required string HostUserId { get; set; }

    /// <summary>The game this party plays. Every party before escape rooms is a mystery, which is also the default.</summary>
    public GameKind Kind { get; set; } = GameKind.Mystery;

    /// <summary>What the party plays: a mystery's scenario id (later, an escape room's id).</summary>
    [MaxLength(120)]
    public required string ScenarioId { get; set; }

    public PartyMode Mode { get; set; }
    public ButlerDidIt.Game.Scenarios.ContentRating ContentLevel { get; set; }
    public PartyStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ScheduledFor { get; set; }

    /// <summary>Last time the game state changed. The retention job uses it to find abandoned and old parties.</summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>
    /// When the retention job removed this finished party's seats, notes and selfies.
    /// The party row itself is kept so its recap page keeps working.
    /// </summary>
    public DateTimeOffset? PrunedAt { get; set; }

    /// <summary>
    /// When the host removed this finished party from their list. The row is kept, so the
    /// recap link keeps working and "Surprise me" still knows which versions were played.
    /// (Unfinished parties are deleted outright instead.)
    /// </summary>
    public DateTimeOffset? HiddenAt { get; set; }

    /// <summary>
    /// "Surprise me": the version is picked when the host presses "Begin the evening", once
    /// everyone has a character, so the killer can be one of tonight's guests. Until then
    /// ScenarioId is the original story (versions share everything guests see in the lobby).
    /// </summary>
    public bool DealAtStart { get; set; }

    /// <summary>If no version's killer is a guest, the AI may write one (the host agreed when creating the party).</summary>
    public bool TailorWithAi { get; set; }

    /// <summary>
    /// Set when the host shares the after-party recap: the random part of its link.
    /// Null means not shared. Stopping sharing clears it, so the old link dies.
    /// </summary>
    [MaxLength(32)]
    public string? RecapSlug { get; set; }

    /// <summary>The engine's GameState as jsonb, rewritten after every command.</summary>
    public required string State { get; set; }

    /// <summary>When the background ticker should next wake this party (midway clue drops). Indexed.</summary>
    public DateTimeOffset? NextDueAt { get; set; }

    /// <summary>
    /// Optimistic concurrency token. Npgsql maps a uint [Timestamp] property to
    /// Postgres' built-in xmin system column, which changes on every update. If two
    /// requests load the same row and both try to save, the second one fails
    /// instead of silently overwriting the first.
    /// </summary>
    [Timestamp]
    public uint Version { get; set; }

    /// <summary>
    /// Whether people can watch the TV on their own devices (#112). On by default, since anyone with the code can
    /// already join the lobby; the host can switch it off, which also sends everyone watching away.
    /// </summary>
    public bool AllowSpectators { get; set; } = true;

    /// <summary>
    /// Whether guests can add a costume selfie (#150). A Family party's guests may be children, and a child's photo
    /// needs a parent's OK (COPPA), so there they start off, and the host switching them on says they have it. Other
    /// parties start with them on. Switching them off deletes the selfies already taken.
    /// </summary>
    public bool SelfiesAllowed { get; set; } = true;

    /// <summary>When the host of a Family party switched selfies on, confirming the parents' OK (#150).</summary>
    public DateTimeOffset? SelfiesConsentAt { get; set; }

    public List<Seat> Seats { get; set; } = [];
}

/// <summary>
/// Someone watching a party's TV on their own device (#112): a relative far away, or the extra people at a big
/// family party. No seat, no character and no clues: their token opens only the TV's view (WatchParty) and the
/// cheers, never a player's action, because it carries a watcher id and no seat id. Like a seat token, only its
/// SHA-256 hash is stored. The rows go with the party, and when the host removes someone or switches watching off.
/// </summary>
public sealed class Spectator
{
    public Guid Id { get; set; }
    public Guid PartyId { get; set; }
    public Party? Party { get; set; }

    [MaxLength(30)]
    public required string DisplayName { get; set; }

    [MaxLength(64)]
    public required string TokenHash { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
}

/// <summary>
/// A guest's place at a party. The seat token is like a password: we store only
/// its SHA-256 hash, so even someone with a copy of the database can't take over
/// a seat.
/// </summary>
public sealed class Seat
{
    public Guid Id { get; set; }
    public Guid PartyId { get; set; }
    public Party? Party { get; set; }

    [MaxLength(30)]
    public required string DisplayName { get; set; }

    [MaxLength(64)]
    public required string TokenHash { get; set; }

    public bool IsLocal { get; set; }
    public bool IsHost { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>The last time a server had this seat's phone on the line (<see cref="Parties.SeatPresence"/>).</summary>
    public DateTimeOffset LastSeenAt { get; set; }

    /// <summary>When its phone dropped out. Null while it's connected.</summary>
    public DateTimeOffset? AwaySince { get; set; }

    /// <summary>
    /// Somebody on another phone says this is their seat (#188), and the host hasn't answered yet: the hash of the token
    /// that phone has ready. When the host lets them in, it takes the place of <see cref="TokenHash"/>.
    /// </summary>
    [MaxLength(64)]
    public string? AskedTokenHash { get; set; }

    public DateTimeOffset? AskedAt { get; set; }
}

public sealed class PlayerNote
{
    [Key]
    public Guid SeatId { get; set; }

    [MaxLength(10_000)]
    public string Text { get; set; } = "";

    public DateTimeOffset UpdatedAt { get; set; }
}

public enum MediaKind
{
    Image,
    Audio,
    Video,

    /// <summary>A guest's costume selfie.</summary>
    Photo,
}

/// <summary>A generated (voice clip, picture) or uploaded (selfie) file. The bytes live in the media folder; this row says where.</summary>
public sealed class MediaAsset
{
    public Guid Id { get; set; }
    public MediaKind Kind { get; set; }

    [MaxLength(500)]
    public required string Path { get; set; }

    /// <summary>Hash of the generation inputs, so the same request is never paid for twice.</summary>
    [MaxLength(64)]
    public required string ContentHash { get; set; }

    [MaxLength(60)]
    public string Provider { get; set; } = "";

    public string Prompt { get; set; } = "";

    [MaxLength(60)]
    public string ContentType { get; set; } = "application/octet-stream";

    public long SizeBytes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// For guest uploads (selfies), and for what a game's AI narrator said out loud to one
    /// party: the party they belong to, so they can be deleted with it. Deliberately not a foreign key: deleting a row must also delete the
    /// file on disk, which only the retention job can do.
    /// </summary>
    public Guid? PartyId { get; set; }

    /// <summary>The host who uploaded it (a room's own picture, video or sound), for their upload allowance. Null otherwise.</summary>
    [MaxLength(450)]
    public string? OwnerUserId { get; set; }
}

/// <summary>Which generated file fills which slot of a scenario (see MediaOverlay for the keys).</summary>
public sealed class ScenarioMediaEntity
{
    [MaxLength(120)]
    public required string ScenarioId { get; set; }

    [MaxLength(200)]
    public required string Key { get; set; }

    public Guid AssetId { get; set; }
}

public enum MediaJobStatus
{
    Queued,
    Running,
    Succeeded,
    Failed,
}

/// <summary>A request to create the voices and pictures for one scenario, processed by MediaWorker.</summary>
public sealed class MediaJobEntity
{
    public Guid Id { get; set; }

    [MaxLength(120)]
    public required string ScenarioId { get; set; }

    /// <summary>Whose budget pays for it.</summary>
    [MaxLength(450)]
    public required string HostUserId { get; set; }

    public MediaJobStatus Status { get; set; }
    public int Total { get; set; }
    public int Done { get; set; }
    public int Failed { get; set; }

    [MaxLength(1000)]
    public string? Error { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// One finished escape attempt, for the leaderboards. Written in the same save that ends the
/// game, so a result can never be lost or counted twice. Kept when the party is cleaned up:
/// it holds no seats, only first names for the host's own "best escapes" list.
/// </summary>
public sealed class EscapeResult
{
    public Guid Id { get; set; }

    [MaxLength(120)]
    public required string RoomId { get; set; }

    public Guid PartyId { get; set; }

    [MaxLength(450)]
    public required string HostUserId { get; set; }

    /// <summary>The puzzle set played.</summary>
    public long Seed { get; set; }

    /// <summary>Today's challenge: ranked against every group that played the same set that day.</summary>
    public bool Daily { get; set; }

    /// <summary>
    /// The game's length. Games of different lengths play different numbers of puzzles, so they're ranked
    /// apart. Null (every result from before lengths existed) means the room's own time limit.
    /// </summary>
    public int? Minutes { get; set; }

    /// <summary>How hard the game was: each difficulty is ranked apart. Null (every result from before difficulties existed) means Normal.</summary>
    public ButlerDidIt.Escape.Rooms.EscapeDifficulty? Difficulty { get; set; }

    /// <summary>Which edition of the room was played: a rebuilt room starts new leaderboards. Null (results from before editions) is edition 1.</summary>
    public int? Edition { get; set; }

    public bool Escaped { get; set; }
    public int ElapsedSeconds { get; set; }
    public int HintsUsed { get; set; }
    public int WrongAttempts { get; set; }

    /// <summary>What the leaderboard sorts by: the time taken, plus the time each hint cost. Lower is better.</summary>
    public int Score { get; set; }

    public int PlayerCount { get; set; }

    /// <summary>The players' names. Only ever shown to the host who ran the game.</summary>
    [MaxLength(400)]
    public required string Team { get; set; }

    public DateTimeOffset FinishedAt { get; set; }
}


/// <summary>
/// What happened in one finished game (#130), for the content's insights: how many named the killer, how long each
/// escape puzzle took. Written once per party, in the same save as the moment it records (GameSession.OnSaving):
/// a mystery when its reveal starts, an escape room when the clock stops. Kept apart from the party, which the
/// retention worker strips, so a mystery's history outlives its parties.
/// </summary>
public sealed class PlayRecord
{
    public Guid PartyId { get; set; }

    /// <summary>Which round of the evening it was (#194): parlor games have one record each. 0 for a mystery or an escape room, which is all its party plays.</summary>
    public int Round { get; set; }
    public GameKind Kind { get; set; }

    /// <summary>What was played: the mystery (a version's own id; insights add a mystery's versions together), the room or the parlor game.</summary>
    [MaxLength(120)]
    public required string ContentId { get; set; }

    [MaxLength(450)]
    public required string HostUserId { get; set; }
    public DateTimeOffset FinishedAt { get; set; }
    public int PlayerCount { get; set; }

    /// <summary>0 when it isn't known.</summary>
    public int DurationSeconds { get; set; }

    /// <summary>Mysteries: how many guests accused someone, and how many of them named the killer.</summary>
    public int? Accusers { get; set; }
    public int? Correct { get; set; }

    /// <summary>Escape rooms: whether the group got out, at what difficulty and length, with how many hints.</summary>
    public bool? Escaped { get; set; }
    public ButlerDidIt.Escape.Rooms.EscapeDifficulty? Difficulty { get; set; }
    public int? Minutes { get; set; }
    public int? HintsUsed { get; set; }

    /// <summary>The breakdown, as jsonb (PlayDetails): who was accused; each escape puzzle's time and hints.</summary>
    public string Details { get; set; } = "{}";
}

/// <summary>A guest's verdict on the game they played (#130): stars, how hard it felt, and a word or two.</summary>
public sealed class PlayFeedback
{
    public Guid PartyId { get; set; }

    /// <summary>One answer per seat, for each game they played; the guest can change it. The seat is random, and goes when the party is cleaned up.</summary>
    public Guid SeatId { get; set; }
    public GameKind Kind { get; set; }

    /// <summary>As <see cref="PlayRecord.ContentId"/>.</summary>
    [MaxLength(120)]
    public required string ContentId { get; set; }

    /// <summary>Whose party it was, so their feedback goes with their account.</summary>
    [MaxLength(450)]
    public required string HostUserId { get; set; }

    /// <summary>1 to 5 stars.</summary>
    public int Rating { get; set; }

    /// <summary>Not asked for a parlor game (#194): whoever plays it makes it as hard as it is.</summary>
    public FeedbackDifficulty? Difficulty { get; set; }

    /// <summary>Only on Adults content: Family games may be played by children, so they're asked for stars alone.</summary>
    [MaxLength(280)]
    public string? Comment { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

public enum FeedbackDifficulty
{
    JustRight,
    TooEasy,
    TooHard,
}

/// <summary>
/// An escape room written by AI for one host (see EscapeRoomGenerator). Only that host sees it on
/// their shelf and can start a party with it; guests of those parties load it like any other room.
/// Saved only after it passed EscapeRoomValidator, and never changed afterwards.
/// </summary>
public sealed class EscapeRoomEntity
{
    [Key, MaxLength(120)]
    public required string Id { get; set; }

    [MaxLength(450)]
    public required string OwnerUserId { get; set; }

    [MaxLength(200)]
    public required string Title { get; set; }

    public ButlerDidIt.Game.Scenarios.ContentRating ContentRating { get; set; }

    /// <summary>The room as jsonb, in the same format as content/escape/*.json.</summary>
    public required string Document { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// When the room was last saved (#113). Each server caches parsed rooms, and checks this before trusting its
    /// copy, so an edit reaches every server's next game.
    /// </summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>The room this one was copied from, for a host's own copy of a room (#113); null for a room the AI wrote.</summary>
    [MaxLength(120)]
    public string? CopiedFrom { get; set; }

    /// <summary>
    /// The admin shared it with every host: it's on everyone's shelf (and the public page), anyone can host it,
    /// read it and copy it, like a built-in room. Only the admin can edit it.
    /// </summary>
    public bool Shared { get; set; }
}

/// <summary>A host's own deck for the parlor games (#164), written by the AI or by hand. Only its owner can see or play it.</summary>
public sealed class ParlorDeckEntity
{
    public Guid Id { get; set; }

    [MaxLength(450)]
    public required string OwnerUserId { get; set; }

    [MaxLength(ButlerDidIt.Parlor.Decks.PersonalDeck.MaxTitle)]
    public required string Title { get; set; }

    public ButlerDidIt.Game.Scenarios.ContentRating Rating { get; set; }

    /// <summary>The deck as jsonb (<see cref="ButlerDidIt.Parlor.Decks.PersonalDeck"/>).</summary>
    public required string Document { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// One of our own cards, dealt at a host's party (#164): what the next evening tries not to repeat. Every deal adds a
/// row, in the same save as the round it was dealt in. Never a card from a host's own deck, or anything a guest wrote.
/// </summary>
public sealed class SeenCardEntity
{
    /// <summary>Counts up, so the highest is the latest.</summary>
    public long Id { get; set; }

    [MaxLength(450)]
    public required string HostUserId { get; set; }

    [MaxLength(ButlerDidIt.Parlor.Decks.ParlorDecks.MaxCard)]
    public required string Text { get; set; }
}

/// <summary>
/// A group that plays parlor games together again and again (#167), and the season it's in. Its evenings' scores are in
/// <see cref="SeasonResultEntity"/>. Only its host can see it or play for it.
/// </summary>
public sealed class ParlorSeasonEntity
{
    public Guid Id { get; set; }

    [MaxLength(450)]
    public required string HostUserId { get; set; }

    /// <summary>What the host calls the group: "Friday crew".</summary>
    [MaxLength(ButlerDidIt.Api.Parlor.ParlorSeasons.MaxTitle)]
    public required string Title { get; set; }

    /// <summary>The season that's going on, from 1. "Start a new season" only adds one: the results before it keep their own number.</summary>
    public int Number { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>What one player took from one evening to the season. Written once, when the evening ends, in the same save.</summary>
public sealed class SeasonResultEntity
{
    public long Id { get; set; }
    public Guid SeasonId { get; set; }
    public int Number { get; set; }
    public Guid PartyId { get; set; }

    [MaxLength(40)]
    public required string Name { get; set; }

    /// <summary>The name without what doesn't matter (ButlerDidIt.Parlor.Engine.Season.Key): the same key is the same person.</summary>
    [MaxLength(40)]
    public required string Key { get; set; }

    public int Points { get; set; }

    /// <summary>They had the most points of the evening, alone or with others.</summary>
    public bool Won { get; set; }

    /// <summary>
    /// What they did that evening that's counted for the group's records (#196): {"laughs":7}. A document and not a column
    /// each, because a new game brings new things to count.
    /// </summary>
    public string Feats { get; set; } = "{}";

    public DateTimeOffset At { get; set; }
}
