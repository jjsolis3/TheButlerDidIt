# Architecture: how it works and why

This guide walks through the design decisions, so you can extend the game with confidence. File references point to where each idea lives in the code.

## The big picture

```
 Phones (dossiers)        TV / shared screen (stage)
        │  SignalR WebSocket           │
        └───────────────┬──────────────┘
                        ▼
            ASP.NET Core  ── PartyHub (real-time)
                        │    REST endpoints (join, create party, auth)
                        ▼
                  PartyService ──► GameEngine.Apply (pure rules)
                        │          ViewProjector (what each screen may see)
                        ▼
                   PostgreSQL (EF Core)
```

One Docker container runs the API, the real-time hub and the built React app. PostgreSQL runs next to it.

## 1. The server is the only source of truth

Every rule is enforced on the server: whose turn, which clues have dropped, who the murderer is. Browsers only display what they're sent and ask the server to do things.

**Why:** anything sent to a browser can be read in its developer tools. If the phone received all the secrets and merely *hid* the ones you shouldn't see, anyone could cheat. So the server builds a separate **view** for each screen:

- `ViewProjector.Stage(...)` returns the public `StageView` (TV screen).
- `ViewProjector.Player(...)` returns a `PlayerView` for one seat: the public view plus *only that seat's* secrets.

Views are separate types (`Views.cs`) rather than filtered copies of the scenario. A view can only contain fields someone deliberately copied into it, so adding a field to the scenario later can't leak it by accident. `ViewProjectorTests` serializes every view in every phase and fails if forbidden text appears.

## 2. The rules are a pure function

```csharp
GameState next = GameEngine.Apply(current, scenario, command);
```

`GameEngine` (in `src/ButlerDidIt.Game/Engine`) has no database, no web code and no clock. Commands carry the current time (`Now`) as data.

**Why:**

- **Testable.** A test builds a state, applies a command and checks the result, in microseconds and with no mocks (`GameEngineTests`).
- **Safe.** `Apply` works on a deep copy. If a rule check throws halfway through, the original state is untouched and nothing is saved.
- **Reusable.** In milestone 2 the AI generator can simulate a whole game to check a mystery is solvable, with no server running.

Rule violations throw `GameRuleException` with a message that is safe to show players ("Pick a motive."). The API turns these into HTTP 400s and SignalR `HubException`s.

## 3. Saving state: a JSON document plus relational tables

| Data | Stored as | Why |
|---|---|---|
| Users, seats, notes | Normal tables | Looked up individually (login, seat token), need indexes and constraints |
| Scenario | `jsonb` document | One nested document, always read whole, the same shape for hand-written and AI-generated mysteries |
| Game state | `jsonb` on the `Parties` row | The engine produces a whole new state per command; saving it in one column is atomic |

`jsonb` is still queryable with SQL, e.g. `SELECT "Code", "State"->>'phase' FROM "Parties";`.

## 4. Concurrency: two taps, one change

If the host double-taps **Next** on slow Wi-Fi, two commands arrive together. Without protection both would read act 1 and both would write act 2, losing a step or dropping clues twice. Two layers prevent that (`PartyService.cs`):

