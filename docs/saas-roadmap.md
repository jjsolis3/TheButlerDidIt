# Roadmap: running The Butler Did It as a paid service

This plan turns the site from "my server, my friends" into a service many hosts and families can pay for. It covers who can get an account, paying for mysteries, escape rooms or both, an escape room front door, and proper account and settings pages. Each step names the code it builds on and says why it's shaped that way. Tracking issue: #96.

## The one idea everything hangs on

Keep **who you are** separate from **what you may do**.

```
 Account (identity)            Plan (what you paid for)          Gates (server-side)
 ───────────────────           ─────────────────────────         ──────────────────────────────
 AppUser: email, password ──►  Subscription: plan, status   ──►  Entitlements: games you may start,
 made by sign-up or invite     made by Stripe, a comp grant,     AI budget, AI writing on/off
                               a trial or an invite                    │
                                                                       ▼
                                                    POST /api/parties           (mystery)
                                                    POST /api/parties/escape    (escape room)
                                                    POST …/generate             (AI writing)
```

**Why not "pay to register"?** It's tempting to make payment the price of an account, but every SaaS ends up separating them, for good reasons:

- **A payment needs someone to belong to.** Stripe attaches a subscription to a customer, and the customer to your user id. Creating the account first gives the payment a home.
- **Subscriptions lapse.** A card expires and the renewal fails. The host should keep their account, custom mysteries, AI-written rooms and recaps, and just be unable to *start* a new game until they renew. Deleting or locking the account would punish a bank error.
- **Trials, gifts and family.** "Free for my sister", "a week's trial" and "a year for beta testers" are all grants of access to an existing account. They aren't separate kinds of sign-up.
- **One place to check.** The code asks "may this host start an escape room?" in one place. It never asks "which plan is this?", so prices and bundles can change without a code change.

**What is never gated:** guests (they never pay and never need an account), joining a party, a party that's already been created (a failed renewal must not stop a game mid-evening), recaps, and the host's own content. Only *starting something new* is gated.

## Where the code already helps

| Need | Already there |
|---|---|
| A single place to check before any game starts | Every create endpoint runs the `AuthEndpoints.RequireConfirmedHost` endpoint filter. A `RequireGame(GameKind)` filter goes right next to it. |
| Knowing which game a request is for | `GameKind` (`Mystery`, `EscapeRoom`), architecture §14. An entitlement is "may start this `GameKind`". |
| Limiting the expensive part | `DbAiBudget` caps each host's monthly AI spend, and AI usage is logged per host. A plan sets the budget instead of the one global `Ai:MonthlyBudgetUsd`. |
| Keeping hosts apart | Parties, mysteries and rooms are owned by `HostUserId` / `OwnerUserId`. Guests need a seat token. Joins and sign-ups are rate-limited. |
| Many families at once | Per-party locks, Redis backplane, Postgres advisory locks, S3 media, keys in the database (architecture §13). |
| Closing sign-ups | `ALLOW_REGISTRATION=false` (`Auth:AllowRegistration`). Step 1 makes the sign-in page respect it; step 7 adds a switch on the admin hub. |

So the platform doesn't need re-architecting. It needs an access layer and the pages around it.

## The steps

They're ordered so each is useful on its own and later steps build on earlier ones.

### 1. Close sign-ups properly (done in the roadmap PR)

`ALLOW_REGISTRATION=false` already made the server refuse new accounts, but the sign-in page still offered "Create an account", which then failed. `GET /api/auth/options` now reports sign-up as open only while it would work (always on a brand-new server, so the admin can create the first account), and the sign-in page hides the link otherwise.

**Do this today if you don't want strangers signing up:** choose **Invites only** on **Admin hub → Sign-ups** (or, in Coolify, set `ALLOW_REGISTRATION=false` and redeploy).

### 2. Invite-only sign-ups (#97, done)

With `ALLOW_REGISTRATION=false` the site is invite-only. The admin makes an invite link on the Hosts page and sends it by text or chat, or has the site email it. The link works once, expires after 1 to 30 days, and can be limited to one email address.

- **Stored like seat tokens:** only a SHA-256 hash of the token is kept, so a database leak doesn't leak working invites.
- **Used up in the same transaction that creates the user**, so one link can't make two accounts if it's clicked twice.
- **Two modes, not three.** The plan was `Open`, `InviteOnly` and `Closed`. But "closed even to invites" only blocks an admin from their own invites, so the existing switch stays: open, or invite-only.
- **Plan grants came with plans** (step 5): an invite says which games the account gets, in any mix, and whether they're a free trial or free for good (#189, #194).

### 3. Account hub (#98, done)

A header menu on every page (Your account, Your parties, My mysteries, admin pages, Sign out) and an `/account` page. Settings will join the menu with step 7. The page has:

- **Profile:** name, email (changed only after a confirmation link to the new address), password, and "Sign out everywhere". These are ASP.NET Core Identity's `GenerateChangeEmailTokenAsync`, `ChangePasswordAsync` and `UpdateSecurityStampAsync`.
- **What you've made:** counts with links to your parties, your mysteries and the rooms the AI wrote for you, and your number of escapes. The lists themselves stay where you use them ("Your parties" on the home page).
- **Usage:** parties this month and AI spend against your budget.
- **Plan & billing:** the plan and its state; with payments on (step 6), the plans for sale and **Manage billing**.
- **Your data:** download it; delete your account.

**Why `/api/account/*` takes no user id:** every endpoint acts on the signed-in user, so there's nothing to change in a request to reach someone else's account.

### 4. Escape room front door (#99, done)

Escape rooms used to be only inside `/host/new?game=escape`, behind sign-in, so a visitor couldn't see them at all.

- **`/`** is the front door for both games: "I have a party code" and two big cards, **Murder Mystery** (`/mystery`) and **Escape Room** (`/escape`), each in its game's own colours. "Your parties" stays here, marked Mystery or Escape room. (A third card, for the parlor games at `/parlor`, came with #194.)
- **`/mystery`** has the old home page: the hero and the themes.
- **`/escape`** has its own colours and copy:
  - "How it works" in three steps;
  - the room shelf, with Adults / Family and Halloween chips, and filters for how many players and how long;
  - each room's cover picture (or a backdrop in its mood) and best time;
  - each room's leaderboards (today's challenge and all time), loaded only when opened.
- **Difficulty isn't a shelf filter:** it's not a property of a room. Every room plays on Easy, Normal or Hard, chosen when hosting.
- **Everything shown comes from public endpoints** (`GET /api/escape-rooms`, the leaderboards), which return no puzzles and no answers.
- **"Host this room"** goes to `/host/new?game=escape&room=…`, through sign-in for a visitor and back to the same room.
- **A printable sheet**, `/how-to-play/escape`, explains escape rooms the way `/how-to-play` explains the mysteries.

### 5. Plans and entitlements, granted by hand (#100, done)

This is the heart of "pay for murder, escape, or both".

**The owner's decisions:**
- New hosts get a **14-day free trial of both games**.
- Hosts who already had accounts keep **both games free, for good**.
- A one-off **party pass** will be sold too.