1. **A lock per party** (`PartyLocks`, a `SemaphoreSlim` per party id): commands for one party run one at a time; different parties never wait on each other. With several servers (`Scale:MultiInstance`), the command also takes the party's `ClusterLock`, a Postgres advisory lock, so a tap that reaches another server waits too (see section 13).
2. **Optimistic concurrency** (`Party.Version` mapped to Postgres' `xmin`): if two saves ever do race, the second fails instead of silently overwriting.

That keeps the data right, but two people can still press **Next** at once, on the TV and on the remote, and both presses are valid commands. So the button says which step it was pressed on: `StageView.Moment` names it (`act-1-Mingle`, `reveal-3`), `AdvanceFrom(code, moment)` sends it back, and the engine ignores a press from a step that's already over. The button (`NextButton`) also rests for 0.6 seconds whenever it changes, so a press that's already on its way can't land on the next step.

**Coming and going in a mystery.** Real parties have late guests and people who go home early, so neither ends the game:
- **Someone who arrives late** joins with the same code until the accusations begin (`GameEngine.OpenToLatecomers`) and takes over a character nobody is playing. It's a choice they can make once, because it opens that character's secrets. `PlayerView.OpenCharacters` lists them, with only what everybody may know.
- **Someone who leaves** (`RemovePlayer`, "Had to leave" in `GuestsPanel`) hands their character to the narrator, and the clues only they had go to the table. From the reveal on it's refused: their part is over, and the scores count them.

## 5. Real-time updates with SignalR

`PartyHub` is the real-time channel. SignalR picks the best transport (WebSockets, falling back to long polling), and organises connections into **groups**:

- `stage:{partyId}`: every screen watching the stage
- `seat:{seatId}`: one guest's phone(s)
- `user:{userId}`: a host's pages that are following a background job (`WatchMyJobs`)
- `watcher:{watcherId}`: one spectator's screen (#112), so the host removing them reaches it

After every command, `PartyService.BroadcastAsync` sends a **complete snapshot** (not a diff) to each group. Snapshots are a few KB, and a phone that missed messages while asleep fixes itself with the next one.

Two lighter messages sit beside the snapshots:
- `npcTyping {interrogationId, text}`: an NPC's answer so far, while the AI is still writing it, sent to the stage and every seat at most every 150 ms. It isn't saved; the finished answer arrives in the next snapshot, and screens show `answer ?? typing[id]`, so the finished answer always wins.
- `jobs`: sent to `user:{userId}` whenever one of that host's mystery or media jobs changes. It carries no data: the page re-fetches the job through its normal, access-checked endpoint, and still polls every 15 seconds in case a signal is lost.
- `people`: to the host's screens, when somebody arrives, drops out or asks for their seat back (#188). It carries nothing: the page fetches the list, which only the host may.
- `moved`: to one phone, when its player has gone on playing on another.
- `cheer {emoji, name}` and `audience`: spectator mode's cheers, and the data-less "who's watching changed" signal for the host's TV (see section 6).

On the client (`src/web/src/lib/hub.ts`):

- **Coming back is our own loop** (`stayConnected`, #188), not SignalR's `withAutomaticReconnect`. That one waits longer and longer, and a phone taken out of a pocket would sit out the rest of a 30-second wait. Ours tries after 0.5, 1, 2, 4 and then every 8 seconds, and at once when the page is looked at again or the network is back. It also knows when to stop: a token the server refuses won't work the next time either.
- **The screen stays on** (`useWakeLock`) on the TV, and on phones in parlor games and escape rooms, where people wait for their turn and a sleeping phone loses its connection. Not on a mystery's phones: two hours of that would empty the battery.
- After a reconnect the server sees a *new* connection that belongs to no groups, so the client calls `WatchParty` / `JoinSeat` again, which also returns a fresh snapshot.
- Every view has a `version`; older messages that arrive late are ignored.

**Timers** aren't broadcast every second. The server sends when the timer ends (`EndsAt`) plus its own clock (`ServerNow`); each device counts down locally, corrected for its own clock being wrong (`lib/clock.ts`). A turn in the spotlight is sent the same way (`SpotlightView.Timer`). The server only needs to wake up for the midway clue drop, and for an AI answer that never came (below), which `PartyTicker` handles by querying the indexed `NextDueAt` column every 2 seconds.

## 6. Two kinds of identity

| Who | How they prove it | Where |
|---|---|---|
| **Host** | Email + password → encrypted, HttpOnly auth cookie (ASP.NET Core Identity) | `AuthEndpoints.cs` |
| **Guest** | A random 256-bit **seat token** issued on joining, saved in the phone's `localStorage` | `SeatTokens.cs` |
| **Spectator** | The same kind of token, starting `w.`, issued on watching: the TV's view and cheers only (#112) | `SeatTokens.cs`, `SpectatorEndpoints.cs` |

Guests don't need accounts. The 6-letter party code only gets you to the join page (and joins are rate-limited). The seat token is what proves you are "Bob" afterwards. The database stores only a SHA-256 hash of each token, like a password. Because the token lives in `localStorage`, a phone that sleeps, refreshes or drops off Wi-Fi rejoins the same seat.

**Coming back without the token** (`People`, `PeopleEndpoints`, #188). A new phone, a private window or a cleared browser has no token, and the only thing its owner knows is their name. So a name belongs to one seat at a party (`Season.Key`: capitals and spaces don't matter), and joining with one that's taken asks "is that you?" instead of making a second player.
- **Who's here.** `SeatPresence` counts each seat's open connections in memory, and `Seat.AwaySince` in the database says since when there have been none, so every server sees the same. A phone that closes says so at once. For a server that stopped without saying so, `PresenceWorker` looks every 15 seconds.
- **Straight back in, when nobody can lose by it:** their phone is away, and the seat isn't the host's.
- **The host says yes** when it could be somebody else: the seat still has a phone, a mystery has begun (a dossier is secret), or it's the host's own seat and the caller isn't signed in as the host. The question is on the TV and the remote (`PeopleAsking`), and the phone waits (`BackState`).
- **One token at a time.** Coming back makes a new token, and the old one stops working in the same moment. The first phone is told ("moved"), so nobody plays a seat from two phones. The new token is only ever given to whoever asked; until the host says yes it's just a hash on the seat (`AskedTokenHash`).
- **Pass-and-play seats can't be asked for.** They live on the host's device.
- **Nobody is ever removed automatically.** The host sees who's away in every game (`PeoplePanel`), at any time, and decides: wait, take them out, or in a parlor game go on without them for this round (`SitOut`, below).

SignalR sends the token as `Authorization: Bearer …`. For WebSockets, browsers can't set headers, so it goes in the `access_token` query string, which the server only accepts on `/hubs` paths.

The hub accepts both identities at once (`AuthPolicies.PartyMember`), so the host's device can be the stage *and* a pass-and-play seat.

**Spectators** (#112). People can watch a party's TV on their own phone, without a seat: family far away, or more people than a game has seats. This is `SpectatorEndpoints.cs`, `Audience`, and `/watch/:code` on the front end.
- **A third kind of token.**
  - `POST /api/parties/{code}/watch` makes a `Spectator` row and returns a token starting with `w.`; only its SHA-256 hash is stored, like a seat's. It's rate-limited like joining.
  - `SeatTokenHandler` looks a `w.` token up among the spectators and gives it the party's id and a `watcher_id`, **never a `seat_id`**.
  - So `WatchParty`'s existing guest check lets a watcher see the TV's view, while every player action (all start with `RequireSeat`) and every seat endpoint turns them away. `SpectatorTests` checks both.
- **When it works.** Anyone with the code can watch, in the lobby or mid-game (joining as a player closes when the clock starts), up to 50 per party (`Audience.MaxWatchers`).
- **The host's controls.** The host sees who's watching (`GET …/spectators`, refreshed on the data-less `audience` signal), can remove someone, and can switch watching off (`Party.AllowSpectators`, on by default). Switching it off removes everyone.
- **Being removed.** The token is deleted and the screen gets `removed` through its `watcher:{id}` group.
  - Over long polling the open connection fails at its next poll.
  - Over a WebSocket, checked only when it connects, it keeps receiving the TV's updates (as a removed seat does) until it closes, which the page does at once.
- **Cheers** (`Cheer`). A watcher or guest sends one of six emoji, never free text, so there's nothing to moderate.
  - The TV shows each one rising with the sender's name: the name from the token, not the host's email on the host's own phone.
  - `CheerLimiter` drops more than one per person every 2 seconds, or 5 per party per second.
  - Cheers are never saved, and someone removed can't cheer.
- **Clean-up.** Watchers go wherever seats go: with a deleted party (cascade) and when the retention job prunes a finished one.

**The TV on a guest's own phone** (#192). Somebody who plays from another room can't see the TV, so every phone has a "See the TV" button. `WithTv` shows the TV's own React component, with their seat's token.
- **Nothing new is sent.** `WatchParty` already let a seat see its own party's TV view, and `isHost` is false, so none of the host's buttons are there.
- **Their own screen is hidden, not closed.** A half-finished drawing, what they'd typed and the clock that hands it in all live in that component's state, and React throws that away when a component goes.
- **It says when there's something new on their own screen.** The phone screen reports its private part of the view (`ownPart`), and the button changes when that isn't what they left.
- **The voice and the sound start off.** They're often in the same room as the TV after all.

**The host's own account** (`AccountEndpoints.cs`, #98). The header's account menu (`AccountMenu`, on every page but the pass-and-play screen) leads to `/account`:
- **Every endpoint acts on the signed-in host.** No request carries a user id, so there's nothing to change to reach someone else's account.
- **The current password guards what could lock the owner out** (email, password, deleting). It's checked with lockout on (`CheckPasswordSignInAsync`), so someone with a stolen session can't guess it faster than on the sign-in page.
- **A new email address must confirm itself** with a link sent there (`GenerateChangeEmailTokenAsync`), and the old address is told. The email and the sign-in name change together in one transaction. A server without email changes it at once, because there's nothing to confirm with.
- **Other devices are signed out** by a new security stamp: a new password, a new email or "Sign out everywhere else". Each browser re-checks its stamp every `Auth:SessionCheckSeconds` (60, rather than Identity's default 30 minutes), and the device that made the change is signed in again (`RefreshSignInAsync`).
- **Download my data** is a JSON file of the account, its parties, mysteries, rooms, escapes and monthly AI use. It leaves out guests' names and notes, which belong to the guests.
- **Deleting** an account first cancels any subscription at the payment provider (#101; if Stripe can't be reached, nothing is deleted), then removes its plans, its parties (with seats, notes and selfie files, via `RetentionWorker.DeletePartyAsync`), its own mysteries and rooms, and their art. Leaderboard times and AI costs are kept without the name. The admin account can't be deleted.

**Plans and access** (`Plans/Access.cs`, #100). Hosts pay for murder mysteries, escape rooms, parlor games, or the bundle of all three (`Both` in the code and the settings, from when there were two). Access is a set of **grants** (`AccessGrants`), each with its games (`GameAccess` flags), kind, start and end:

| Kind | Games | Lasts | Comes from |
|---|---|---|---|
| `Trial` | every game, or the ones on the invite (#194) | `Plans:TrialDays` (14) | signing up |
| `Comp` | the ones the admin picks (every game, unless they say otherwise, #189) | for good | the admin (Hosts page), an invite with free access, or having had an account before plans (the migration) |
| `Pass` | one | e.g. 72 hours | buying a party pass (#101) |
| `Subscription` | the plan's | the paid period | the payment provider (#101) |

- **A host's access is every grant in effect put together** (`Access.From`, pure and unit-tested), so sources overlap without special cases: a pass bought during a trial, a subscription on top of a pass. Grants aren't edited into something else: they end, or are revoked, and new ones are added.
- **"Only parlor games" ends a free trial** (#189). A trial can have more games than that, so the admin's choice would mean nothing until it ran out. What a host pays for stays, whatever the admin gives besides. A new party then opens on a game they do have, and the others say they're locked.
- **The code checks games, never plan names.** The filter `Access.RequireGame(GameKind)` sits beside `RequireConfirmedHost` on the four endpoints that start something: a mystery party, an escape party, and the two AI writers. The admin always passes.
- **Only starting is gated.** Guests, joining, a party already created (a trial that ends mid-evening never stops one), recaps and the host's own content never are.
- **The pages show the answer:** `MeResponse.Access` carries it. The host page says what's locked (`AccessNotice`), and the account and Hosts pages show the plan. The server is still what enforces it.

**Payments** (`Billing/`, #101). Stripe is one more source of grants: a subscription becomes a `Subscription` grant, a party pass a `Pass` grant. Off unless a provider is set up (`Billing:Stripe:SecretKey`); see "Payments with Stripe" in deploy-coolify.md.
- **Behind `IBillingProvider`**, like `IEmailSender` and `IMediaStore`: `StripeBilling` (Stripe.net, which pins the Stripe API version) and `FakeBilling` (in memory, with its own checkout and billing pages, for tests; refused in Production). It speaks in the app's terms (`PaidSubscription`, `PaidCheckout`), so a Merchant of Record such as Paddle would be one class.
- **Stripe's own pages:** Checkout takes the money (card numbers never reach this server) and the Customer Portal handles plan changes, cards, cancelling and invoices. `POST /api/billing/checkout` and `/portal` only return where to send the browser.
- **Access comes only from Stripe's word, read fresh.** A webhook, the host's return from checkout (`/api/billing/sync`) and the admin's Sync button all do one thing: `BillingService.SyncCustomerAsync` lists the customer's subscriptions from Stripe and brings their grants in line. The "success" address proves nothing (anyone can visit it), and a webhook's body is never trusted for state, so webhooks that arrive late, twice or out of order can't mislead it.
- **Webhooks** (`POST /api/billing/webhook`, no sign-in): the `Stripe-Signature` header is checked against the endpoint's secret before anything else, and events older than 5 minutes are refused. Each event id is kept (`BillingEvents`, 90 days), so a repeat does nothing. One sync per customer at a time (`BillingLocks`: an in-process gate plus a Postgres advisory lock), and the grant's unique `ExternalId` is the backstop.
- **The rules** (`PaidAccess`, pure and unit-tested): an active subscription counts until its renewal plus 2 days (the renewal's webhook can lag), a cancelled one until its paid period ends, a failed renewal for `Billing:GraceDays` from the day it was due, anything else not at all. A renewal that's due but unconfirmed is checked with Stripe before a host is told no (`RefreshIfDueAsync`), so a lost webhook never locks out a paying host.
- **Plans** are the nine slots in `BillingPrices` (each game and both, monthly and yearly, and passes); a slot with no price isn't sold. Amounts come from Stripe (`BillingCatalog`, cached 10 minutes), and a subscription on an older price of the same Stripe product keeps its games. The admin's **Plans & billing** tab flags a price that can't be sold as set up (missing, archived, wrong mode, wrong kind or interval).
- **One subscription per host**; changes go through the portal, which prorates. Bought during the free trial, a subscription's first payment waits for the trial's end (`subscription_data.trial_end`).
- **The renewal terms where the host agrees** (#103): next to the plans, and on Stripe's page by the pay button (`CheckoutRequest.Notice`, sent as Checkout's `custom_text.submit`): how the plan renews or ends, and links to the terms and refund policy.
- **Refunds** (#147): a pass refunded in full ends at once (`PaidStatus.Refunded`). Stripe's `charge.refunded` names the payment intent; `CheckoutForPaymentAsync` finds the checkout it was made at, and the checkout, read fresh with its charge (`payment_intent.latest_charge`), says whether it's refunded. A pass refunded before its own webhook arrived is never given. The admin's Sync also re-reads running passes, for a refund whose webhook was lost. A refunded subscription needs nothing here: the admin cancels it too.
- **Was a payment used?** (#147) The refund policy refunds a payment no game was started with. `GameStarts` records each game as it leaves the lobby (in the same save as the state, in `PartyRuntime.ChangeAsync`), apart from the party, which a host can delete. Each paid grant keeps its `PeriodStart` (a pass's payment, a subscription's current period), and `PaidAccess.UseOf` counts the host's starts from then until the grant ended, of the games it gives. The admin's tab shows them, with the date the refund runs out.

**Terms, privacy and refunds** (`Legal/LegalPages.cs`, #103). `/terms`, `/privacy` and `/refunds` show Markdown files from `content/legal` (or `Legal:Folder`), through `GET /api/legal/{page}` (public):
- **The owner edits words, not code.** Notes for the owner are HTML comments, stripped on the server, so they never reach a browser.
- **The server fills in `{{…}}` words from the settings the site runs on**: the owner's name, contact and state (`Legal:*`), the trial, pass, grace and refund lengths, the retention days, and `{{ServiceProviders}}`, the outside services this site really uses (the AI companies with a role, Stripe when payments are on, email when it's set up, S3 storage, monitoring). A page can't promise one thing while the site does another.
- **Starter drafts** start with a `<!-- starter draft` line. Until the owner deletes it (after a legal review), the admin sees a note on each page, and the overview's **Legal pages** check lists what's left (`LegalPages.Problem`). Missing details show as "[… not set yet]" rather than being papered over.
- **The web app reads the Markdown itself** (`lib/markdown.tsx`): headings, paragraphs, lists, bold, italic and links, built as React elements, so nothing in a page can run as code, and links only go to this site, a web address or an email.
- **Agreement:** the sign-up form says creating an account means agreeing to the terms and privacy policy, and `AppUser.TermsAcceptedAt` records when (it's in the data download).

**Invites** (`InviteEndpoints.cs`, #97). While sign-ups are closed (the admin hub's switch, or `Auth:AllowRegistration=false`), a new host needs an invite link from the admin (`/login?invite=…`):
- **Stored like seat tokens.** The link carries a random 256-bit token, and the database keeps only its SHA-256 hash. The admin's list never shows a link again, and a copy of the database can't be used to sign up.
- **Used once, in the sign-up's own transaction.** `POST /api/auth/register` claims the invite with one `UPDATE … WHERE UsedAt IS NULL` inside the transaction that creates the account. The UPDATE locks the row, so if two people use one link at the same moment, the second waits, then finds it used. If creating the account fails (a weak password, an email already taken), the rollback leaves the invite unused.
- **Optional limits:** an invite can be for one email address only (compared the way Identity normalises emails), and it expires after 1 to 30 days.
- **Which games, and for how long** (#194). Every invite says which games the account gets, in any mix, and whether that's a free trial or free for good. The games are one field for both (`InviteEntity.Games`), copied to the account's first grant at sign-up. The sign-up page says what the account comes with, and a game that was left out says so on the host page. It's only where they start: what they buy, or are given later, is another grant on top.
- **No separate "closed" mode.** An invite works whether or not sign-ups are open. An admin who wants no new hosts simply makes no invites.

**The sign-up check** (`Auth/HumanCheck.cs`, #103). With `Turnstile:SiteKey` and `Turnstile:SecretKey` set, the sign-up form shows Cloudflare's Turnstile widget (`components/Turnstile.tsx`, which loads Cloudflare's script only then), and `POST /api/auth/register` sends its one-time token to Cloudflare's `siteverify` before anything else. No answer from Cloudflare means no account. Behind `IHumanCheck`, like `IEmailSender`: `TurnstileCheck`, or `NoHumanCheck` without keys; tests swap in their own.

**The admin hub** (`/admin`, #102). One frame (`Admin.tsx`) with a tab bar, each tab its own address, drawn through a nested route and `<Outlet/>`:

| Tab | Page | Endpoints |
|---|---|---|
| Overview | `AdminOverview` | `GET /api/admin/overview` |
| Games | `AdminGames` | `GET /api/admin/games` |
| Hosts | `AdminHosts` | `/api/admin/hosts` (free access, reset links) |
| Sign-ups | `AdminSignups` + `InvitesPanel` | `GET`/`PUT /api/admin/signups`, `/api/admin/invites` |
| AI | `AdminAi` | `/api/admin/ai/*` |

- **Admin only, twice:** the frame shows the tabs only to the admin, and every endpoint has an admin filter (`AdminHubEndpoints.RequireAdmin`), so a host who types the address gets a 403.
- **The overview** (`AdminOverview` record) is a handful of aggregate queries:
  - **hosts:** the total, new this week (from `AppUser.CreatedAt`) and active this month;
  - **plans:** every host's grants put together with `Access.From`, as on the Hosts page, since SQL can't combine grants;
  - **parties this week:** the ones that left the lobby, with their seats, plus the games under way now;
  - **games played per week:** from `PlayRecords`, not `Parties`, because the retention job deletes abandoned parties but the records stay. An evening of parlor games counts once, however many rounds it had;
  - **AI spend this month, ratings and votes from the last 30 days;**
  - **the server:** email, media storage and size, one server or several, AI providers and roles. These come from configuration, so the page only reports them.
- **Games** lists every mystery (a version's games count on its mystery, as on My mysteries) and every room, built-in and hosts' own, and each parlor game (#194), with plays, ★, solve rate and the votes. The page flags a game that needs a look (a low rating, votes saying too hard or too easy, few solving it) once it has at least 3 games or votes, and links to its insights, which link back to the list.
- **Sign-ups switch:** `SiteSettings`, one row (id 1) whose `AllowRegistration` is null until the admin chooses. `SignUps.OpenAsync` reads it on every sign-up and sign-in-page load (the admin's choice, else `Auth:AllowRegistration`), so a switch reaches every server at once with no redeploy. "Use the server's setting" sets it back to null.
- **`AppUser.CreatedAt`** is set at sign-up. The migration gave older accounts the date of their first grant or party, whichever came first.

## 7. Content: themes and scenarios

`content/themes/<slug>/` holds `theme.json` (palette, era, art style), `scenarios/*.json` (the mysteries) and `media/` (images, audio, video). On startup, `ContentCatalog.SeedAsync` validates every scenario (`ScenarioValidator`) and upserts them into the database. A broken mystery fails the deploy, not a party.

Only `media/` folders are served over HTTP (`MediaEndpoints.cs`), with a path check against `../` tricks. The scenario JSON sits next door and contains the solution.

**Libraries, sharing and hiding** (both games). Built-in rooms (`content/escape`) and hand-written mysteries are read from files at every start, so they're never edited in place. A host edits their own copy, listed in **My mysteries** (`/mysteries`) or **My escape rooms** (`/escape/rooms`, `GET /api/escape-rooms/library`).

The admin can improve one for everyone, with two switches (`PUT …/{id}/sharing`, `ContentVisibility`):
- **Share** their own room or mystery with every host. That's a `Shared` flag on its row.
  - A shared escape room is on every shelf, including the public one. Anyone can host it, read it and copy it, like a built-in room; only the admin edits it or its media.
  - A shared mystery is on every shelf and playable, versions included. Like a hand-written one, other hosts can't read or copy it.
- **Hide** a built-in room or hand-written mystery: a `HiddenContent` row.
  - It's a table because built-in rooms aren't database rows, and the mystery seeder rewrites its rows on every start.
  - A hidden one is off every shelf, and new parties with it are refused, except the admin's. Existing parties, recaps and leaderboards keep working.

Together, they let an improved copy take the original's place. The copy is a new room, with its own leaderboards.

These rules are checked on the server where a party starts (`EscapeCatalog.FindForHostAsync`, the mystery party endpoint), not just on the shelves.

**How the evening ends** (#184). Two parts of the engine, both pure functions of the saved game:

- **The reveal** (`RevealPlan`) is a list of steps that depends on the evening: each accusation by itself, the suspects crossed off until two are left, the killer, the explanation a paragraph at a time, and "How close were we?".
  - **The server says which stage it's at** (`RevealView.Stage`). If each screen counted the steps itself, the TV, the remote and the phones could disagree, and all of them would change whenever the order does.
  - **A screen only gets what's been shown.** The killer's name, and whether a guess was right, aren't in any view until the killer's step. `ViewProjectorTests` checks every step.
  - **The order of crossing off gives nothing away.** The least accused go first, and the innocent who fooled the most guests stands beside the killer to the last. The two that are left aren't told apart.
- **The goals round** (`Goals`): one guest at a time, the killer last. Each goal says who decides (`GoalCheck`): the game, from the accusations and the secrets that were revealed, or the table, by a vote on the phones. Guests can't vote on their own, a tie goes to them, and a goal nobody voted on is worth nothing.
  - **A goal can be plain text in the file** (`ObjectiveConverter`), which means the table decides. Every mystery written before this, including the ones hosts keep in the database, is still valid, and still has goals worth playing for.
  - **Recaps are worked out from the saved game** each time one is opened, so an evening from before goals counted would suddenly have other scores. `GameState.GoalsPlayed` says whether there was a goals round, and only then do they count.

## 8. The front end

- **Pages** (`src/web/src/pages`): `Home`, `Login`, `NewParty`, `Join`, `Stage` (TV + host controls), `Play` (phone), `Watch` (the TV on a spectator's phone, with cheers), `PassAndPlay`, and the shared recaps: `Recap` (mysteries), `EscapeRecap` and `ParlorRecap`.
- **Front doors** (#99): `/` (`Home`) offers the three kinds of game, with a card for each in its own colours, plus "Your parties". Each has its own page for visitors who haven't signed in: `/mystery` (`MysteryLanding`: the themes), `/escape` (`EscapeLanding`: how it works, then the room shelf with filters and each room's leaderboards) and `/parlor` (`ParlorLanding`, #194: how an evening goes, then every game with its rules, from `/api/parlor-games`, and a filter for how many people you are). Mysteries and escape rooms also have a printable how-to-play sheet, `/how-to-play` and `/how-to-play/escape`. "Host" links go through sign-in with `?next=`, so a visitor lands on the host page with the room they picked.
- **`PlayerScreen`** is the whole phone experience. Pass-and-play reuses it for each local seat.
- **The mystery's TV layout** (#129): nobody scrolls a TV, so on a screen at least 1024×600 (`TV_LAYOUT`, the escape TV's test), `Stage` becomes a full-height frame: the top bar, then the phase, then the host bar (part of the frame rather than floating over it). The watchers panel becomes the top bar's 👀 chip.
  - **The phase is wrapped in `FitToScreen`.** It measures the content's natural height and scales it down to fit when it's a little too tall, but never below 0.6. Below that it's unreadable from the sofa, so the box scrolls instead, as a last resort that `mystery-tv.spec.ts` checks never happens. `data-fit` says which it did.
  - **It also scales up** (`max`), to 1.7 times, when a phase has room to spare: an accusation count or a list of suspects at laptop size is hard to read from a sofa. The content is laid out narrower first, so it's exactly as wide as the screen once scaled. Narrower text wraps onto more lines, so the best scale can't be calculated, only searched for. Scenes stay at 1: they're as big as they can be already.
  - **Lists that grow all evening stay short on the TV, because the phones keep everything.**
    - Evidence shows the newest two clues as compact cards and names the rest. On a 1080p TV the spare room goes to bigger words.
    - Secrets show the latest three.
    - The NPC interrogation room shows the last two.
  - **The endings are laid out in two columns:**
    - the unmasked killer beside the Inspector's verdicts, then beside the explanation;
    - the finale and the timeline beside "How close were we?";
    - a guest beside their goals;
    - the winners beside the scores.
  - **Scenes are sized to fit:** each is as wide as the screen allows while its 16:9 picture fits between the bars.
  - **Phones and small windows** keep the scrolling page.
- **`CuePlayer`** plays cinematics: a list of cues (image, narration, NPC line, music, sound, video). Narration uses an audio file when the cue has one that plays, otherwise the browser's built-in speech synthesis. Browsers block sound until someone has tapped the page. "Begin the evening" on the TV counts; when it's pressed on the remote, or the TV is reloaded half-way, the stage shows one button to tap first.
- **The narrator's voice** (`lib/speech.ts`) is one voice for the whole TV. It reads in breaths of at most 160 characters, because Chrome's online voices fall silent after about fifteen seconds of one text. What's said outside a scene (an NPC's answer, a turn in the spotlight) goes through `announce`, recordings included, so two answers wait for each other. Muting the TV or moving the evening on stops whatever is being said.
- **Theming**: colours are CSS variables that `useThemePalette` swaps per theme; Tailwind utilities (`bg-surface`, `text-accent`) read those variables. A page can also set a fixed palette with `usePalette`: the escape pages use `ESCAPE_PALETTE` (steel and exit-sign green), so the two games look different. It's a layout effect, so the page never flashes in the default gold first.

## 9. Deployment shape

One image (`Dockerfile`, three stages: Node builds the SPA, the .NET SDK publishes the API, and the small ASP.NET runtime image runs it) plus Postgres in `docker-compose.yml`. The API serves the SPA from `wwwroot` and falls back to `index.html` for client-side routes, so everything shares one origin: no CORS, and cookies and WebSockets just work behind Coolify's proxy. See [deploy-coolify.md](deploy-coolify.md).

## 10. The AI game master (Phase 2)

The AI lives in its own project, `src/ButlerDidIt.Ai`. It depends on the game rules, but the rules know nothing about AI.

```
 Hub / endpoint ──► AiGameService / MysteryGenerator
                            │ builds prompts (Prompts/*)
                            ▼
                        AiGateway ── budget check (IAiBudget)
                            │       usage log  (IAiUsageSink)
                            ▼
                  IChatClient (Microsoft.Extensions.AI)
          ┌─────────────┬───────────┬────────────┬────────┐
       Anthropic      OpenAI     Gemini       Ollama     Fake
```

**Why `IChatClient`:** it's .NET's standard interface for chat models, and each vendor ships an adapter. `ChatClientFactory` is the only code that knows vendors exist; supporting a new provider means one new `case`. The admin assigns a provider and model to each **role** (Storyteller, Actor, Inspector), so you can mix a strong model for writing with a cheap one for chatting.

**Why the engine never calls the AI:** AI calls are slow, cost money and can fail, while `GameEngine.Apply` must stay pure and instant. So every AI action is three commands:

1. `BeginNpcQuestion` checks the rules (right phase, an NPC, questions left) and reserves a slot. Everyone immediately sees "Colonel Mustardseed is thinking…".
2. The server calls the AI **outside** the party lock, so the game never freezes. The answer is streamed, and each piece is pushed to the screens as `npcTyping`, so guests watch it being "typed".
3. `CompleteNpcQuestion` stores the answer, or `CancelNpcQuestion` gives the slot back if the AI failed.

Two things make sure step 3 always comes. A call gives up after 75 seconds when guests are waiting for it (`AiGateway.WhilePlayersWait`). And if the server restarts in between, the engine's own tick gives the question or hint back after three minutes (`GiveUpOnLostAnswers`), so nobody "is thinking…" for the rest of the evening.

**Room to think.** Current models think before they answer, and what they think counts towards `max_tokens`. So `AiGateway` asks for the answer's length plus room for that (4,000 to 16,000 tokens, never above the admin's own cap). If an answer is still cut short, a chat line ends at its last whole sentence, and JSON is an error that says what happened rather than a puzzling "invalid JSON".

**Why prompts are built from what a character knows:** `NpcPrompt` only includes that character's own sheet, public facts and clues already found. The model can't leak the solution because it was never given it. That's far more reliable than telling a model "don't reveal X". Hints are built from the player's own `PlayerView`, which is already filtered by `ViewProjector`. Tests in `ButlerDidIt.Ai.Tests/AiTests.cs` check both.

**Generated mysteries** go through `MysteryGenerator`:
1. An outline.
2. The full scenario JSON.
3. `ScenarioValidator`. The model is shown its own errors and fixes them, up to 3 times.
4. A **blind solver**: the Inspector sees only the evidence and must name the killer. If it can't be asked (the Inspector's provider is down), the mystery is kept, with a warning that nobody has tested it.

Only a mystery that passes is saved, as a `ScenarioEntity` with `Source = AiGenerated`. It belongs to the host who generated it. It runs as a background job (`GenerationWorker`) because it takes longer than a web request should stay open.

**Verdicts** are queued in memory when the reveal starts (`VerdictQueue`). So that a restart during the reveal doesn't lose them, `VerdictWorker` first looks for recent parties that are at the reveal with verdicts switched on and none written yet, and queues them again.

**Keys and costs:**
- API keys are encrypted with ASP.NET Data Protection (`AiKeyProtector`) before they reach the database.
- Every call is logged in `AiUsage` with tokens and an estimated cost from the admin's price list.
- `DbAiBudget` refuses new calls once a host's monthly budget is used. Each plan can have its own (`Plans:AiBudgetUsd:Trial`, `:Pass`, `:Subscription`, #147; `AiAllowance`): a plan left out uses `Ai:MonthlyBudgetUsd`, and with several plans at once the most generous counts.

**Tests without an API key:** the `Fake` provider (`FakeChatClient`) returns canned answers, keyed on the `TASK:` line every prompt starts with. It is only allowed when `Ai:AllowFakeProvider=true`, which the test suites and Playwright set.

Setup instructions: [ai-setup.md](ai-setup.md).

## 11. Voices, pictures and the party kit (Phase 3)

```
 create party ──► MediaWorker.EnqueueAsync ──► MediaJobs table
                                                   │ (background)
 MediaPlan.For(scenario)  ── what's needed ────────┤
                                                   ▼
 MediaService ── cache by SHA-256(kind|model|voice|text) ──► MediaAssets + files in /data/media
      │                                                          │
      ▼                                                          ▼
 MediaGateway ── budget + usage log              ScenarioMedia (scenario, key → asset)
      │                                                          │
 ITextToSpeech / IImageGenerator                   MediaOverlay.Apply ── fills URLs into the
 (OpenAI, Gemini, ElevenLabs, Piper,               scenario when ContentCatalog loads it
  Stable Diffusion or Fake)
```

**Each media provider is its own small adapter** (`MediaClientFactory`), because voice and picture APIs have no shared .NET interface the way chat has `IChatClient`. `AiProviderAbilities` says which kinds chat, speak or paint, and the admin endpoints only let a role take a provider that can do it. The adapters added in #33:
- **ElevenLabs** (`ElevenLabsSpeech`): one HTTPS call per clip. Characters are cast with OpenAI's six voice names everywhere in the app, so `ElevenLabsVoices` maps each to one of the account's voices, read from `GET /v1/voices` once an hour: ElevenLabs' default voices by name first, then the account's own by gender, so deep characters stay deep.
- **Piper** (`PiperSpeech`): a local server, `POST /synthesize` returning WAV (and the text posted to `/` for servers from before 2025). For a voice with several speakers, `PiperVoices` gives each character one, always within the voice's speaker count (read from `/voices` or `/info`).
- **Stable Diffusion WebUI** (`StableDiffusionImages`): a local AUTOMATIC1111 or Forge, `POST /sdapi/v1/txt2img`, at the size the checkpoint was trained for (`StableDiffusionSizes`).
- **Local OpenAI-compatible servers** need no key when a base URL is set.

Piper and Stable Diffusion are logged as free, like Ollama. "Test connection" on Admin → AI makes a one-word clip for a voice provider and lists the checkpoints for Stable Diffusion (`IMediaClientFactory.CheckAsync`).

**Why prepare everything up front:** voice clips and pictures take seconds each. Making them while the guests watch would stall every scene. Instead, creating a party queues a job that makes every portrait, the victim and setting pictures, a picture for each clue card, all narration and every NPC line. When it finishes, every screen of every party using that mystery is refreshed.

**Why a cache keyed by a hash:** the same sentence in the same voice from the same model always sounds the same, so it's only paid for once. The hash of the request is the `MediaAssets.ContentHash` (unique), which also stops two workers from saving duplicates at the same time.

**Why an overlay instead of editing the scenario:** hand-written scenario JSON stays exactly as written, and `ScenarioMedia` maps keys like `portrait/finch` or `line/finch/act1/0` to files. `MediaOverlay` (pure, in `ButlerDidIt.Game`) fills them in only where the author left `src`, `portrait` or `image` empty, so hand-made art always wins over the AI's.

**A host's own media for a mystery** (`MysteryMediaEndpoints`, the editor's "Pictures, video & music" tab):
- **What a host can upload:**
  - the cover (`setting`), the victim, each character's portrait and each clue's picture;
  - a video for the opening scene, for each act and for the finale (`video/prologue`, `video/{actId}`, `video/finale`);
  - background music for the evening and for each act (`music`, `music/{actId}`).
- **Same pipeline as the escape rooms.** Upload, checks, allowance and shared files all go through `MediaUploads` (see §14). Only the owner or the admin can upload; hand-written mysteries only the admin, like the editor.
- **Uploads win over everything.** `MediaOverlay.Apply` takes the uploaded keys separately: they replace even hand-placed media, while the AI's still only fills gaps.
- **A scene's video *is* the scene:** it replaces that scene's narration, pictures and sounds. The NPCs' lines and the drinking toasts still follow it.
- **Music:**
  - `Scenario.Music` and `Act.Music` reach the stage as `StageView.MusicUrl`: the current act's, else the evening's, and none from the reveal on. That's never a later act's.
  - The stage loops it in an `<audio>` element (`useBackgroundMusic`), softer while a scene plays.
- **Background sound without uploads** (#127): a mystery is never silent. `ThemeDefinition.Soundscape` sets each theme's preset (a country house in a storm, a train, a lounge…), and `Scenario.Soundscape` and `Act.Soundscape` can override it.
  - `ContentCatalog.GetScenarioAsync` fills in the theme's when the mystery names none (`ScenarioDefaults`), so the pure engine never needs the theme, and AI-written mysteries get one for free.
  - `StageView.Soundscape` follows the same rules as the music: the current act's, else the mystery's, and `silence` from the reveal on.
  - The stage synthesises it with the escape rooms' `Atmosphere` (`useSoundscape`), quieter during scenes, only when there's no uploaded track.
- **Versions share the original's uploads.**
  - Uploads are stored under the original mystery's id. `ContentCatalog.GetScenarioAsync` merges them over each version's own AI media, and `InvalidateFamily` forgets every version when they change.
  - The editor warns that a finale video plays in every version, each with a different killer, so it shouldn't name one.
- **Nothing is wasted or deleted by mistake:**
  - `MediaWorker` doesn't paint what a host uploaded, or voice narration a video replaces.
  - Editing a mystery keeps uploads unless their place is gone (a removed character, act or clue, or a renamed clue).
  - Deleting a never-played mystery frees its files.
- **Never early:** `ViewProjectorTests` checks that no act's video or music, and no finale video, reaches a screen before its moment.

**Why clue pictures use only the title:** a clue's text (and whether it's a red herring) can change between versions of a story, so the prompt is just "an evidence photograph of: *title*". The key, `clue/{id}/{hash of title}`, changes if the clue is renamed, so a renamed clue gets a new picture instead of the wrong one. Views only carry the clues a screen may see, so a private clue's picture reaches only its recipient.

**Why background jobs claim work atomically:** `MediaWorker` and `GenerationWorker` move a job from `Queued` to `Running` with a single `UPDATE … WHERE Status = 'Queued'`. Only one worker can win, so a job never runs twice, even with several app instances. A media job interrupted by a restart goes back to `Queued` and skips what's already done.

**Voiced NPC answers** are made on demand, after the answer text is stored: the stage shows the text immediately and plays the clip when it arrives (it waits a few seconds for it, then falls back to the browser's voice).

**Costume selfies** (`POST /api/seat/photo`, seat token) are decoded and re-encoded with SkiaSharp. That drops every bit of metadata, including GPS location; the photo is turned upright and shrunk to 640 px. Only the URL goes into the game state (`SetPlayerPhoto`).
- **Family parties start with them off** (#150, `Party.SelfiesAllowed`): their guests may be children, and a child's photo needs a parent's OK (COPPA). The host turns them on (`PUT /api/parties/{code}/selfies`), which at a Family party needs `parentsOk` and records `SelfiesConsentAt`. Other parties start with them on.
- **The switch is checked under the party's lock**, as the upload saves the photo into the state, so no selfie gets in once they're off. Switching off clears every selfie through `SetPlayerPhoto` and deletes the files. Removing your own selfie always works.
- **Phones learn it** from `PartyInfo.SelfiesAllowed` (read again after each reconnect) and the `selfies` hub message, and show the selfie card only while it's on.
- **A Family party's recap has no selfies** (`RecapEndpoints`, every game): a recap link can travel far beyond the party.

**The printable kit** (`/api/parties/{code}/kit/*.pdf`, host only) is drawn with QuestPDF: invitations with a QR code (QRCoder), name tags, character booklets (with secrets) and clue cards with a sealed solution. Escape rooms have their own kit of handouts (`EscapeKit`, below).
- **Fonts:** QuestPDF (since 2026.9) uses only fonts registered with it, never the system's, so the output doesn't depend on the server. It finds font files in the app's folder: DejaVu Sans ships in `src/ButlerDidIt.Api/Fonts` (copied to the output) for the cipher symbols, which Lato lacks. Noto Color Emoji, too big for the repository, is registered from the system when it's installed (the Docker image installs it).
- **Missing glyphs print blank** (`Settings.ThrowOnMissingTextGlyphs = false`): one emoji typed into a handout must not fail the whole kit. `EscapeKitTests` reads the bundled font's character map to prove every cipher symbol is in it.

**Toast prompts** are a `toast` cue type. `ViewProjector` drops them unless the host switched on drinking prompts, which is always off for Family parties. Every toast carries a non-alcoholic alternative.

## 11b. Feedback and insights (#130)

**What it's for:** which mysteries and rooms work, and where groups get stuck, so the people who edit them know what to fix.

- **One record per game** (`PlayRecords`): written in the existing `GameSession.OnSaving` hook, in the same save as the moment it records.
  - **Mysteries:** written when the accusations become final, as the game moves from accusation to reveal. It holds:
    - how many guests accused, and how many named the killer;
    - who got accused, by character.
  - **Parlor games** (#194): one record for each round, as soon as its result is in, because an evening goes through several games and often ends with somebody switching off the TV. `Round` is part of the key; it's 0 for the other two, which are one game per party. It holds who was dealt in (bots don't count) and how long it took, both from the round's note (`RoundNote`). A round that's called off leaves no note, so it isn't a play. The migration counted the evenings played before this, from their notes; how long those rounds took isn't known, so they're left out of the average length.
  - **Escape rooms:** written next to the leaderboard's `EscapeResult` when the clock stops. It holds:
    - escaped or not, the difficulty, the length and the hints;
    - for each puzzle played (`RoomFor`), the seconds from its stage opening to its solving, the hints shown, and whether time ran out with it in front of the group.
  - **Built by a pure function:** `PlayRecords.ForMystery`, `ForEscape` and `ForParlor`, from state the reveal or the ending already showed the table.
  - **Kept apart from the party,** which `RetentionWorker` strips, so a mystery's history outlives its parties.
- **One verdict per guest** (`PlayFeedback`, keyed by party, seat and what was played):
  - **What they give:** 1 to 5 stars, too easy, just right or too hard, and on Adults content only a comment of up to 280 characters.
  - **Why no comments on Family:** Family games may be played by children, so they're never asked for free text, and the server drops any text sent anyway.
  - **When it's accepted:**
    - `POST /api/seat/feedback`, authorised by the seat token, from the reveal on (or once the clock stops);
    - a guest can change their answer;
    - a watcher's token has no seat, so watchers can't rate.
  - **It's anonymous:** no names are stored.
  - **Parlor games** (#194) have their own card (`RateGames`, `/api/seat/parlor-feedback`): when the evening is over, stars for each game this guest played. It doesn't ask how hard a game was, which is up to the others at the table, or for words, which would be about the evening and not about one game. A tap is sent at once.
- **Insights:** `GET /api/insights/{mystery|escape|parlor}/{id}`.
  - **Who can see them:** the same rule as the editors. A mystery's or room's owner sees them, and so does the admin; built-in content, the parlor games included, is admin only. Anyone else gets 404.
  - **A mystery's versions add up,** and each version is shown on its own, since each has its own killer.
  - **For escape rooms:** a per-puzzle table with the average time, the hint rate and where groups ran out of time. The slowest and most-hinted puzzles are badged with an icon and words.
  - **For parlor games:** on how many evenings people wanted another round of it, which says more than a rating does.
  - **Library cards:** `PlaySummary` puts ★ and plays on the My mysteries and My escape rooms cards.
- **Deleting an account:**
  - records and feedback about their own content go with it;
  - their games of anyone else's content stay in that content's insights, unnamed and without the guests' comments.

## 12. Clean-up (retention)

`RetentionWorker` runs every few hours:
- It deletes abandoned lobbies and games.
- It prunes finished parties: their seats (so old seat tokens stop working), private notes, selfies and live recordings go, but the `Parties` row and its game state stay for the recap page. A game that keeps something guests made for its recap lets go of it in `GameSession.Forget` (parlor games' drawings and answers, #167).
- It sweeps selfies and live recordings whose party is gone.

Selfies, and recordings of what an AI narrator said live (a line can have guests' names in it), record their `PartyId`, deliberately without a foreign key: removing the database row must also remove the file on disk, which only application code can do. A replaced or removed selfie is deleted immediately. Other generated voices and pictures are shared between parties, so they are never deleted with a party.

Clearing selfie URLs from a finished game goes through the engine (`SetPlayerPhoto`) like any other state change, so the saved state never points at a deleted file.

## 12b. Monitoring (#103)

- **Errors and performance:** OpenTelemetry (`Monitoring/Telemetry.cs`), on only when `OTEL_EXPORTER_OTLP_ENDPOINT` is set. Traces (ASP.NET Core requests, outgoing HTTP, Npgsql commands), metrics (requests, HTTP, runtime, Npgsql) and logs go to one OTLP endpoint through `UseOtlpExporter`, which reads the standard `OTEL_*` variables. Vendor-neutral, so the service is a setting.
- **Kept out of it:** the visitor's IP address and user agent (removed when each request's trace starts), query strings on outgoing calls (an API key can travel in one), and `/healthz`. The logs already never name anyone.
- **Uptime:** `/healthz` is ASP.NET Core's health check with a database check (`AddDbContextCheck`), for Coolify and an outside checker.
- **Alerts** (`Monitoring/AlertWorker.cs`): every hour (one server, the `alerts` cluster lock), AI spending (`AiUsage`) and failed payments (`BillingEvents` of type `invoice.payment_failed`) in the last 24 hours are compared with the week before's daily average (`AlertRules.Jumped`: over a minimum, and more than 3 times a usual day). A jump is stored (`Alerts`, kept 90 days), logged as a warning, emailed to the admins, and listed on the admin overview. Each kind at most once a day.

## 13. Running more than one server

Everything here is off by default: one server behaves exactly as described above. Each piece is switched on with a setting (see "Running more than one server" in [deploy-coolify.md](deploy-coolify.md)).

| Problem with two servers | What handles it |
|---|---|
| SignalR groups live in one process: the TV on server A wouldn't hear a guest's move on server B | A **Redis backplane** (`Scale:Redis`) relays every message to every server |
| Two taps on different servers could run the same party's command at once | `PartyLocks` also takes a **cluster lock** per party (`Scale:MultiInstance`) |
| Every server would drop the midway clues, run clean-up, or write verdicts | Each round, only the server that gets the `ticker`, `retention` or `verdicts:{party}` lock does the work |
| A restarting server would fail or re-queue jobs another server is running | Only jobs with no progress for 10 minutes count as interrupted |
| Each server would make its own sign-in keys, so a cookie from one fails on another | Keys are stored in the database (`DataProtection:Store=Database`). Existing key files are copied in the first time, so saved AI keys still decrypt |
| Two servers starting together would both seed content, and migrations should be a deploy step | Startup takes a `startup` lock; `--migrate` migrates and exits; `Database:MigrateOnStartup=false` skips it on the servers. The others wait for the lock for up to 10 minutes, not the 30 seconds a database command gets by default: on a fresh database, migrating and seeding takes longer than that (#93) |
| Files on one server's disk aren't on the other | `IMediaStore` has a local store and an **S3** store (`Media:Storage=S3`) |

**Why Postgres advisory locks rather than Redis locks:** every server already has a database connection, and an advisory lock belongs to the connection that holds it. If a server crashes mid-command, its connection drops and Postgres releases the lock, so there's no lock expiry to tune. `ClusterLock` uses transaction-level locks (`pg_advisory_xact_lock`) on a dedicated connection, so a lock can't outlive its transaction even when the connection goes back to the pool.

**Why files still go through the app with S3:** `/media/assets/{id}` reads the file from the store and streams it. Asset URLs stay the same whichever store is used, and costume selfies are never exposed as public bucket links.

## 14. Game kinds: one platform, several games

A party has a `GameKind`: `Mystery`, `EscapeRoom` (#67) or `Parlor` (#156). Everything around the game is shared, and only the rules and screens differ per kind:

| Shared by every game (the platform) | Per game |
|---|---|
| Host accounts, join codes, seats and seat tokens, the hub and its groups, reconnects | The pure rules engine (`ButlerDidIt.Game` for mysteries, `ButlerDidIt.Escape` for escape rooms, `ButlerDidIt.Parlor` for parlor games) |
| `PartyRuntime`: the party lock, load, save (state, status, next wake-up), broadcast | Its views and their privacy rules (`ViewProjector` for mysteries) |
| Joining, removing a seat, costume selfies, the ticker, retention | Its hub actions and pages (the mystery's `PartyService`, dealer, AI game master, kit, recap) |
| AI gateway, media pipeline, scaling, backups | Its content (scenarios, escape rooms, parlor decks) |

**How a game plugs in:**
- **The module:** a game is an `IGameModule` (`src/ButlerDidIt.Api/Games/`). It loads a party's row into a `GameSession`, which gives the platform what it needs:
  - the seats, status and next wake-up;
  - the stage and player views;
  - the four commands every game supports: add or remove a player, set a player's photo, and tick;
  - whether people may join once it has begun (`OpenToLatecomers`, off unless a game says so: an evening of parlor games always, a mystery until the accusations). `PartyInfo.CanJoin` tells the join page.
- **Registration:** `GameModules` finds the module by the party's kind. A kind with no module is a friendly "can't run … games yet", not a crash.
- **The mystery:** `MysteryModule` wraps the existing engine. `PartyService` keeps its mystery-typed API (`ExecuteAsync`, `ChangeAsync`, `PartySnapshot`) on top of `PartyRuntime`, and refuses parties of another kind. So a mystery action can never run against another game.
- **The front end:**
  - `PartyInfo.kind` tells the pages which screens to show.
  - `useParty` is generic over its view types, so a new game reuses the connection, reconnects and version checks.

**Why the seam is shaped this way:** the platform already did the hard, shared work (locks, reconnects, privacy, scaling). A new game should only have to bring its rules and screens. Tests use a stand-in escape module (`GameKindTests`) to prove joining, seats, live views and the ticker work for a game that isn't a mystery.

### Escape rooms

`ButlerDidIt.Escape` follows the mystery's rules for rules: pure functions, a state saved as JSON, commands that return a new state, and views copied field by field.

- **A room** (`content/escape/*.json`) is a list of stages. A stage's puzzles must all be solved to open the next one. A puzzle can be:
  - a **code** (digits),
  - a **text** answer,
  - a **use** puzzle, which needs items such as a key or a fuse.

  Puzzles can require items and give items as rewards.
- **Split clues:** a puzzle's `pieces` are dealt round the table when the clock starts. Each phone sees only its own pieces, so the group has to talk. If a player leaves, their pieces pass to someone still playing.
- **Locks to find and final locks** (#134): a puzzle with `revealedBy` (a spot, another puzzle or an item in its stage) starts out of sight, and a puzzle with a `final` generator appears once the rest of its stage is solved.
  - `EscapeEngine.Visible` and `InSight` are the one test of what the group can see. `Reveal` runs after every search, solve, closer look and recipe, and as a stage opens. It records finds in `EscapeState.Revealed`, logs them, and deals them when puzzles are dealt.
  - A lock out of sight can't be answered, taken, hinted or dealt, and its hidden clue pieces stay put. `OpenPuzzle` gives it the same error as a puzzle that doesn't exist.
  - **The projector sends only the puzzles in sight.** `PuzzleCount` counts the ones found so far while the game plays, and the recap lists only the ones found.
  - **A final lock is made in two steps.** `FinalLocks.Make` (called by `RoomVariants.Build`) picks every mark, digit and the order from the seed. `FinalLocks.Assemble` (called by `RoomLengths.Cut`) keeps the parts of the puzzles that game plays, sets the code and fills `{order:<id>}`, `{count}` and `{answer}`. It's two steps because which puzzles a game keeps depends on its length, which `Cut` decides after `Build`.
  - The same cut lets a puzzle whose spot or trigger puzzle the game leaves out be in sight from the start.
- **The clock:**
  - it's a `Deadline`, and each hint moves it earlier;
  - `EscapeEngine.NextDueAt` hands the deadline to the platform's ticker, which ends the game when time runs out;
  - a wrong answer locks that puzzle for 3 seconds, so a code can't be brute-forced from a script.
- **Answers are checked on the server**, and forgivingly: case, spacing, punctuation and a leading "a", "an" or "the" don't matter. They never reach a browser. `PrivacyTests` walk every room through every stage and search the serialized views for answers, unpaid hints, other players' clue pieces and later stages' puzzles.
- **`EscapeRoomValidator`** checks references and answer formats, keeps Family rooms free of gruesome words, and **proves each room can be escaped**: it plays the room greedily, solving any puzzle in sight whose items are in hand, and reports the first stage that gets stuck. Locks to find count only once that play has found them, and a final lock only once its order has been read. The app refuses to start with a broken room. That takes seconds of every core, so servers that share a process (the tests start dozens) share one proof of each folder (`EscapeCatalog`).
- **In the API:**
  - `EscapeModule`/`EscapeSession` plug the engine into `PartyRuntime`;
  - `EscapeService` runs escape commands (and refuses other kinds of party);
  - the hub's escape actions are in `PartyHub.Escape.cs`;
  - rooms are listed at `/api/escape-rooms`, and a party is created with `POST /api/parties/escape`.
- **Handouts and the escape kit** (#153): a puzzle's `handout` (title, text, picture description) is built with the puzzle, so its text takes the variant's `handoutText` and the generators' placeholders, and `{cipher}` can live there instead of the prompt.
  - **The projector** sends a handout only with its puzzle, so only once it's in sight. With `EscapeState.PrintedHandouts` it sends just the title and envelope number (`EscapeHandoutView`), since the paper has the rest.
  - **Envelopes** are numbered by `Handouts.Envelopes` from the built and cut room, so the PDF and the screens always agree. `OpenEnvelopes` logs "📩 Open envelope n" as each comes into sight.
  - **Printing** is set when the party is created (`CreateEscapePartyRequest.PrintHandouts`, ignored on video calls), or in the lobby with the hub's `EscapeHandouts`. During play it can only go back to the screens (`SetPrintedHandouts`).
  - **The kit** (`Kit/EscapeKit.cs`, host only) draws the party's own handouts with their pictures (`EscapeArt.Handout`, painted by `EscapeMediaPlan` or uploaded as a room media slot) and envelope labels. Neither the shelf nor any public view counts handouts, since that would tell players how many puzzles are still hidden: `/api/parties/{code}/escape-kit` tells the host.
- **Front end:** `src/web/src/escape/` holds the shelf, the TV (`EscapeStage`) and the phone (`EscapePhone`). The game routes pick them by `PartyInfo.kind`. The shelf (`RoomShelf`, `useRoomShelf`) is shared by the landing page and the host page:
  - Each card shows the room's cover picture once the media pipeline has painted one (`EscapeRoomSummary.CoverUrl`, read in one query for the whole shelf). Until then it shows a backdrop and an icon for the room's mood, keyed by its soundscape (`moods.ts`, shared with `SceneView`), so a room the AI wrote gets one too.
  - Covers are safe to show anyone: they're drawn only from text the TV shows before the game starts.

**Replays** (`RoomVariants`):
- **The seed:** `EscapeState.Seed` is the puzzle set. The server picks it when the party is created: random, today's date for the daily challenge, or a number the host types in. The engine takes it as given, so it stays free of randomness.
- **Building the room:** the engine and the projector build `RoomFor(state, room)` from it on every command. Variants are picked and generators run with SplitMix64, whose sequence never changes between .NET versions, and each puzzle gets its own seed (seed xor a hash of its id).
- **Caching:** the built room is cached per room and seed.
- **Privacy:** the seed is withheld from views until the game ends, because the content is public and the answers could be worked out from it.

**Leaderboards:**
- `GameSession.OnSaving` runs inside the runtime's save. The escape session uses it to add an `EscapeResult` row in the same transaction that ends the game, so a result is never lost or counted twice (one per party, enforced by a unique index).
- `GET /api/escape-rooms/{id}/leaderboard` ranks escapes by score, all time or today's.
- Team names are returned only for the caller's own parties.

**The AI game master** (optional; `EscapeAiFeatures` on the state, set when the party is created from the roles an admin has configured):
- **Moments (cues):** with `GameMaster` on, the engine records an `EscapeCue` for each moment worth reacting to: the start, a solve, a stage opening, a final lock appearing, three wrong answers in a row, five minutes left, the escape and the failure. There is one cue per moment (an escape is not also a solve). "Five minutes left" is a tick: `NextDueAt` returns that moment first, then the deadline.
- **Lines:** the engine never calls the AI. After every committed save, `PartyRuntime` calls each `IPartySavedHandler`. `NarrationTrigger` queues the party when its `GameSession.Moments` goes up, which covers the ticker's changes too. `NarrationWorker` finds the `INarrator` for that kind of game (in `ButlerDidIt.Api/Narration`, shared with the parlor games' butler), here `EscapeGameMaster`, whose `NarrateAsync` has the AI write a line for the newest cue (Actor role, `TASK: escape-narration`) and record it (Voice role). Older waiting cues are passed over (`SkipCues`), and cues older than a minute are never narrated. With a voice, the line is recorded first and comes back with its recording in one `SetCueNarration`, so the TV shows the words as it starts saying them (#132: shown first, they ran 5 to 7 seconds ahead of the voice). A recording that fails or takes over `LineRecorder.MaxWait` (12 s) is left out, and the TV's browser reads the line at once. A failed call is logged and passed over, because the ticker still says what happened. A `ClusterLock` stops two servers speaking for one party.
- **Hints:** with `Hints` on, a hint is `BeginEscapeHint`, which pays the time and reserves the step exactly like a written hint. `EscapeGameMaster.RequestHintAsync` then asks the AI outside the lock (Inspector role, `TASK: escape-hint`) and returns `CompleteEscapeHint`, or `CancelEscapeHint` on failure. The **engine** checks the text with `EscapeHintGuard` against the answers of the puzzle set being played. A hint that spells out an answer (digits in any form, words in any case, with or without accents or a plural) is dropped, and the written hint for that step shows instead. So does a hint still missing after `AiHintTimeout`, so a server restart mid-call never leaves a puzzle stuck "thinking".
- **Privacy:** the narration prompt is built from the TV's public view. The hint prompt holds the puzzle, its clue pieces with who holds them, the items, the recent wrong tries, the hints already shown and the author's written hint for the step, but never the answers. `EscapePromptTests` play every room over 200 puzzle sets and check that no prompt holds an answer the group can't already see.

**Lengths:**
- A room offers `lengths` (30, 45 or 60 minutes), and a puzzle can have `minMinutes`. The host picks a length, and it's kept on the state (`EscapeState.Minutes`).
- `EscapeEngine.RoomFor` is `RoomLengths.Cut(RoomVariants.Build(room, seed), minutes)`: the chosen puzzle set, minus the puzzles kept for longer games (and any stage left empty), with the clock at the chosen length. Both steps are cached. Everything downstream (rules, projector, prompts, art) sees the cut room, so a shorter game needs no special cases.
- The validator checks every length over 200 puzzle sets. Results record their length, and the leaderboard ranks each length apart. Results from before lengths existed count as the room's standard length.
- `EscapeRoom`, `EscapeStage` and `EscapePuzzle` are records, so a built or cut room is made with `with { … }` and every setting carries over. Hand-copying had already dropped a setting once.

**Harder rooms** (#82):
- **Scenes:** a stage can have a `scene` of spots. `ExamineSpot` searches one: the first search takes its look, item and notebook clue, any hidden pieces go to the searcher, and every `Search` puzzle whose `finds` are all searched solves itself. A spot can be searched again; a search that turns up nothing new for the searcher costs `SearchPenaltySeconds` (Easy 0, Normal 10, Hard 20, #132) and raises a `Decoy` cue.
- **Who answers** (#132): `EscapeState.Answering` is `Anyone` (as before, and for parties saved before), `TakeIt` or `Dealt`, chosen on the host page (and saved in `HostPreferences`). While `TakesTurns()` (more than one player), `Holds` maps each open puzzle to whoever is working on it:
  - `TakePuzzle`, `ReleasePuzzle` (by its holder, or the host from the TV) and `PassPuzzle`. `Attempt` refuses an answer, item use or switch press from anyone but the holder. A Search puzzle can't be held: searching is everyone's.
  - With `TakeIt` a player holds one unsolved puzzle at a time. `Dealt` deals each stage's puzzles round a seed-shuffled table as it opens (`DealStage`, continuing from `DealOffset`), so the counts stay within one.
  - A holder's `Misses` (3 wrong answers in a row) free the puzzle, and another player can take it over once `Active` (the last try or take) is `TakeOverAfter` (3 minutes) old. The view's `EscapeHoldView.Free` says so.
  - **Searching with a purpose:** a puzzle's own things turn up only for its holder (`MayFind`): its hidden pieces, and spots whose look or clue writes its key (`KeyPuzzlesAt`, the current stage's unsolved puzzles only). For anyone else such a spot stays unsearched, so its text stays unseen. `KeysHidden` counts its key spots not yet found, never where.
  - The views carry the effective rule (`Anyone` with one player), each puzzle's `HeldBy` and the stage's `SearchPenaltySeconds`. `TurnTests` cover the rules and play every built-in room through with three players under each rule; `EscapeBot` takes, passes and searches as a holder would. `InspectItem` and `CombineItems` do the same for closer looks and recipes, and `PressSwitch` works a light panel (`EscapeState.Switches` holds the lights once touched). The hub's actions are `EscapeExamine`, `EscapeInspect`, `EscapeCombine` and `EscapePress`. The projector sends a spot's look only once it's searched, an item's closer look only once looked at, and never the recipes.
- **New generators** (`PuzzleGenerators`): ciphers, number patterns, logic puzzles and light panels. Each is built to have exactly one answer, and `PuzzleProofTests` prove it over 1,000 seeds. A cipher's key is written into the room wherever it says `{key:<puzzle id>}`, and `RoomVariants` notes on the puzzle where that is (`KeyAt`), so the validator can check the group reaches it in time. `SeededRandom` is the SplitMix64 generator shared by all of them.
- **Difficulty:** `EscapeState.Difficulty` (null is Normal, so parties saved before it are unchanged). `RoomFor` is `RoomLengths.Cut(RoomVariants.Build(room, seed, difficulty), minutes, difficulty)`. `Build` sizes the generators, picks cipher words, halves the hint penalty (Easy) or drops the last hint step (Hard); `Cut` drops puzzles above their `minDifficulty`. Normal takes exactly the path it always did, so every existing room builds byte-for-byte the same puzzles. Results record their difficulty, and the leaderboard ranks each one apart (`?difficulty=`, with old results as Normal).
- **Editions:** `EscapeRoom.Edition` numbers a rebuilt room. Results store the edition they were played on (null counts as 1), and `EscapeResults.AtEdition` keeps each room's leaderboards and the shelf's best time to its current edition.
- **Hard-only spots:** `SceneObject.MinDifficulty` works like the puzzle field. `RoomLengths.Cut` leaves those spots out of easier games, so Hard gets extra decoys, red herrings and key chains without touching Normal.
- **Hiding pieces:** at the start, a puzzle's pieces beyond the player count go into its stage's `hidesPieces` spots, chosen from the seed (`PieceHolder` with a `SpotId` and no seat). Searching the spot hands the piece to the searcher. A room without hiding spots deals exactly as before.
- **The validator's play-through** is a fixed point per stage: search every spot it can, look at every item, put together every pair, solve every puzzle it can, and repeat until nothing changes. It's exact because an item is either used up (by one puzzle or recipe) or a tool (never used up), never both, so no order of play can strand the group. It runs for every length × difficulty × 200 puzzle sets.
- **Screens** (`src/web/src/escape/`):
  - **The TV layout** (#116). While the clock runs on a screen at least 1024×600 (`TV_LAYOUT`, read with `useMediaQuery`), `TvRoom` fills the screen and never scrolls, because nobody works the TV during a game.
    - **Header:** the stage, its description (2 lines at most), the clock, sound and the host's watchers chip.
    - **Left column:** the scene, sized with container query units (`SceneView fit`) to fill its box at its own proportions, then the game master's line, then what's happened and what's been searched, side by side, newest first and fading out at the bottom.
    - **Right column:** first what the group holds and its latest notebook entries (`Found`, never cut off: on an 85" TV they had been squeezed into the bottom of the left column, #132), then the puzzles in two newspaper-style columns, open ones first and solved ones shrunk to the end, each saying who's working on it. The puzzles sit in `FitToScreen`, which scales them down to fit (to 0.6) before a small laptop scrolls their box. `escape-turns.spec.ts` checks 1080p and 1440p never scroll and the found panel stays on screen at 720p.
    - **Why it fits:** the busiest stage in any room has six puzzles. The escape e2e checks that the page never scrolls, that every card is wholly on screen at 1440×900, and that no stage's puzzles overflow during a whole game.
    - **Smaller screens:** phones (someone watching) keep the stacked layout, which scrolls.
  - `SceneView` draws a scene as HTML buttons placed over the picture, by percentage of the canvas, so every spot works by keyboard and screen reader; `props.tsx` draws each prop as a small SVG.
  - `ItemInspector` holds, inspects and combines items; `Notebook` shows the notebook.
  - `PuzzleWidgets` has the light grid, the logic grid and line-up, the cipher decoders and the pattern display.
  - A cipher's view (`EscapeCipherView`) says which decoder to show and is `unlocked` only once `EscapeState.KeysFound` has it. The engine records a key as found after any command that makes one of its `KeyAt` places visible, and it stays found. Key cards and shift amounts are sent only for keys the group has found (each is already written on a spot they saw). **Decoy keys:** a cipher may write `{key:<id>}` in several places. `RoomVariants.WithKeys` picks the real place per seed among those the game's difficulty shows (`RoomLengths.Shows`), and fills the others with decoys from `PuzzleGenerators.Cipher` (key cards that read a `decoyWords` word, or wrong shift amounts), recorded in `CipherDecoder.Candidates`. The view lists only the keys found so far (`EscapeFoundKey`, labelled by place), never which one is real. `EscapeRoomValidator.ValidateGame` checks one puzzle set the way it's played: built and cut at the same difficulty.
  - The logic helpers keep their marks in the phone's `sessionStorage` and never send them.
  - The e2e tests play the test-only Laboratory, which `Escape:TestRoomsRoot` adds to the shelf only when `Escape:ExposeAnswersForTests` is on.
- **AI:** the hint prompt includes only searched spots, looked-at items, found pieces and the notebook, plus whether a cipher's key has been found (never the key), and on Hard it asks for a nudge only (`EscapeScenePromptTests`). A search that turns up nothing (and costs time, so not on Easy) raises a `Decoy` cue for the game master to tease.
- **AI-written rooms** use every kind (#86). `ShapeErrors` asks for a scene in every stage (with decoys and hiding spots), a search, a closer look or recipe, a cipher, a logic puzzle, a Hard-only part and at most 2 `use` steps, and a puzzle count that fits the clock. It also refuses cipher words or riddle answers already on screen (`EscapeRoomText`, shared with the content tests). `Normalize` places the spots on a grid (the model never writes positions) and drops what only a build or a hand-written room has (lengths, variants, grids, key locations). `Anonymize` renames puzzles and spots, including in `{key:…}`, `{order:…}` and `revealedBy`. The blind solver tests riddles with everything their stage's spots and items show, and the logic puzzles as one fixed seed builds them.
- **AI rooms have locks to find and a final lock** (#143). `ShapeErrors` asks for at least two puzzles with `revealedBy` and a final lock in the last stage; the validator proves they work. The blind solver also tests each final lock as a Normal game of the room's length builds it (`RoomLengths.Cut`, so the order is written in): the mark and digit each other lock in its stage leaves, in the stage's order, and everything that stage shows.

**Atmosphere** (the TV only; phones stay quiet):
- **Sound is synthesised in the browser** (`src/web/src/lib/sound.ts`, Web Audio), so rooms ship no audio files and there's nothing to license.
  - A room, and optionally each stage, names a `Soundscape` preset: drone, workshop, carnival, sea, space, haunted, manor, storm, train, night, lounge, arcade, concert, stadium, meadow, cave, tension or silence. The view carries the current one.
  - The presets are shared with the murder mysteries (#127): the enum lives in `ButlerDidIt.Game/Scenarios/Soundscape.cs`, and the synth in `lib/sound.ts`.
  - `useAtmosphere` works out the stingers from what changed between two views: an unlock, a new stage, a wrong answer, a hint, the escape or the failure. It also sounds a gong at one minute left, then a heartbeat that speeds up. Because the view is its only input, a TV that reconnects just carries on.
  - Browsers only allow sound after a click, so the TV shows a sound switch. Its setting is remembered on the device.
- **Room art goes through the mystery media pipeline.**
  - `EscapeMediaPlan` asks for a cover and one picture per stage. The prompts are built only from text the TV already shows, never puzzles, pieces or answers, and `EscapeMediaPlanTests` checks this over many puzzle sets.
  - An escape party created with the AI on queues a `MediaJob` whose id is `escape:{room id}`, so it never mixes with a mystery's. `MediaWorker` paints the pictures once per room, `MediaService` caches them, and every party of the room reuses them.
  - `EscapeCatalog.ArtAsync` loads them into the session, cached for 30 seconds so pictures from another server show up soon. `EscapeProjector` picks the current stage's picture, or the cover.
- **Room reveals** (#110, step 1):
  - **On the TV:** pressing Start plays the room's intro full screen: the cover with a slow pan, and the welcome read out in the game master's voice with subtitles. The clock starts when it ends or is skipped, so nobody loses time watching it. Each later stage opens with a short reveal of its own picture, name and description; the clock keeps running in the corner, and anyone can skip it.
  - **On the phones:** a card at the top shows the same picture and text and is tapped away. It's a card, not a pop-up, so it never blocks a player mid-puzzle, and phones stay quiet.
  - **Built from the TV's own view** (`escape/reveal.ts`, played by the mystery's `CuePlayer`). So it can't show anything the TV couldn't already: the projector only ever sends the current stage's picture.
  - **Read aloud by the game master** (#127). With a Voice role set up, `EscapeMediaPlan` also records the intro (`intro-voice`) and each stage's description (`stage-voice:{id}`), in the voice the game master uses for its live lines, in the same once-per-room job as the pictures. `EscapeProjector` sends `IntroVoiceUrl`, and `StageVoiceUrl` only for the stage in front of the group, and the reveal's narration cue plays the clip. Without one, the browser reads the words. The recording is of text the TV already prints, so it says nothing the screen doesn't. A moment with an uploaded video gets no recording, and editing a stage's words re-records only that stage (`StaleArt` compares whole plans).
  - **Brought to life by the Filmmaker** (#110 step 3). With a Filmmaker role set up (OpenAI's Sora or Google's Veo), `EscapeMediaPlan` adds one clip per stage (`stage-film:{id}`), made **from that stage's picture** (`MediaItem.From`), so the clip shows the room the group has already seen.
    - **Order:** the clips come last in the plan, so their pictures are painted first. Clips take minutes each, so `MediaWorker` refreshes the screens before starting them, and the pictures and readings show meanwhile. A clip whose picture there's no way to get (none painted, none uploaded) isn't attempted.
    - **Cache:** `MediaService.VideoAsync` keys a clip on the picture's own hash and the prompt, so a picture is filmed once, and a new picture makes a new clip.
    - **Adapters** (`VideoMedia.cs`): both are long-running jobs, started, polled every 10 seconds (up to 15 minutes), then fetched. `VideoFrames` crops the picture to 1280×720 first, the exact size Sora wants its reference image. Sora: `POST /videos` (multipart, with `input_reference`), `GET /videos/{id}`, `GET /videos/{id}/content`. Veo: `predictLongRunning` with the frame as `bytesBase64Encoded`, the operation, then `files/{id}:download`, as Google's SDK fetches it.
    - **On the TV:** `EscapeProjector` sends `StageFilmUrl` only for the stage in front of the group. The reveal plays it silently, looping, in the picture's place, under the game master's reading. A host's own stage video still replaces everything, and screens set to reduce motion keep the still picture.
    - **Stale clips:** uploading or removing a stage's picture or video drops that stage's clip (the file is kept, being shared), and editing a stage's words makes its clip stale like its picture.
  - **Once per screen:** each screen remembers the reveals it has shown in `sessionStorage`, so a refresh or a reconnect doesn't replay them.
  - **Reduced motion:** the pan stops under `prefers-reduced-motion`.
  - **Uploaded videos** (step 2, below) play in place of the picture and the read-out text. AI video clips are step 3 of #110.
- **A room's own pictures, videos and sounds** (#110 step 2, `EscapeMediaEndpoints`):
  - **Stored like the AI's pictures.** Each is a `ScenarioMedia` row for `escape:{room id}` under an `EscapeArt` key: `cover`, `intro-video`, `ambience`, and per stage `stage:{id}`, `stage-video:{id}` and `ambience:{id}`. So an uploaded cover shows on the shelf, the TV, the phones and the recap with nothing else to change, and `MediaWorker` never paints over it (it only fills empty keys).
  - **Who:** the owner of a room, or the admin. Built-in rooms only the admin, and then every host's games get it. Anyone else gets a 404, like the editor. Changes apply at once, and `PartyRuntime.RefreshAsync` updates the screens of any party playing the room.
  - **Checked by the bytes**, never by the file's name or the type the browser claims (`MediaFormats`). Pictures (10 MB) are re-encoded by `PhotoProcessing` at up to 1920 px, which drops hidden details such as where a phone photo was taken. Videos (MP4, MOV or WebM, `Media:MaxVideoMb`, 100 MB) and sounds (MP3, M4A, OGG, WAV or WebM, 20 MB) are kept as they are. The editor also checks that the browser can play a file before sending it.
  - **The body is the file**, not a form. It's copied to a temporary file as it arrives, counting the bytes, so a large video never sits in memory and a body that lies about its length is still stopped. The endpoint raises Kestrel's 30 MB request limit for itself only. A raw body also isn't something another website can send with the host's cookie, as it could a form.
  - **Allowance:** each host can upload `Media:UploadQuotaMb` (2 GB) in all, counted by `MediaAsset.OwnerUserId`; the admin has no limit. A file being replaced doesn't count.
  - **Shared files:** a copy of a room starts with the original's rows, so they share files. `MediaService.DeleteUnusedUploadsAsync` deletes an upload only when no row points at it, and never deletes what the AI made (it's cached and shared). Replacing or removing media, deleting a room and deleting an account all go through it.
  - **Editing a room** forgets the AI pictures whose words changed, but keeps the host's uploads, unless their stage is gone.
  - **Never early:** the view carries the intro video, the current stage's video, and the current stage's (else the room's) sound. A later stage's are never sent, and `PrivacyTests` checks it for every stage of every room.
  - **On the TV:** `RoomReveal` plays an uploaded intro or stage video in place of the picture and the read-out text, with the background sound turned down under it. If the browser won't start it with sound, `CuePlayer` plays it muted rather than not at all. An uploaded background sound loops through `Atmosphere` in place of the made-up one, under the same volume and sound switch, and the stingers still play on top. Phones only show the pictures.
- **Finale:** doors swing open on an escape, and bars drop when the group is trapped. It uses movement only, never flashing, and nothing moves under `prefers-reduced-motion`. The results, the ranking and the game master's captioned last line stay on screen.

**The recap and share card** (#111):
- **What it holds.** `EscapeProjector.Recap` builds an `EscapeRecapView` from the saved state once the game is over:
  - the result: time, time to spare, hints and score;
  - the team with their photos, and each player's count of puzzles opened;
  - the timeline, worked out from `Solved` (`PuzzleId`, `SolvedBy`, `At`): a stage opens when the stage before it is cleared, and is cleared by its last puzzle;
  - a few highlights: most puzzles opened, first breakthrough, fastest stage, no hints, a photo finish;
  - the game master's latest lines.
- **It never spoils the room.** A shared recap can reach friends who will play the room next. So it carries no answers, prompts, hints, solved texts (a generated puzzle writes its answer into those) or clue pieces, and only the stages the group reached. Puzzle titles are fine: the TV listed them.
  - **Tested:** `RecapTests` finishes every room at every length, once escaped with a hint taken and once trapped, and searches the recap's decoded text for all of those.
  - **Why decoded:** the JSON writer escapes characters such as a curly apostrophe, so searching the raw JSON could miss a leak. `ViewText.Decoded` does this, and the live screens' `PrivacyTests` now use it too.
- **Sharing works like the mystery's** (`RecapEndpoints.cs`). Share and unshare only set `Party.RecapSlug`, for every game, and the link depends on the game: `/escape/recap/{slug}`. Other details:
  - The host previews it at `GET /api/parties/{code}/escape-recap`.
  - The public page reads `GET /api/escape-recap/{slug}`, sent with `noindex`.
  - **Rank:** the leaderboard place is counted when the page opens, on the board the game was played on: room, length, difficulty and edition, plus the day for a daily challenge. It uses `EscapeResults.RankOfPartyAsync`, and the leaderboard shares its counting rule (`RankInAsync`).
  - **Scoring:** time and score come from `EscapeEngine.ElapsedSeconds`/`Score`, the same functions that record the leaderboard row, so the two can't disagree.
  - **A deleted room** (an AI room its host deleted) has no recap, because the state alone doesn't hold the room's text.
- **Link previews.** Chat apps read a page's Open Graph tags and never run its JavaScript. So `GET /escape/recap/{slug}` serves `index.html` with the tags written in: the result as the title, the team as the description, the cover as the picture. Every value is HTML-encoded, since guests type their own names. An unknown link gets the plain app, which says the recap isn't available.
- **The share card** (`escape/shareCard.ts`) is a 1080×1350 PNG drawn on a `<canvas>` **in the browser**:
  - **Why the browser:** it already has the site's fonts, which the server's image lacks, and a phone's share sheet takes a picture file directly (`navigator.share({ files })`). Where files can't be shared (most computers), it downloads instead.
  - **Why the canvas can be saved:** the cover comes from the same site, so the canvas isn't "tainted" and can be exported.
  - **Where it appears:** the host's recap panel on the TV (`RecapShare`, shared with the mystery), and the public recap page, so players can share it too.

**Rooms written by AI** (`EscapeRoomGenerator` in `ButlerDidIt.Ai`, run as a `GenerationKind.EscapeRoom` job by `GenerationWorker`):
- **Writing.** The Storyteller (`TASK: escape-room-write`) writes the whole room as JSON in the same format as `content/escape/`. It writes the story, the riddles, the items and the game master, and it chooses which proven templates (`digitFacts`, `colorDigits`, `wordSequence`) fill the code and password slots. **It never writes a code:** those come from the generator and the seed, so they're correct by construction and shuffled every game like any other room.
- **Checks, with repairs.** Each draft is normalised: the server sets the id, rating, clock, hint penalty and player range, and strips variants. It then goes through `EscapeRoomGenerator.ShapeErrors` and `EscapeRoomValidator`. The shape rules are: 2–4 stages, 5–10 puzzles, at least two generators, a riddle and a `use` puzzle, every code from a generator, and no riddle that gives its own answer away. The validator adds its 200-seed play-through. Problems go back to the model, up to three repairs.
- **The blind tester.** `EscapeRoomSolver` (Inspector, `TASK: escape-room-solve`) sees each riddle the way the group would: its prompt and every clue piece, numbered, never the answers, the hints or the model's puzzle ids. A missed riddle gets one repair turn, then the room is kept with a warning.
- **Neutral ids.** The model names puzzles after what they are ("echo-riddle"), and puzzle ids reach the browsers. So once a room passes, `Anonymize` renames them `puzzle-1`, `puzzle-2`… This runs last, so repair turns can still quote the model's own ids back to it.
- **Storage and access.** A room is saved as an `EscapeRoomEntity` (jsonb) for its host only after it has passed.
  - `EscapeCatalog` merges the file rooms with the DB rooms. `FindAsync` is for loading a party (guests of any host), and it caches the parsed room because it never changes. `FindForHostAsync` is for starting a party, and it always asks the DB for the owner, so a deleted room can't be started from another server's cache. `OwnedAsync` builds the host's shelf.
  - Only the owner sees a room on the shelf (`mine: true`), starts parties with it, edits it or deletes it. Its results and leaderboards stay after a delete.

**The room editor** (#113, `EscapeEditorEndpoints.cs`, `/escape/rooms/:id`). It's the escape rooms' version of the mystery editor.
- **Who edits what.**
  - A host edits their own rooms: the ones the AI wrote for them, and their copies.
  - **Any host can copy any room**, a built-in one included, to change a riddle or put their family's names in. The copy is a record `with` a new id, a "(copy)" title and edition 1, so every other setting carries over. It's marked `CopiedFrom`, and it shares the original's pictures.
  - Built-in rooms are never edited in place: they're read from `content/escape` at every start.
- **Answers stay out of sight.** The editor shows every answer only after a "Spoilers!" warning. Generated codes are never written in a room, so they stay a surprise.
- **Finding and final locks** (#134, #143). Each puzzle has a "How the group finds it" choice (`revealedBy`). A final lock has a marks editor instead: tap a mark to remove it, or type a new one. It refuses a mark with a digit, a long one or a repeat (the validator's rule), says when the stage has more puzzles than marks, and offers the standard set (`DEFAULT_MARKS`, mirroring `FinalLocks.DefaultMarks`).
- **Checked like a shipped room.**
  - A room is saved only when `EscapeRoomValidator` proves it can still be escaped at every length and difficulty over all 200 puzzle sets.
  - The full check takes a second or two, so checking as you type uses 12 (`Validate(room, seeds)`), and saving runs the full one.
  - A refused save is a problem whose message is the first error, with the whole list attached.
  - Limits: 200,000 characters, 6 stages, 30 puzzles. The AI-only shape rules don't apply to a host's edits.
- **A room in play waits.** Saving is refused while a party is in the lobby or playing it, as the mystery editor does.
- **Editions.** The server sets the edition, never the document.
  - A change that alters how the room plays starts a new edition, so its leaderboards start fresh. That's anything but the title, synopsis, intro, endings, look, sound, seasons, game master and the stages' names and descriptions.
  - A reworded story keeps the old edition, and its leaderboards.
- **Pictures.**
  - **Stale pictures:** the keys whose `EscapeMediaPlan` prompt changed (or whose stage went) are forgotten, so only those are painted again.
  - **Tidy documents:** documents are written without the room's read-only properties and nulls.
- **Every server sees an edit.**
  - The catalog caches each database room with its `UpdatedAt`. Party loads check that time with one small query, and re-read the document only after an edit.
  - An edit saved on another server therefore reaches this one's next command; `EscapeEditorTests` checks this, and fails with the old "cached for ever" rule.
  - A deleted room is now gone on every server at once.

### Parlor games

Quick games for the whole room (#156). One party is a whole **evening**: people join once, and each round is one game, picked on the TV. So there's one `GameKind` for all of them, and the lobby, latecomers, rounds and scores are written once. A new game adds its rules and its screens; [Parlor games](parlor-games.md) says how.

- **The engine** (`ButlerDidIt.Parlor`) is pure, like the others: `ParlorEngine.Apply(state, decks, command)`. `ParlorState` holds the players with their scores, the round's number, the prompts already used, and each game's current round in its own property (`Relay` for Doodle Relay, `Flock` for Flock Together, `Blend` for Blend In, `Slip` for Slip-Up, `Butler` for Mind the Butler, `Blackjack`, `Poker`, `Ring` for Ring for Service, `Wit` for Best Served Witty, `House` for Nobody Leaves This House, `Pinch` for A Pinch of Truth, `Between` for Somewhere Between, `Eights` for Crazy Eights, `Cheat`). Only one is ever set. Every round is an `IParlorRound`, which says what the evening needs to know whichever game it is: who's in it, whether people are working against its clock, and whether it's over.
- **How it goes, before the clock starts** (`HowItGoes`, #191). A game nobody has played tonight is explained first, on the TV and on every phone. The cards are dealt when everybody has tapped "Got it", or when the host starts anyway.
  - **The round isn't dealt until then** (`ParlorState.Rules`), so no screen has a question to peek at, and the time for it hasn't begun.
  - **Once per evening and per game** (`Explained`). A second round starts at once.
  - **Only the TV asks for it** (`Explain`). To the engine it's a choice like the others, so a test that plays twenty rounds of a game doesn't have to read it first.
- **Who picks what's next** (`WhatsNext`, #196) is up to the host (`NextBy`): they do it themselves, everybody votes, or there's a programme for the evening. Whatever comes out of it, the host still starts the round and can start something else, so nobody is ever stuck with a vote.
  - **Three hearts each.** With one, a room of six ends up with six games. What everybody quite likes wins over what one person loves. Nobody sees a heart before the count, only who has voted, and then only how many each game got.
  - **The last vote counts it,** except before the first game: whoever votes first would decide for everybody who's still at the door. There the host counts.
  - **When it's close, what hasn't been played for the longest wins.** So a vote can't get stuck on one game.
  - **A programme is built from about how long a round takes** (`MinutesFor`), which comes from playing them, and from two words about each game in `ParlorGames`: its `Mood`, so two drawing games don't follow each other, and `BreaksTheIce`, for the first one. Changing the time plans only what's still to come.
- **Going on without somebody** (`SitOut`, #188) takes one player out of the round and leaves them in the evening, with their points. To a game it's the same as somebody leaving, so each one already knew what to do. A round can start without them as well (`Without`). `SitOutTests` does it at every moment of every game, and plays each to the end.
- **Doodle Relay** (`DoodleRelay`): a pad per player. In step `s`, pad `i` is with player `i + s − 1`, so nobody gets the same pad twice, for as many steps as there are players (8 at most).
  - **What a player does follows from the last page with anything on it,** not from the step: words are drawn, a drawing is guessed. So a blank page (time ran out, the phone slept, the player left) never breaks the chain; the next player works from the page before.
  - **A step closes** when everyone has handed in, or `Grace` (4 seconds) after its time is up. Phones hand in what they have when they see the time run out, and the grace lets that arrive. Without a clock, the host's **Call time** does the same.
  - **Stars say who did well** (#174). Every right guess is a star for whoever guessed it and one for whoever drew it, and each pad's favorite page is a star for whoever made it. At the end of the round the stars become places, as in the other games, and a table shows where each came from.
  - **A guess is measured against the words its drawing was made from,** not against the phrase the pad began with. Somebody who recognizes a whale in a drawing of a whale is right, even if the phrase got lost two pages earlier.
  - **People decide what's close enough.** The same words (`LooseText.SameThing`) count by themselves. About the rest everyone votes, except whoever guessed or drew it: a yes is a star for both of them. With three players that leaves one neutral judge. Half the votes are enough, and screens say who still has to vote, never what anyone voted.
  - **Counting has its own command** (`CountGuesses`), for a host who won't wait for the last vote. If "Next pad" did both, a double tap would skip the result.
  - **Every tap says what it's about** (round and step, or pad and page). Phones, the TV and the clock race each other, so a tap that comes too late changes nothing and isn't an error.
- **Flock Together** (`FlockTogether`, #157): six questions a round, and everyone wants to say what most people say.
  - **The same answer** is a rule (`LooseText.SameThing`): capitals, punctuation, spaces, a leading article and a plural don't matter. It doesn't guess at meaning. "Puppy" and "dog" are the host's call, so between the answers and the count they can put flocks together, take them apart, or hide one.
  - **Counting** is a step of its own, so nothing is scored while the host is still sorting. Everyone in the biggest flock of two or more earns a feather, and so does every flock tied for it. The only one alone with their answer gets the Odd Duck from whoever had it.
  - **Feathers become places** at the end of the round (3, 2 and 1 points, shared on ties; none for the duck's holder), so a round of any game counts about as much toward the evening.
- **Blend In** (`BlendIn`, #158): everyone knows the secret word on the board except the impostor. One clue each in turn (twice round with five players or fewer), then a vote.
  - **Caught means more votes than anyone else.** On a tie the room couldn't agree, so the impostor gets away. A caught impostor has one try at the word.
  - **A refused clue can't depend on the secret.** "That's on the board" is said about every word on it, to everybody. If it only refused the secret word, the impostor could type words until one was refused.
  - **Anyone can be the impostor,** the first to speak included. It's harder for them, but a rule against it would tell the room that the first speaker is safe.
  - **If the impostor leaves** before the vote, or fewer than three players are left, the round is called off and nobody scores.
- **Slip-Up** (`SlipUp`, #159): two teams take turns describing phrases; with three players, the parts of describer, guesser and buzzer go round all six ways instead.
  - **The clock can stand still.** A buzz takes what's left off the deadline and keeps it in `Left`. Settling it makes a new deadline from that, so an argument costs nobody any time. `NextDueAt` is null meanwhile, so the ticker leaves it alone.
  - **Nobody judges alone.** Whoever described can own up, whoever buzzed can take it back, and the host settles the rest. A false alarm gives the describer 5 seconds more, so buzzing at everything doesn't pay.
  - **Taps say which phrase they're about,** as well as the round and turn: a buzz that arrives just after "They got it" is about the phrase before, and changes nothing.
  - **Its own `Grace`** is 1 second, not 4. Nothing is handed in when time runs out, so it only has to let a tap made in time arrive.
- **Mind the Butler** (`MindTheButler`, #166): twenty doors with a word on each. A clue-giver in each team knows what's behind them, and gives one word and a number; the others open doors. The first team to find all of its own wins, and the butler's door loses at once.
  - **With two or three players, everyone is a side of their own** (`Together`). Each knows a few doors and gives clues about them, and the others open them, against a number of clues instead of another team. So "whose door is it", "who gives the clue" and "who may open" are asked the same way in both versions, and the rules are written once.
  - **Opening takes two taps:** point at a door, which everybody sees on the TV, and then open it once more than half of those who may are pointing at it. So nobody opens one by accident, or over the others' heads. Stopping works the same way: it's "door" -1.
  - **The floor plan comes with the yes.** Whoever is asked to give the clues hasn't seen anything yet, so they can still say no and guess. After that they can't: `Ready` never goes back. Who's asked goes by who has done it least tonight (`GaveClues`).
  - **Half a board at most is from the host's own deck.** With twenty words about the same vacation, every clue would fit half the board.
- **Ring for Service** (`RingForService`, #176): trivia, in two ways. **Everybody answers** (`RingStyle.Everyone`, #186) is the usual one; **first to ring** is there for whoever likes the scramble.
  - **When everybody answers, nobody can be too early.** The whole question is up at once, and the answers open when there's been time to read it (`OpensAt`: so much for every word). Before that there's nothing to tap, so smashing the button gets you nowhere.
  - **Being quick is worth something, and being slow isn't worth nothing:** 3 tips for the fastest right answer, 2 for the next, 1 for every other. One tap each, and a wrong one costs nothing.
  - **How long it took is counted on the phone,** from the moment the answers were on its screen, since whoever is far away would otherwise always be slower by their connection. The server knows when the tap got here, and takes off no more than a connection can cost (`OnTheWay`), so a phone that lies about it gains a second at most.
  - **Nobody waits for a phone that's away.** It's told as soon as everyone has answered, or when the time is up, and the host can stop waiting.
  - The rest of this is about first to ring.
  - **The server says who was first.** Commands for one party are handled one at a time, in the order they get here, so there's always exactly one winner, even when two phones ring at the same moment. A ring says how many wrong answers its phone had seen (`Try`): one that was on its way when somebody else rang isn't taken for the next chance.
  - **Every screen works out for itself how much of the question is up,** from the moment its first word went up (`AskedAt`) and the server's clock. Sending each word would be ten messages a question to every phone, and they'd never arrive in step. When somebody rings, the server does the same sum (`WordsAt`), cuts the question there, and sends only that much until their try is over.
  - **The question is on the phones too.** On a video call the shared TV is a second behind, and that would decide who rings first.
  - **Only whoever rang gets the answers,** in the order they were shuffled into, with nothing that says which is right. `RingForServiceTests` changes which one is right and checks that no screen looks different.
  - **The reading is the browser's own voice** (`useGameSounds`), with or without an AI. It costs nothing, and it has to be able to stop in the middle of a word. The butler's opening gets a few seconds more before the first question, and none once the questions have begun.
  - **Our facts are checked by people.** A model that writes a host's questions can be wrong, so the deck editor says to read them through.
- **Best Served Witty** (`BestServedWitty`, #177): a prompt, two answers, and everyone else votes.
  - **Who gets which prompt is a shuffled table.** Each prompt goes to somebody and their neighbor, so everyone gets two and never twice with the same person. The courses are shuffled again before they're served: otherwise somebody in the first one would always be in the second as well.
  - **You have a vote when there's a choice left without your own answer.** That one rule covers a pair (the other two vote), three players (everyone answers everything, and votes for one of the others) and somebody who wrote nothing.
  - **The TV never says who still has to vote,** only how many: whoever isn't on such a list wrote one of the answers. The tests swap the two writers and check that no screen but their own changes.
  - **Hiding an answer doesn't touch the votes.** The host decides what's on the TV, and the room decides what's funny.
- **Nobody Leaves This House** (`NobodyLeaves`, #178): a whodunit of fifteen minutes. A culprit (two from seven players on), an inspector, a housekeeper, and guests.
  - **First there's time to read** (`Briefing`, #187): how it goes and who wins on the TV, and your card on your phone. The first night begins when everyone has said they're ready, or when the host starts it.
  - **Every moment says what to do now,** on the TV and on the phones (`whatToDo` in `houseText.ts`). On the phones it's the same words for everybody. What's different for each part, what your tap does tonight and how to play the day, is on the card (`onTheCard`).
  - **Everyone taps a name at night, whatever their part.** In one room, a phone that's being used is a clue. So it's one command for everybody (`TapName`), the same list with the same words around it, and the engine looks up what the tap does. Guests' taps are worth something too: the TV says in the morning who they suspected most.
  - **What gives a part away is only on the card** (`SecretCard`), which is face down until it's tapped. That goes for refusals as well: the housekeeper can't sit with the same person twice in a row, and hears so in the same words as a culprit who taps the other one. The browser test compares the phones' HTML, which has to be the same but for the names.
  - **The TV says how many have tapped, and never who.** Somebody who takes longer has more to think about.
  - **On the first night nobody is locked up.** Being out before anyone has said a word is no fun, and there'd be nothing to talk about.
  - **The storm has an end** (`NightsFor`). Without one, a room that can never agree would play forever. It's one day more than it takes when nobody is kept safe and no vote is tied.
  - **Both sides have a chance at every size.** With an odd number of people upstairs the last vote falls differently than with an even one, so some tables are much easier for the guests. There the inspector starts a night later (`InspectorStartsLate`). `NobodyLeavesTests` plays 150 games at each size and checks that neither side nearly always wins. Run it after changing a rule.
  - **The privacy test swaps two people's parts,** at every moment of a game, and checks that no screen changes but their own (and the other culprit's, who knows).
  - **The news is in the deck** (`HouseDeck`): the houses, the reasons nobody can leave, and the lines for the morning. So it works without an AI, and the browser reads it. With one, the butler sets the scene. It isn't told who did it, since it might let something slip.
- **A Pinch of Truth** (`PinchOfTruth`, #179): everyone makes up an answer, and then looks for the true one.
  - **An answer is only its words until it's told.** `PinchOptionView` has no author and no `True` before that, and the privacy test makes the truth somebody's invention and back to check that no screen changes.
  - **All answers are dressed alike** (`Dressed`): a capital, one line, no full stop. The deck check wants the same of ours, without quotation marks. Otherwise the one that looks printed would be the true one.
  - **Whoever writes the truth is sent back,** also when they put it in other words: that's what a card's `also` is for. It tells them that they were right. That's worth 2, and they knew it anyway.
  - **The same idea is shared,** and whoever falls for it does so for everyone who had it.
  - **There are always four to pick from.** The deck has three false answers for each question, and the house adds them when the guests have too few ideas.
  - **Someone who leaves takes nothing off the TV.** An answer that disappears can't have been the true one.
  - **Every fact has a `source`,** or the app won't start. It's for whoever keeps the deck, and goes to no screen.
- **Somewhere Between** (`SomewhereBetween`, #180): a hidden point between two opposites, a clue for it, and everyone else's markers.
  - **All the clues are written first, at the same time.** Otherwise eleven people would watch one of them think. How many each writes depends on the table (`CluesEach`), so a round takes about as long for two as for twelve.
  - **Only whoever gave the clue knows the point,** and the markers are nobody's business until everyone has put theirs down: people would follow whoever is usually right. The privacy test moves the point and the markers, and compares every screen.
  - **The clue is worth what the others got, on average.** So it pays to be understood, and a hard clue is nobody's friend. Somebody who puts nothing down doesn't count: that says nothing about the clue.
  - **Two always have the same marks,** because one's marker is the other one's average. So they play together (`Together`), and how much of it they found decides what it's worth to both.
  - **No numbers, and no words that only one end of the line has** (`Scale.WordIn`). "Gift" is fine for "A bad gift / A great gift", and "great" isn't.
  - **How near is near is sent along** (`Near`), so that the rings on the screen are the ones that count.
  - **On the phone the line itself listens for the finger,** with a real slider behind it for keyboards and screen readers. A slider on an iPhone only moves when you hit its knob.
- **Going on from a result** (`GoOn`) is shared by the games that show one result after another. By itself with a clock, earlier when the host says so, and by any player when there's no clock (`ParlorEngine.CanGoOn`).
- **Blackjack** (`Blackjack`, #165): everyone against the house. Nobody plays against each other, so everyone bets at once and plays at once; twelve people taking turns would be a long wait.
  - **The house's second card is the one secret.** It's drawn with the others, because the house looks at it before anyone plays. The TV and the phones get the first card only, until the hand is settled.
  - **A real shoe** (#173): `Shoe` is a shuffled list of 4, 6 or 8 packs, and dealing takes the last card off it. Under a quarter full, it's shuffled again before the next hand, as a casino does. So with fewer decks it matters more what has been played. The list never leaves the server, only how many are left.
  - **No fewer than four decks,** because twelve players who split and draw could empty one or two in the middle of a hand. Should it ever happen, `Draw` shuffles everything except the cards on the table.
- **Poker** (`Poker`, #165): no-limit hold'em. The blinds go up every two hands. It's always one pack, shuffled for every hand; `PokerTests` checks that no card is ever in two places.
  - **The whole hand is decided at the deal,** the five cards on the table included. `Shown` says how many have been turned, and only those leave the server.
  - **Side pots are worked out at the end,** from what each player put in (`InPot`). Each level of all-in is a slice across everyone's chips, and only those who reached it can win it. That's simpler than keeping several pots right during the betting. What nobody matched goes back to whoever bet it.
  - **A hand's value is one number** (`PokerHands.Best`): the kind, then up to five ranks, like digits. Comparing hands is comparing numbers, and equal ones split the pot. It looks at all seven cards at once instead of trying the 21 ways to pick five; a test checks that both give the same.
  - **Someone who isn't there** can't hold up the table: their time runs out, they check or fold, and until they're back they get five seconds a turn.
- **A card night** (#196) is Blackjack or Poker for the whole evening instead of a few hands (`CardTable.Night`). It's the same round with other rules about time and people, not a second game, so the hands, the hints and the secrets are the ones already tested.
  - **People come and go.** A latecomer sits down with the next hand, and a player can step away and keep their chips. In a short game they'd wait for the next round, but this one may take two hours.
  - **Poker night** (`PokerNight`) is a tournament. The blinds go up with the clock, in levels of a tenth of the time the host picked. Going by hands, a slow table would sit there until morning. A level only changes between two hands. In the first four the doors are open: latecomers get what everybody began with, and whoever is out can come back once.
  - **When one is left with all the chips, it waits** (`IsWaiting`) for as long as somebody could still take their second chance. Otherwise one lucky first hand with two players would be the whole night.
  - **Blackjack night** (`BlackjackNight`) has no end but the host's. Points come every ten hands, for who has won the most chips in those ten and not in all. Somebody who sits down at eleven can still win the next ten. Whoever misses two bets is resting, so nobody waits for a phone on the sofa.
  - **A break stops every clock** (`TableBreak`, for all four card games) and keeps what was left on it. When everybody has stepped away from a blackjack night, it takes one by itself.
- **Crazy Eights** (`CrazyEights`, #181): ordinary cards and the traditional rules, nothing of any maker's version of it. What people have left counts against them, and the fewest wins.
  - **A turn is one card drawn at most.** Some play that you draw until something fits. On a phone that's ten taps, and everyone else waits for them.
  - **Nobody can get stuck.** When there's nothing left to draw, the pile is shuffled, and once a whole table can neither lay nor draw, the hand is over (`Stuck`).
  - **The TV says that somebody drew, never what.** `EightsPlay` has a card only when it was laid.
- **Cheat** (`Cheat`, #181): who puts what down, who doubts it, who takes the pile.
  - **There's no button for what you say.** It's always as many as you put down, of the rank that's due. So nobody can say the wrong thing by mistake, and the app always knows what was said.
  - **Nobody is told what was put down, not even the phone of whoever did it.** The server tells only once somebody has doubted it. What's in the pile is never sent at all, only how much.
  - **The last card has to survive too.** Somebody is out when nobody has doubted it, or when it was true. And after `MostTurns` a hand is over anyway: with enough suspicion it could go on all night.
  - **Everybody gets to doubt before the bots do** (`StillToSay`, `AskTheBots`). Otherwise they'd always be quicker.
- **Bots** (`Bots`, #181) have the empty chairs in the card games. They sit in the round, not in the evening: they can win a place, and the points for it go to nobody.
  - **They play by the hints.** What a hint tells a learner is what a bot does, so there's one piece of code for both. In Cheat each is in a `Mood` of its own, or they'd all doubt the same things.
  - **They can't peek.** Like hints, they get only what somebody in their chair sees (`CardHints`). `BotTests` swaps everything else, and they have to do the same.
  - **They take a moment** (`Thinks`), and the ticker that ends people's turns makes their moves. In Blackjack nobody waits for them: they play as soon as everyone has bet.
  - **Not by themselves.** A game needs at least one person, and when the last one leaves, it's called off (`ICardGame.CallOff`).
- **How long a card game goes on is up to the host** (`CardTable`, #173): a number of hands, or null to keep playing. `ICardGame.IsLastHand` is the one place that decides whether the scores come next: the number is reached, the host has called the last hand (`LastCalled`), or in Poker one player has every chip. The screens get that answer as `Last` and don't work it out again.
- **Hints for who's learning** (`CardHints`, #175): a player asks from their own phone (`CardsHint`), and gets a move and the reason for it. Nothing is saved, and nobody else sees it. The host can turn them off for a game.
  - **They're calculated, not asked from an AI.** A model can be confidently wrong about cards, and a learner couldn't tell. Blackjack has a best move for every hand, and poker's odds can be measured. It's also quick, free, and there without an AI.
  - **Blackjack** (`BlackjackHints`) works out what each move is worth on average. `CardHintTests` compares the answers with the published chart, all 300 cells, for 4, 6 and 8 decks.
  - **Poker** (`PokerHints`) plays the rest of the hand thousands of times with random cards, and weighs how often it wins against what it costs to stay in. The tests compare those numbers with a published table, and play whole games by the hints.
  - **Crazy Eights** (`EightsHints`) lays what leaves the most to follow with, and keeps an eight for when nothing else fits, or somebody is about to go out. In the tests it wins far more than its share against players who lay whatever fits.
  - **Cheat** (`CheatHints`) says how likely it is that somebody is lying. The sums alone get that wrong, because people save cards they'll need, so the numbers were measured in thousands of games and the tests check that "30 times in 100" is about that.
  - **A hint can't cheat.** The parts that think never get the round itself, only what the player sees (`PokerSeen`, `EightsSeen`, `CheatSeen`). A test changes everything that's hidden and checks that the hint stays the same.
- **Chips are only a score.** Everyone starts each game with the same number, nothing carries over to the next, and there's no way to buy, give, keep or redeem them. In some places virtual chips that people can pay for count as gambling, so keep it that way: no chips for sale, no prizes, no balance that outlives a game. Blackjack and Poker are `AdultsOnly`: the picker at a Family party leaves them out, and the engine refuses them.
- **A seed nobody can guess.** With cards to hide, the party's seed (`ParlorState.Seed`) has to be a real secret: it's 64 bits from the system's secure random numbers. With 31, a player could try every seed until one dealt the cards they can see, and then read everybody else's. For the same reason, never send a browser what `SeededRandom` puts out as it is, such as an id made from its bytes: it's made to be repeatable, not to keep a secret. The bots' ids are a hash instead (`Bots.Id`).
- **Drawings are lines, not pictures** (`Drawing`): strokes on a 1000 × 1000 page, checked by `Drawing.Problem`. They're a few KB, so they live in the party's state. That means no uploads and no files to clean up, they're sharp on any screen, and the TV can draw them again in the order they were made. The phone takes out points that don't change a line (`simplify` in `ink.ts`). The hub's message limit is 64 KB, for the largest drawing allowed.
- **Privacy is the game.** While the pads are passed, the TV gets only who's done, and a phone gets only the page it works from. Seats are listed as people joined, since the passing order would say whose drawing you're guessing. In the reveal, only the pages turned so far are sent. `DoodleRelayTests` walks a whole round and searches every screen after every page. In Flock Together the TV gets who has answered, and the answers only once the question has closed; `FlockTogetherTests` searches every screen after each answer comes in.
- **When the secret is in plain sight, searching for it proves nothing.** In Blend In the word is on the board for all to see. So `BlendInTests` asks a different question: had another word been the secret, or someone else the impostor, would this screen be any different? (Ring for Service asks it about the right answer.) It changes the state, projects it again, and compares the two for the TV, the impostor, everyone else and a latecomer. `SlipUpTests` does the same for the phrase, which only the describer and the buzzers get, `MindTheButlerTests` by swapping what's behind two closed doors, for every pair that differs, and `BlackjackTests`, `PokerTests`, `CrazyEightsTests` and `CheatTests` for the cards nobody has shown. The phone's role card is face down until tapped, and the browser test checks that two waiting phones are identical whoever holds them.
- **The host can hide a page,** an answer or a clue from every screen: guests draw and write what they like, and children may be playing. Ending the evening deletes the last round, apart from what the diary has kept of it.
- **The recap is written as the evening goes** (`Diary`, #167). A round's drawings, answers and clues are gone once the next one starts, so the moment a round is over, `ParlorEngine` notes who took the most from it, its best moments, and a few keepsakes: each pad's favorite page, the odd answers out, the best clue.
  - **Moments hold names, scores and our own cards, never what a guest wrote.** So they're always fine to show. What guests made is a `Keepsake`, which the host can leave off the page one by one. At a Family party they all start off.
  - **The page is a view like the others** (`ParlorProjector.Recap`), without seats, codes or hidden pages. `RecapTests` checks that what the host hid, or left off, isn't in it. The link's preview card says who won and nothing anyone made: chat apps keep their copy of it.
  - **It doesn't stay forever.** `GameSession.Forget` runs with the retention job: what isn't on a shared recap goes after the same number of days as the selfies, and the rest when the host stops sharing.
- **Titles** (`Awards`, #196) are handed out when the evening ends: one for everybody who played, and never the same one twice. Who won is on the scoreboard. This is about everything else.
  - **Games count what people do** (`Feats`, added up in `ParlorState.Tally` during a round and then kept in its `RoundNote`): laughs, people fooled, the biggest pot. Some of it can be read from a round when it's over. The rest has to be counted on the way, because a poker hand is gone once the next one is dealt.
  - **Only counts of what the room has seen,** never what anybody wrote, and no screen gets them before the round is over. So they can be shown, kept and read out.
  - **Everybody gets the one they're furthest ahead in,** compared with whoever is second. Simply giving "most laughs" to whoever has the most would leave one person with six titles. Whoever isn't first in anything gets one that doesn't claim anything, and can't be wrong: "Keeper of the Snacks".
- **The butler** (`EveningHost`, #168) is the evening's AI host: it opens each round, reads out its result and says good night.
  - **The engine decides what it may know.** When a round starts or ends, or the evening does, the engine adds a `HostCue` with the facts already written out: names, scores, who took the lead, and the diary's moments. `ParlorPrompts.HostLine` adds only the season's leader and the rules. So no guest's words reach the AI, which keeps them private and keeps anyone from giving it orders; the one thing guests type that does is their name, under a note that says it's information. `EveningHostTests` deals every game 20 ways and checks that the facts are the same each time. That's how it turned out that even the order of the names was a secret in Doodle Relay.
  - **It's never in the way.** `ParlorButler` writes the line while the game goes on. `EveningHost.Fits` says whether a line is still about what's on the TV, both when it arrives and every time the screen is drawn: an opening that comes after the round, or half a minute into it, or while somebody describes in Slip-Up or a question is being asked, or the answers are being read out, is dropped. During a game it's a caption that fades by itself and that taps go through.
  - **Kind by prompt, and checked anyway.** The prompt says to tease only the game, never the person or whoever came last, and at a Family party it's stricter still. A Family line also goes through the same word check as the cards, and one that fails isn't said.
  - **Its voice** is `LineRecorder`, as for the escape rooms. `useSpokenLines` plays each new line once, and stops it when it's muted or no longer fits.
- **Seasons** (`ParlorSeasons`, #167) add up the scores of a group that meets again.
  - **One row per player per evening** (`SeasonResults`), written by `ParlorSession.OnSaving` in the same save that ends the evening. The standings are always a sum over those rows, never a running total. So an evening can be moved to another group, taken out again, or have a name put right, and the totals can't drift.
  - **A name is all there is to know someone by,** since guests have no accounts. `Season.Key` ignores capitals and stray spaces; anything more is the host's to say, on My seasons, where giving two players one name makes them one. Within an evening a name can be taken only once, for the same reason.
  - **The engine doesn't know the standings.** They're read when the party is loaded (`ParlorModule.LoadAsync`) and handed to the projector, which adds tonight's scores for the screens. The party's state has only the season's id.
  - **A new season only raises a number.** Each row keeps the number it was played in, so earlier seasons and their winners are still there to add up.
  - **Records** (`Records`, #196) come from the same rows: `SeasonResults.Feats` has what somebody did that evening, and the best of all of them is worked out when it's needed. So taking out an evening or putting a name right corrects the records too. They go through every season of the group: a new one starts the points again, not what people have done.
  - **That column is a JSON document,** not a column for each thing that's counted. A new game brings new things to count, and that shouldn't need a migration. Their ids are what's saved, so they never change.
  - **Nothing is a record on the first evening,** or everything would be. After that a record is news once, in the round that broke it. Everybody's own bests are only on their own phone.
- **A host's own deck** (`PersonalDeck`, #164) has cards for every game in one document. They're dealt before ours, and ours carry on when they run out, so a deck of three cards is fine.
  - **The party holds a copy** (`ParlorState.Deck`), not the deck's id. That keeps the engine pure, and changing or deleting a deck never reaches an evening that's playing it. The copy goes when the evening ends.
  - **Written by the Storyteller** (`ParlorDeckWriter`, `TASK: parlor-deck-write`, a `GenerationKind.ParlorDeck` job). `PersonalDeck.Tidied` throws out what can't be played (too long, twice, a board short of words, not for children) and keeps the rest; only what's missing is asked for again. So one bad line never costs a whole deck, and a second try never loses good cards. A deck that stays a little short is saved with a note: our cards fill in anyway.
  - **Written by hand** it's checked by `Problems()` instead, which says what to put right and changes nothing. There's no Family word check on a host's own typing: it's their family.
  - **An Adults deck never reaches a Family party.** The engine refuses it, whichever way it arrives.
  - **Only its owner can reach it.** `/api/parlor-decks` and the hub's `ParlorUseDeck` look it up by id *and* owner, so somebody else's reads the same as one that doesn't exist. The TV gets its title and nothing else.
- **Not the same cards next time.** `ParlorState.UsedPrompts` starts an evening with what this host's parties have had of our cards, the longest ago first, so new ones are dealt first, and then the oldest. `ParlorSession.OnSaving` adds a `SeenCards` row for every card dealt, in the same save as the round, so the two can't disagree. It only ever adds: two parties of one host dealing at once can't trip over each other, and the latest row per card is the one that counts. Cards from a host's own deck aren't recorded: they're theirs to play as often as they like.
- **Access:** parlor games are a plan of their own (`GameAccess.Parlor`), or part of the bundle of every game. The `ParlorAccess` migration gave them to everyone who had both of the other games.