**As built:**
- **Access is a set of grants** (`AccessGrants`): trial, comp (free access), pass and subscription, each with its games and dates.
  - A host's access is every grant in effect put together.
  - This replaced the one-row-per-host `SubscriptionEntity` first sketched here, because a trial, a pass and a subscription can overlap.
  - Stripe (#101, step 6) writes `Subscription` and `Pass` grants.
- **The check:** a `RequireGame(GameKind)` endpoint filter on the four create endpoints. The admin always passes.
- **The admin gives or removes free access** on the Hosts page, and an invite can carry it instead of the trial. It can be to some of the games only (#189), and so can an invite's trial (#194).
- **`/api/auth/me` carries the host's access.** The host page says what's locked, and the account page shows the plan. As everywhere else in this app, the page only displays the answer; the server enforces it.
- **The AI budget per plan** is still one budget for every host; a budget per plan is a follow-up to step 6 (#147).

**Why before payments?** Stripe is just one *source* of access. Hand grants, invites and trials are others. Building the check first means:

- every source feeds the same gate;
- the gating can be tested with no payment provider at all;
- you can run a paid beta by hand before wiring up Stripe.

**Plans to start with:** Mysteries, Escape Rooms, and Both (at a discount), monthly or yearly. Party games are seasonal (Halloween, holidays), so a one-off "party pass" (say, 72 hours of one game) is worth considering later. Stripe sells one-off passes as easily as subscriptions.

**Households, later.** One subscription belongs to one host for now. If families want several hosts on one plan, add a `Household` with members and move the subscription onto it. Because every check goes through `Entitlements`, only that service changes.

### 6. Billing with Stripe (#101, done)

How to set it up: "Payments with Stripe" in [deploy-coolify.md](deploy-coolify.md). How it's built: "Payments" in [architecture.md](architecture.md).

- **Checkout** is Stripe's hosted payment page. Card numbers never reach this server, which keeps PCI compliance to the simplest level.
- **Customer Portal** is Stripe's hosted page for changing card, switching plan, cancelling and invoices, so there are no billing screens to build. Hosts reach it with **Manage billing** on their account page.
- **What's sold:** subscriptions to murder mysteries, escape rooms, parlor games or all of them, monthly or yearly, and a one-off party pass (72 hours by default). Each is a Stripe price id in the server's settings; a plan without one isn't sold, and the amounts are read from Stripe.
- **Stripe's word is the truth, read fresh.** The "payment succeeded" redirect is just a page the browser visits, and anyone can visit it. Access changes only from what Stripe says when asked. The webhook handler (`POST /api/billing/webhook`):
  - verifies the `Stripe-Signature` header, so a forged call is refused;
  - records each event id, because Stripe retries and a retried event must count once;
  - re-reads the customer's subscriptions from Stripe, because events can arrive out of order.

  The success page says "Confirming your payment…" and asks the server to check with Stripe, so the plan shows at once even before the webhook lands.
- **Grace period:** a `PastDue` host keeps access for `Billing:GraceDays` (7) while Stripe retries the card. A renewal whose webhook went missing is checked with Stripe before a host is told no.
- **Free trial first:** subscribing during the trial is free until the trial ends.
- **Behind an interface:** like `IEmailSender` and `IMediaStore`, billing sits behind an `IBillingProvider` with a fake for tests. If handling sales tax or VAT yourself becomes a burden, a *Merchant of Record* (Paddle, Lemon Squeezy) sells on your behalf and handles tax, and switching to one changes one class. Stripe Tax can be switched on meanwhile (`Billing:AutomaticTax`).
- **Several servers:** the sync is idempotent and takes a per-customer lock across servers, so any server can receive any webhook.
- **Leaving:** deleting an account cancels its subscription first.
- **Follow-ups** (#147): an AI budget per plan, and refunds that end a pass at once (today a refunded pass simply runs out).

### 7. Settings and admin hubs (#102)

- **`/settings`** ("Party settings", every host; built): the defaults the create-party pages start from.
  - **What it covers:** which game the page opens on, and for each game the party mode, the shelf and the AI. Mysteries add the tone, drinking prompts and "rewrite Surprise me". Escape rooms add the length, the difficulty and fresh puzzles or today's challenge. Parlor games (#194) add how long everyone gets, who answers in Ring for Service, and the card games' hands, decks and hints, which are also what the TV starts from before each round.
  - **Saving them:** the host page has a "Save these as my usual settings" link that saves the current choices for that game.
  - **Links still win:** a link that names a room, length or difficulty, such as "Play this room again", overrides the saved settings.
  - **Storage:** `AppUser.Preferences` is one jsonb document (`HostPreferences`), read and written whole, so a new setting needs no migration. The server checks every value (a Family tone on the Family shelf, 30/45/60 minutes), and the data export includes them.
  - **Not included:** the TV's sound switch stays on each device, because it belongs to the TV, not the host.
- **`/admin`** ("Admin hub", admin only; built): one frame with six tabs.
  - **Overview:** hosts (new this week, active this month), plans, parties this week and games under way now, games played per week, AI spend this month, ratings and votes, and a checklist of the server's setup (email, media, servers, AI).
  - **Games:** every mystery, room and parlor game with plays, rating, solve rate and votes. It flags the ones that need a look and links to their insights.
  - **Hosts:** today's page, with search, a plan filter, and when each host joined and last hosted.
  - **Sign-ups:** a switch between "anyone" and "invites only", stored in the database (`SiteSettings`) so it needs no redeploy and overrides `Auth:AllowRegistration`; the invites are below it.
  - **AI:** today's page.
  - **Plans & billing** (#101): whether payments work (keys, webhooks, the last webhook), each plan's price as Stripe has it with anything wrong with it, and every subscription and pass with a link to the Stripe dashboard and a Sync button.

### 8. Ready for paying customers (#103, built)

- **An isolation test suite** (`IsolationTests`): host B, an ordinary host, tries everything against host A's parties, guests, kits, mysteries, rooms, files, AI spending, payments and account, over HTTP and the live connection. Two tests read the server's own list of routes, so a new endpoint must either need a sign-in or be listed as public on purpose, and every admin route must refuse an ordinary host; the hub's host controls are found by reflection. It found and fixed two things: a host could make a guest's phone at someone else's escape room show "you were removed", and a host's own room's leaderboard could be read by anyone with its id.
- **Terms, Privacy Policy and Refund Policy** (`/terms`, `/privacy`, `/refunds`): starter drafts in `content/legal` for US customers, with a full refund within 14 days of a payment if no game was started with it. The server fills in the owner's details and everything that must match the site (lengths, retention, the outside services actually used). Linked from every page, at sign-up (the moment of agreement is recorded), next to the plans and on Stripe's payment page. To be reviewed by a lawyer; the admin hub says until then.
- **Monitoring:** OpenTelemetry (errors, traces, metrics and logs to any OTLP service, without visitors' IP addresses), uptime checks on `/healthz`, and the admin alerted by email and on the overview when AI spending or failed payments jump.
- **Backups** are restored into a scratch database and checked after every nightly dump, with an optional "OK"/"failed" address to call (e.g. Healthchecks.io). **Email:** the guide covers a transactional provider with SPF, DKIM and DMARC, and Stripe's own receipts.
- **Bots:** Cloudflare Turnstile on the sign-up form, once its keys are set, alongside the rate limit and email confirmation.

## Open questions for the owner

- **Prices**, and whether to offer a free tier, a trial, or a one-off party pass.
- **Branding:** does "The Butler Did It" stay the umbrella name for escape rooms too, or does the escape side get its own name under it?
- **Who you'll sell to first:** US-only, decided (#103): Stripe plus Stripe Tax. International would mean a Merchant of Record, which handles VAT for you.
