// TypeScript mirrors of the C# view records in ButlerDidIt.Game/Engine/Views.cs.
// The server sends camelCase property names and enum values as camelCase strings.
// If you add a field in C#, add it here too.

export type Phase = 'lobby' | 'castReveal' | 'prologue' | 'act' | 'accusation' | 'reveal' | 'goals' | 'awards' | 'finished'
export type ActStep = 'cinematic' | 'mingle'
export type CueType = 'narration' | 'image' | 'music' | 'sfx' | 'video' | 'line' | 'toast'
export type PartyMode = 'sharedScreen' | 'remote' | 'passAndPlay'
export type ContentRating = 'family' | 'mature'
/** How the AI game master plays it, within the mystery's rating. Mirrors the C# Tone enum. */
export type Tone = 'standard' | 'clean' | 'playful'
export type PartyStatus = 'lobby' | 'inProgress' | 'finished'

export interface VoiceProfile {
  accent: string
  pitch: number
  rate: number
  style: string
}

export interface ScenarioSummary {
  id: string
  themeSlug: string
  title: string
  synopsis: string
  place: string
  era: string
  settingDescription: string
  settingImage: string | null
  victimName: string
  victimDescription: string
  victimPortrait: string | null
  minPlayers: number
  maxPlayers: number
}

export interface TimerView {
  serverNow: string
  endsAt: string | null
  paused: boolean
  pausedRemainingSeconds: number | null
}

export interface CueView {
  type: CueType
  text: string | null
  src: string | null
  speaker: string | null
  speakerName: string | null
  effect: string | null
  voice: VoiceProfile | null
  /** For toasts: the non-alcoholic version */
  alternative: string | null
}

export interface CastMember {
  characterId: string
  name: string
  title: string
  pronouns: string
  publicBio: string
  costumeTips: string
  portrait: string | null
  required: boolean
  playedBy: string | null
  isNpc: boolean
  voice: VoiceProfile
}

export interface PlayerSummary {
  seatId: string
  name: string
  characterId: string | null
  isHost: boolean
  isLocal: boolean
  ready: boolean
  hasAccused: boolean
  photoUrl: string | null
}

export interface PuzzleView {
  prompt: string
  hint: string
  solved: boolean
  solvedBy: string | null
  solvedText: string | null
}

export interface ClueView {
  id: string
  title: string
  text: string
  image: string | null
  act: number
  isPrivate: boolean
  sharedPublicly: boolean
  foundAmong: string | null
  puzzle: PuzzleView | null
}

export interface SecretView {
  characterId: string
  characterName: string
  text: string
}

export interface FeedItem {
  at: string
  text: string
}

export interface TimelineEntry {
  time: string
  event: string
}

export interface ScoreLine {
  seatId: string
  playerName: string
  characterName: string | null
  points: number
  breakdown: string[]
}

export interface GuessView {
  playerName: string
  characterName: string | null
  suspectId: string | null
  suspectName: string | null
  motive: string | null
  method: string | null
  correct: boolean | null
  verdict: string | null
}

/** What a step of the reveal shows. Mirrors RevealStage in RevealPlan.cs. */
export type RevealStage = 'accusation' | 'suspects' | 'killer' | 'explanation' | 'howClose'

export interface RevealView {
  step: number
  stepCount: number
  stage: RevealStage
  /** The accusations read out so far, the latest last. Once they're all out, also the guests who accused nobody. */
  guesses: GuessView[]
  /** The innocent, in the order they're crossed off. Only while the suspects are on the screen. */
  crossedOff: string[]
  murdererId: string | null
  murdererName: string | null
  motive: string | null
  method: string | null
  explanation: string[]
  timeline: TimelineEntry[]
  close: CloseView | null
  /** Empty until the goals round is over: goals are points too. */
  scores: ScoreLine[]
  /** The Inspector is still writing the verdicts. */
  verdictsPending: boolean
}

/** "How close were we?": whom each guest had in mind at the end of each act, and in the end. Ids of characters. */
export interface CloseView {
  acts: number
  rows: { playerName: string; isKiller: boolean; suspects: (string | null)[]; accused: string | null }[]
}

/** The guest whose goals are on the big screen, and how the vote is going (#184). */
export interface GoalsView {
  step: number
  stepCount: number
  seatId: string
  playerName: string
  characterId: string
  characterName: string
  isKiller: boolean
  goals: GoalView[]
  voted: number
  /** 0 when the game decided every goal by itself. */
  voters: number
}

export interface GoalView {
  text: string
  /** null while the table hasn't said anything yet. */
  done: boolean | null
  byTable: boolean
  yes: number
  no: number
  /** The game's reason, when it decided by itself. */
  why: string | null
}

export interface AwardOption {
  id: string
  title: string
}

export interface AwardResult {
  awardId: string
  title: string
  winners: string[]
  votes: number
}

export interface AwardsView {
  awards: AwardOption[]
  votesCast: number
  voters: number
  results: AwardResult[] | null
  /** Everyone on the top score shares the title. Empty until the voting closes. */
  bestDetectives: ScoreLine[]
}

export interface StageView {
  version: number
  phase: Phase
  /** Which step of the evening this is. The host's "what's next" button sends it back, so two presses never skip one. */
  moment: string
  scenario: ScenarioSummary
  actNumber: number
  actCount: number
  actTitle: string | null
  actStep: ActStep
  timer: TimerView | null
  cues: CueView[]
  prompts: string[]
  cast: CastMember[]
  players: PlayerSummary[]
  clues: ClueView[]
  revealedSecrets: SecretView[]
  pendingClues: number
  feed: FeedItem[]
  accusation: { submitted: number; total: number } | null
  reveal: RevealView | null
  goals: GoalsView | null
  awards: AwardsView | null
  ai: AiFeatures
  interrogations: InterrogationView[]
  options: { drinkingPrompts: boolean; tone: Tone }
  spotlight: SpotlightView | null
  /** "Who looks guiltiest?" totals per character, during the acts only. Never who voted for whom. */
  suspicion: SuspicionView[]
  /** The AI is writing a version of the mystery for tonight's cast; the lobby is frozen. */
  tailoring: boolean
  /** The evening has begun, and somebody who turns up now can still take over a character nobody plays. */
  lateGuestsWelcome: boolean
  /** The background track to loop now: the current act's, else the mystery's. Never a later act's; null from the reveal on */
  musicUrl: string | null
  /** The made-up background sound when there's no track: the current act's, else the mystery's (or its theme's). Silence from the reveal on */
  soundscape: Soundscape
}

export interface AiFeatures {
  npcQuestions: boolean
  questionsPerAct: number
  hints: boolean
  hintsPerAct: number
  verdicts: boolean
  voices: boolean
}

/** Pushed while an NPC's answer is still being written (the "npcTyping" hub event). */
export interface NpcTypingEvent {
  interrogationId: string
  /** The answer so far */
  text: string
}

export interface InterrogationView {
  id: string
  act: number
  askerName: string
  characterId: string
  characterName: string
  question: string
  /** null while the character is still answering */
  answer: string | null
  voice: VoiceProfile | null
  /** The answer spoken in the NPC's voice, when a Voice provider is set up */
  audioUrl: string | null
}

export interface HintView {
  id: string
  act: number
  text: string | null
}

export interface Option {
  id: string
  text: string
}

export interface DossierSecret {
  id: string
  text: string
  revealed: boolean
  /** Telling everybody loses a goal, and with it a point. */
  costsGoal: boolean
}

export interface Dossier {
  character: CastMember
  unlocked: boolean
  isMurderer: boolean
  backstory: string | null
  alibi: string | null
  /** A goal, and in words how it will be decided. */
  objectives: { text: string; rule: string }[]
  knows: string[]
  secrets: DossierSecret[]
  lockedSecrets: number
  linesThisAct: string[]
}

export interface AccusationEntry {
  suspectId: string
  motiveId: string
  methodId: string
}

/** Whose turn it is to speak: a guest's character, or one the narrator plays (isNpc). Mirrors SpotlightView in Views.cs. */
export interface SpotlightView {
  characterId: string
  characterName: string
  seatId: string | null
  playerName: string | null
  isNpc: boolean
  /** For a narrator-played character: what the narrator says for them. */
  npcLine: string | null
  /** The question card on the big screen. */
  question: string
  /** The turn's countdown (a guide, not enforced). */
  timer: TimerView
  confrontation: { accuserName: string; clueTitle: string; clueText: string } | null
}

export interface SuspicionView {
  characterId: string
  name: string
  votes: number
}

export interface PlayerView {
  version: number
  seatId: string
  name: string
  isHost: boolean
  isLocal: boolean
  ready: boolean
  dossier: Dossier | null
  myClues: ClueView[]
  accusationForm: {
    suspects: Option[]
    motives: Option[]
    methods: Option[]
    current: AccusationEntry | null
  } | null
  /** This guest's votes on the goals on the big screen: null where they haven't said. null altogether when there's nothing to vote on. */
  goalBallot: (boolean | null)[] | null
  awardBallot: {
    awards: AwardOption[]
    nominees: Option[]
    myVotes: Record<string, string>
  } | null
  /** This guest's "who looks guiltiest?" pick. */
  mySuspicion: string | null
  /** Whether this guest can still confront someone this act (once per act, while mingling). */
  canConfront: boolean
  /** For a guest who arrived after the evening began and hasn't chosen yet: the characters nobody plays. Otherwise empty. */
  openCharacters: CastMember[]
  questionsLeft: number
  hintsLeft: number
  myHints: HintView[]
  stage: StageView
}

// ---- REST types

export interface ThemePalette {
  background: string
  surface: string
  accent: string
  ink: string
}

export interface ThemeDefinition {
  slug: string
  name: string
  tagline: string
  era: string
  description: string
  palette: ThemePalette
  artStyle: string
  /** The background sound its mysteries play, unless one (or an act) names its own */
  soundscape: Soundscape
  cover: string | null
  /** Holidays the theme suits, e.g. "halloween". Drives the seasonal filter on the host's shelf. */
  seasons: string[]
  cocktails: { name: string; recipe: string; mocktail: string }[]
}

export interface ScenarioCard {
  id: string
  title: string
  synopsis: string
  minPlayers: number
  maxPlayers: number
  estimatedMinutes: number
  contentRating: ContentRating
  characterCount: number
  aiGenerated: boolean
  /** A host's own edited copy. */
  custom: boolean
  /** Versions of this story (same place, different killer). Empty when there's only one. */
  versions: VersionOption[]
  /** The admin shared it with every host. To everyone else it's like a hand-written mystery */
  shared: boolean
}

export interface ThemeCard {
  theme: ThemeDefinition
  scenarios: ScenarioCard[]
}

export interface PartyInfo {
  code: string
  scenarioId: string
  title: string
  themeSlug: string
  mode: PartyMode
  contentLevel: ContentRating
  status: PartyStatus
  createdAt: string
  scheduledFor: string | null
  playerCount: number
  maxPlayers: number
  isHost: boolean
  /** "Surprise me": the version (and so the killer) is dealt when the evening begins. Host only. */
  dealAtStart: boolean
  /** Which game the party plays; each kind has its own screens. */
  kind: GameKind
  /** Whether people can watch the TV on their own devices (#112). */
  allowSpectators: boolean
  /** Whether guests can add a costume selfie (#150): off at first for a Family party, until the host says the parents are OK */
  selfiesAllowed: boolean
  /** Whether people can still join now: in the lobby, or all evening for parlor games (#156) */
  canJoin: boolean
}

/** Someone watching the TV (#112): their token opens only the TV's view and the cheers. */
export interface WatchResponse {
  watcherId: string
  token: string
  code: string
}

export interface SpectatorView {
  id: string
  name: string
  joinedAt: string
}

/** The host's view of who's watching. */
export interface SpectatorList {
  allow: boolean
  watching: SpectatorView[]
}

/** A cheer on its way to the TV: one of the set emoji, and who sent it. */
export interface CheerEvent {
  emoji: string
  name: string
}

/** Kinds of game night. Escape rooms (#67) are on their way. */
export type GameKind = 'mystery' | 'escapeRoom' | 'parlor'

export interface SeatResponse {
  seatId: string
  token: string
  code: string
}

/** Somebody who was playing already, on a new phone (#188). */
export interface BackResponse extends SeatResponse {
  name: string
  /** They have their seat. Otherwise the host has been asked, and `token` says who's asking until there's an answer */
  in: boolean
}

export type BackAnswer = 'in' | 'waiting' | 'refused'

/** Somebody at the party, as the host sees them (#188). */
export interface PersonView {
  seatId: string
  name: string
  isHost: boolean
  /** Plays on the host's own device */
  isLocal: boolean
  online: boolean
  /** How long their phone has been away, when this list was made */
  awaySeconds: number | null
  /** Somebody on another phone says this seat is theirs, and is waiting for the host */
  wantsBack: boolean
}

export interface Me {
  id: string
  email: string
  displayName: string
  isAdmin: boolean
  emailConfirmed: boolean
  /** Which games this host may start, and the plan that gives them */
  access: AccessView
}

// ---- Plans (Plans/Access.cs). Pages check the games; the plan is only what it's called.
export type AccessPlan = 'admin' | 'free' | 'subscription' | 'pass' | 'trial' | 'trialEnded' | 'none'

/** Some of the games (#189). */
export interface GameChoice {
  mysteries: boolean
  escapeRooms: boolean
  parlor: boolean
}

export interface AccessView extends GameChoice {
  plan: AccessPlan
  /** When the plan shown ends; null when it doesn't */
  endsAt: string | null
  /** For a paid plan (#101): renewing, cancelled, a payment failed…; null otherwise */
  status: PaidStatus | null
  /** For a subscription that renews: when */
  renewsAt: string | null
  /** True when the site sells plans, so pages say "choose a plan" rather than "ask the admin" */
  payments: boolean
}

// ---- Payments (#101, Billing/*.cs)
export type PaidStatus = 'active' | 'trialing' | 'ending' | 'pastDue' | 'ended' | 'refunded'
export type BillingPlan =
  | 'mysteriesMonthly'
  | 'mysteriesYearly'
  | 'escapeRoomsMonthly'
  | 'escapeRoomsYearly'
  | 'parlorMonthly'
  | 'parlorYearly'
  /** Every game: it's called "both" from when there were two */
  | 'bothMonthly'
  | 'bothYearly'
  | 'mysteriesPass'
  | 'escapeRoomsPass'
  | 'parlorPass'
  | 'bothPass'
export type PlanKind = 'subscription' | 'pass'
export type PlanInterval = 'month' | 'year'
export type GrantKind = 'trial' | 'comp' | 'pass' | 'subscription'

export interface PlanOfferView {
  id: BillingPlan
  mysteries: boolean
  escapeRooms: boolean
  parlor: boolean
  kind: PlanKind
  interval: PlanInterval | null
  /** In the currency's smallest unit (cents) */
  amount: number | null
  currency: string | null
}

/** What the account page shows about buying. */
export interface BillingView {
  enabled: boolean
  /** The host has paid before, so Stripe's billing page has something for them */
  canManage: boolean
  /** The host has a subscription now (changed on Stripe's billing page) */
  subscribed: boolean
  passHours: number
  /** Only plans whose price is set up correctly */
  plans: PlanOfferView[]
}

/** The host after their plan was brought up to date, back from a checkout. */
export interface SyncView {
  me: Me
  /** Whether that checkout is paid; null when there was none, or it isn't theirs */
  paid: boolean | null
}

/** Admin → Plans & billing. */
export interface AdminBillingView {
  enabled: boolean
  provider: string | null
  liveMode: boolean
  /** False when the webhook signing secret is missing */
  webhooksVerified: boolean
  problem: string | null
  passHours: number
  graceDays: number
  automaticTax: boolean
  plans: AdminPlanRow[]
  lastEvent: { type: string; at: string } | null
  eventsThisWeek: number
  paid: AdminPaidRow[]
}

export interface AdminPlanRow {
  id: BillingPlan
  kind: PlanKind
  priceId: string
  amount: number | null
  currency: string | null
  /** 'month', 'year', or null for a one-time price, as Stripe has it */
  interval: string | null
  forSale: boolean
  problem: string | null
}

export interface AdminPaidRow {
  userId: string
  displayName: string | null
  email: string | null
  kind: GrantKind
  mysteries: boolean
  escapeRooms: boolean
  parlor: boolean
  status: PaidStatus | null
  startsAt: string
  endsAt: string | null
  renewsAt: string | null
  inEffect: boolean
  dashboardUrl: string | null
  /** When its latest payment's time began (#147): a pass's payment, a subscription's last renewal */
  periodStart: string | null
  /** Games started with that payment, for the refund policy; null when that isn't known yet */
  gamesSince: number | null
  /** Until when the policy refunds that payment in full; null when it doesn't (used, too late, not paid) */
  refundableUntil: string | null
}

/** What the sign-in page can offer on this server. */
export interface AuthOptions {
  allowRegistration: boolean
  emailEnabled: boolean
  requireConfirmedEmail: boolean
  /** The site key of the sign-up form's Turnstile widget (#103), or null when the check is off */
  humanCheckKey: string | null
}

// ---- The host's own account (AccountEndpoints.cs)
export interface AccountView {
  displayName: string
  email: string
  emailConfirmed: boolean
  isAdmin: boolean
  /** True when the server can send email, so a new address is confirmed by a link */
  emailEnabled: boolean
  usage: AccountUsage
  library: AccountLibrary
  /** Which games the host may start, and the plan that gives them */
  access: AccessView
}

export interface AccountUsage {
  mysteriesThisMonth: number
  escapeRoomsThisMonth: number
  parlorThisMonth: number
  partiesAllTime: number
  aiSpentThisMonthUsd: number
  aiBudgetUsd: number
}

export interface AccountLibrary {
  /** On the host's list (not removed from it) */
  parties: number
  /** Their own copies and AI-written mysteries */
  mysteries: number
  /** Rooms the AI wrote for them */
  escapeRooms: number
  /** Games of theirs that escaped */
  escapes: number
  /** Their own decks for the parlor games */
  parlorDecks: number
}

export interface EmailChangeResult {
  /** True when a link was emailed to the new address and the change waits for it */
  pending: boolean
  message: string
  me: Me
}

// ---- Invites (InviteEndpoints.cs)
export type InviteStatus = 'pending' | 'used' | 'expired'

/** An invite on the admin's list. Never includes the link: the server keeps only a hash of it. */
export interface InviteView {
  id: string
  email: string | null
  note: string | null
  createdAt: string
  expiresAt: string
  status: InviteStatus
  usedBy: string | null
  usedAt: string | null
  /** The account gets its games free for good, instead of the free trial */
  freeAccess: boolean
  /** Which games they get, free for good (#189) or on their free trial (#194) */
  games: GameChoice
}

/** A new invite and its link: the only time the server hands the link out. */
export interface CreatedInvite {
  invite: InviteView
  link: string
  emailed: boolean
}

/** What the sign-up page shows someone holding a usable invite. */
export interface InviteInfo {
  email: string | null
  invitedBy: string
  expiresAt: string
  /** Free for good, instead of a free trial */
  freeAccess: boolean
  /** What they'll be able to host (#194) */
  games: GameChoice
}

export interface HostView {
  id: string
  displayName: string
  email: string
  emailConfirmed: boolean
  isAdmin: boolean
  parties: number
  lockedOut: boolean
  access: AccessView
  /** When the account was made; null for an old account with no sign of it. */
  joined: string | null
  /** When they last created a party. */
  lastParty: string | null
  /** The games the admin gave them for free (#189); null without free access. `access` has everything, paid plans included. */
  freeGames: GameChoice | null
}

// ---- The admin hub (#102)

export interface AdminOverview {
  hosts: { total: number; newThisWeek: number; newThisMonth: number; active: number }
  plans: { plan: AccessPlan; hosts: number }[]
  parties: { liveNow: number; mysteries: number; escapeRooms: number; parlor: number; guests: number }
  /** Games played to the end, per week (Monday, UTC), oldest first. */
  /** parlor: evenings, whatever was played on them */
  weeks: { week: string; mysteries: number; escapeRooms: number; parlor: number }[]
  ai: { spentUsd: number; budgetPerHostUsd: number; calls: number; failed: number }
  ratings: { average: number | null; count: number; tooEasy: number; justRight: number; tooHard: number }
  signUps: SignUpsView
  server: {
    emailEnabled: boolean
    mediaStorage: 'Local' | 'S3'
    mediaBytes: number
    mediaFiles: number
    severalServers: boolean
    aiProviders: number
    aiRoles: AiRole[]
    /** 'Stripe', 'Fake', or null when payments are off (#101) */
    payments: string | null
    paymentsLive: boolean
    /** Something stopping payments from working */
    paymentsProblem: string | null
    /** What's left to do on the terms, privacy and refund pages (#103), or null when they're ready */
    legalProblem: string | null
    /** The sign-up form checks that a person is filling it in (Cloudflare Turnstile, #103) */
    signUpCheck: boolean
  }
  /** Jumps in AI spending or failed payments in the last 7 days (#103), newest first */
  alerts: { kind: 'ai-spend' | 'failed-payments'; message: string; raisedAt: string }[]
}

/** A terms, privacy or refund page (#103): Markdown with the owner's notes removed and the site's details filled in. */
export interface LegalPage {
  page: 'terms' | 'privacy' | 'refunds'
  title: string
  markdown: string
  /** Still the starter draft: the admin is reminded to have it reviewed */
  draft: boolean
}

export interface SignUpsView {
  open: boolean
  /** What the server's configuration says (Auth:AllowRegistration). */
  serverSetting: boolean
  /** The admin's choice, which wins; null when the configuration decides. */
  switch: boolean | null
  openInvites: number
  emailEnabled: boolean
  requireConfirmedEmail: boolean
}

export type ContentOrigin = 'builtIn' | 'shared' | 'host'

export interface AdminGameRow {
  kind: GameKind
  id: string
  title: string
  shelf: ContentRating
  origin: ContentOrigin
  owner: string | null
  hidden: boolean
  plays: number
  recentPlays: number
  lastPlayed: string | null
  rating: number | null
  ratings: number
  /** Mysteries: the share of accusations that named the killer. Escape rooms: the share of games escaped. Parlor games: null */
  solveRate: number | null
  tooEasy: number
  justRight: number
  tooHard: number
}

// ---- AI (admin + generation)

export type AiProviderKind = 'anthropic' | 'openAI' | 'gemini' | 'ollama' | 'fake' | 'elevenLabs' | 'piper' | 'stableDiffusion'
export type AiRole = 'storyteller' | 'actor' | 'inspector' | 'voice' | 'illustrator' | 'filmmaker'
export type MysteryLength = 'short' | 'standard' | 'long'
export type GenerationStatus = 'queued' | 'running' | 'succeeded' | 'failed'

export interface AiStatus {
  storyteller: boolean
  actor: boolean
  inspector: boolean
  voice: boolean
  illustrator: boolean
  budgetUsd: number
  spentThisMonthUsd: number
  isAdmin: boolean
}

export interface ProviderView {
  id: string
  name: string
  kind: AiProviderKind
  baseUrl: string | null
  hasApiKey: boolean
  fromConfig: boolean
}

export interface RoleView {
  role: AiRole
  providerId: string | null
  providerName: string | null
  model: string | null
  maxOutputTokens: number | null
  temperature: number | null
  /** Claude only: low, medium, high or xhigh. Null: the model's default. */
  effort: string | null
  /** Claude only: the model that retries a request this one declined. */
  refusalFallbackModel: string | null
}

export interface PriceView {
  model: string
  inputPerMillion: number
  outputPerMillion: number
  perRequest: number
}

export interface MediaJob {
  id: string
  status: 'queued' | 'running' | 'succeeded' | 'failed'
  total: number
  done: number
  failed: number
  error: string | null
}

export interface UsageGroup {
  key: string
  calls: number
  failed: number
  costUsd: number
  inputTokens: number
  outputTokens: number
}

export interface UsageReport {
  budgetUsd: number
  /** Each plan's own monthly AI allowance (#147); null where the plan uses budgetUsd */
  planBudgetsUsd: { trial: number | null; pass: number | null; subscription: number | null }
  since: string
  totalCostUsd: number
  byMonth: UsageGroup[]
  byRole: UsageGroup[]
  byModel: UsageGroup[]
  byHost: UsageGroup[]
  unpricedModels: string[]
  recent: {
    at: string
    role: string
    providerName: string
    model: string
    purpose: string
    inputTokens: number
    outputTokens: number
    costUsd: number
    durationMs: number
    success: boolean
    error: string | null
  }[]
}

export interface GenerationJob {
  id: string
  themeSlug: string
  status: GenerationStatus
  progress: string
  scenarioId: string | null
  error: string | null
  warnings: string[]
  createdAt: string
}

/** The after-party page (C# RecapView). Only exists for finished games. */
export interface RecapView {
  scenario: ScenarioSummary
  cast: RecapCharacter[]
  reveal: RevealView
  awards: AwardsView
  interrogations: InterrogationView[]
  secretsRevealedDuringPlay: SecretView[]
}

export interface RecapCharacter {
  characterId: string
  name: string
  title: string
  portrait: string | null
  playedBy: string | null
  photoUrl: string | null
  isNpc: boolean
  isMurderer: boolean
  secrets: string[]
  /** Empty for the narrator's characters, and for evenings from before goals counted. */
  goals: GoalView[]
}

export interface RecapPage {
  recap: RecapView
  hostName: string
  playedAt: string
}

export interface RecapSharing {
  shared: boolean
  url: string | null
  page: RecapPage
}

/** A mystery on the "My mysteries" page. */
export interface MyMystery {
  id: string
  title: string
  themeSlug: string
  source: 'handwritten' | 'aiGenerated' | 'custom'
  contentRating: ContentRating
  updatedAt: string
  timesPlayed: number
  inUse: boolean
  canEdit: boolean
  /** The admin shared it with every host */
  shared: boolean
  /** A hand-written mystery the admin took off the shelf */
  hidden: boolean
  /** The admin's own mystery: they can share it with every host */
  canShare: boolean
  /** A hand-written mystery, for the admin: they can take it off the shelf */
  canHide: boolean
  /** Games recorded and the guests' average rating, over every version (#130) */
  insights: PlaySummary | null
}

/** The admin's switches, for both games. A field left out stays as it is. */
export interface SharingRequest {
  /** On every host's shelf (the admin's own room or mystery) */
  shared?: boolean
  /** Off the shelf (a built-in room or hand-written mystery) */
  hidden?: boolean
}

export interface ValidationResult {
  valid: boolean
  errors: string[]
}

/** One version of a story. The label ("Version B") is deliberately bland, so it gives nothing away. */
export interface VersionOption {
  id: string
  label: string
  playedByMe: boolean
}

// ---------------------------------------------------------------- escape rooms (mirror ButlerDidIt.Escape/Engine/EscapeViews.cs)

export type EscapePhase = 'lobby' | 'playing' | 'escaped' | 'failed'
export type PuzzleKind = 'code' | 'text' | 'use' | 'search' | 'switches'
/** How hard a game is; each has its own leaderboard */
export type EscapeDifficulty = 'easy' | 'normal' | 'hard'

/** A room on the create-party shelf. */
export interface EscapeRoomSummary {
  id: string
  title: string
  synopsis: string
  contentRating: ContentRating
  theme: string
  minPlayers: number
  maxPlayers: number
  timeLimitMinutes: number
  stageCount: number
  puzzleCount: number
  hintPenaltySeconds: number
  /** The best escape so far: seconds taken plus the time its hints cost. Null until someone escapes. */
  bestScore: number | null
  /** Who plays the AI game master in this room. */
  gameMaster: string
  /** Written by AI for this host */
  generated: boolean
  /** One of the host's own rooms (written by AI for them, or their copy): they can edit or delete it */
  mine: boolean
  /** The lengths a host can pick, shortest first, with how many puzzles each plays */
  lengths: EscapeLength[]
  /** Seasonal shelves the room is on ("halloween") */
  seasons: string[]
  /** The room's background sound; it also sets the mood of the card when there's no cover picture */
  soundscape: Soundscape
  /** The room's generated cover picture, once one has been painted, or null */
  coverUrl: string | null
  /** The admin shared it with every host. On other hosts' shelves it sits with the built-in rooms */
  shared: boolean
  /** Some puzzles have handouts (#153), so the host can print the escape kit. Whether, not how many */
  printable: boolean
}

/** Where a room in My escape rooms comes from. */
export type EscapeRoomSource = 'builtIn' | 'generated' | 'copy' | 'shared'

/** A room in My escape rooms, with what this host may do to it. */
export interface EscapeLibraryItem {
  room: EscapeRoomSummary
  source: EscapeRoomSource
  canEdit: boolean
  /** The admin's own room: they can share it with every host */
  canShare: boolean
  /** A built-in room, for the admin: they can take it off the shelf */
  canHide: boolean
  /** Taken off the shelf by the admin (only the admin's library lists these) */
  hidden: boolean
  /** How many of this host's parties played it */
  timesPlayed: number
  /** A party is using it now, so it can't be edited or deleted until that ends */
  inUse: boolean
  /** Every group's games and ratings (#130): on the host's own rooms, and on the built-in ones for the admin */
  insights: PlaySummary | null
}

export interface EscapeLength {
  minutes: number
  puzzleCount: number
}

/** Which puzzles a new escape party plays. */
export type PuzzleChoice = 'fresh' | 'daily' | 'replay'

/** A host's usual party settings (#102; C# HostPreferences): the host page starts from them. */
export interface HostPreferences {
  /** Which game the host page opens on */
  game: GameKind
  mystery: MysteryDefaults
  escape: EscapeDefaults
  parlor: ParlorDefaults
}

export interface MysteryDefaults {
  mode: PartyMode
  /** The Adults or Family shelf */
  shelf: ContentRating
  tone: Tone
  drinkingPrompts: boolean
  useAi: boolean
  /** Let the AI rewrite "Surprise me" so one of tonight's guests is the killer */
  tailor: boolean
}

export interface EscapeDefaults {
  mode: PartyMode
  shelf: ContentRating
  /** The game's length when the room offers it; null: each room's own */
  minutes: number | null
  difficulty: EscapeDifficulty
  /** A replay is of one shared set, so it's never a default */
  puzzles: Exclude<PuzzleChoice, 'replay'>
  useAi: boolean
  /** Who answers the puzzles (#132) */
  answering: AnswerRule
}

/** How an evening of parlor games starts (#194), and what the TV's game picker starts from */
export interface ParlorDefaults {
  mode: PartyMode
  /** Which prompts are dealt */
  shelf: ContentRating
  /** The butler hosts (#168) */
  useAi: boolean
  /** How long everyone gets, in every game */
  pace: Pace
  /** Who gets to answer in Ring for Service (#186) */
  bells: RingStyle
  /** The card games: phones can say what to do next (#175) */
  hints: boolean
  /** Hands in a game; null goes on until the host stops it */
  blackjackHands: number | null
  blackjackDecks: number
  pokerHands: number | null
  /** Who picks what's played next (#196) */
  nextBy: NextBy
  /** A whole night of it, and the number of hands doesn't matter */
  blackjackNight: boolean
  pokerNight: boolean
  pokerNightMinutes: number
  /** At a poker night, whoever is out early can come back once */
  pokerSecondChance: boolean
}

/**
 * Who may answer an escape room puzzle (#132): anyone; whoever takes it (one at a time); or whoever it was dealt to.
 * While puzzles go to people, only a puzzle's holder can find its hidden clue pieces and read where its key is written.
 */
export type AnswerRule = 'anyone' | 'takeIt' | 'dealt'

/** Who is working on a puzzle. `free`: they haven't tried it for a while, so someone else may take it over. */
export interface EscapeHoldView {
  seatId: string
  name: string
  free: boolean
}

export interface LeaderboardEntry {
  rank: number
  /** Seconds taken plus the time hints cost; lower is better */
  score: number
  elapsedSeconds: number
  hintsUsed: number
  playerCount: number
  finishedAt: string
  /** One of the signed-in host's own escapes */
  mine: boolean
  /** Players' names, only on the host's own escapes */
  team: string | null
  thisParty: boolean
}

export interface Leaderboard {
  roomId: string
  daily: boolean
  /** Each game length has its own board */
  minutes: number
  /** …and so does each difficulty */
  difficulty: EscapeDifficulty
  /** …and each edition of the room: a rebuilt room starts new boards */
  edition: number
  top: LeaderboardEntry[]
  thisParty: LeaderboardEntry | null
  myBest: LeaderboardEntry[]
}

export interface EscapeFeedEntry {
  at: string
  text: string
}

export interface EscapePuzzleView {
  id: string
  title: string
  kind: PuzzleKind
  prompt: string
  solved: boolean
  solvedBy: string | null
  solvedText: string | null
  /** Names of the items still needed before it can be tried */
  needs: string[]
  /** Only the hints already paid for */
  hints: string[]
  hintsLeft: number
  /** The game master is writing the hint just paid for */
  hintPending: boolean
  /** A wrong answer locks the puzzle for a few seconds */
  lockedUntil: string | null
  /** How many phones hold a piece of this puzzle */
  pieceCount: number
  /** Pieces of this puzzle still hidden somewhere in the room */
  piecesHidden: number
  /** Search puzzles: how many of the spots it needs have been searched */
  finds: { found: number; total: number } | null
  /** Switches puzzles: the grid as it is now (cells numbered row by row from 0) */
  switches: { size: number; lit: number[] } | null
  /** Ciphers: which decoding tool to offer, once the key has been found */
  cipher: EscapeCipherView | null
  /** Deductions: the things to line up, for the logic grid */
  deduction: { items: string[]; spots: number } | null
  /** Who is working on it, while puzzles go to people; null when nobody is (or anyone may answer) */
  heldBy: EscapeHoldView | null
  /** Ciphers: spots in this part of the room with its key (or a decoy) written on them, not yet found */
  keysHidden: number
  /** The stage's final lock (#134): its code is built from the marks the other puzzles here left */
  final: boolean
  /** Once it's solved, in a stage with a final lock: the mark and digit it left for that lock */
  mark: EscapeMarkView | null
  /** Its handout (#153), or null when it has none */
  handout: EscapeHandoutView | null
}

/**
 * A puzzle's handout (#153). With the kit printed, only which envelope to open: the paper has the rest.
 * On the screens, what's on it.
 */
export interface EscapeHandoutView {
  title: string
  /** Its envelope's number while the party plays with the printed kit; null when it's on the screens */
  envelopeNumber: number | null
  /** What's written on it, when it's on the screens */
  text: string | null
  /** Its picture, when it's on the screens and one has been painted or uploaded */
  pictureUrl: string | null
  /** What the picture shows, for players who can't see it (with pictureUrl only) */
  picture: string | null
}

/** A mark a solved puzzle left for its stage's final lock ("⚓" and 7) */
export interface EscapeMarkView {
  mark: string
  digit: number
}

export type CipherType = 'shift' | 'symbols' | 'morse' | 'numbers' | 'mirror'

export interface EscapeCipherView {
  type: CipherType
  /** The group has found a key for it (numbers and mirror need none) */
  unlocked: boolean
  /** Every key found so far, labelled with where. With decoys, only one is right, and nothing here says which. */
  keys: EscapeFoundKey[]
}

export interface EscapeFoundKey {
  /** Where it was found: a spot's label, an item's name or a puzzle's title */
  from: string
  /** Shift ciphers: the amount written there */
  shift: number | null
  /** Symbols and Morse: the key card written there */
  table: { code: string; letter: string }[] | null
}

export interface EscapeItemView {
  id: string
  name: string
  description: string
  /** There's more to see with a closer look, and nobody has looked yet */
  inspectable: boolean
  /** What the closer look showed, once someone has looked */
  inspectText: string | null
}

/** The part of the room in front of the group, on a width × height canvas. */
export interface EscapeSceneView {
  width: number
  height: number
  backdrop: string
  objects: EscapeSpotView[]
}

/** A spot to search. What's there only once someone has searched it. */
export interface EscapeSpotView {
  id: string
  prop: string
  x: number
  y: number
  w: number
  h: number
  label: string
  examined: boolean
  look: string | null
}

export interface EscapeNoteView {
  source: string
  text: string
  at: string
}

export interface EscapePlayerSummary {
  seatId: string
  name: string
  isHost: boolean
  photoUrl: string | null
}

/** The TV: public to everyone in the room. */
export interface EscapeStageView {
  version: number
  phase: EscapePhase
  roomId: string
  roomTitle: string
  synopsis: string
  theme: string
  intro: string
  timeLimitMinutes: number
  hintPenaltySeconds: number
  stageNumber: number
  stageCount: number
  stage: { id: string; title: string; description: string } | null
  puzzles: EscapePuzzleView[]
  inventory: EscapeItemView[]
  players: EscapePlayerSummary[]
  startedAt: string | null
  deadline: string | null
  endedAt: string | null
  serverNow: string
  feed: EscapeFeedEntry[]
  solvedCount: number
  /** While it plays, the puzzles found so far (#134); once it's over, every puzzle the game had */
  puzzleCount: number
  hintsUsed: number
  wrongAttempts: number
  /** The escape or failure text, once the game is over */
  endText: string | null
  /** Today's challenge: the same puzzles for every group today */
  daily: boolean
  /** Which puzzle set was played, only once the game is over */
  puzzleSet: number | null
  /** The AI game master, or null when this party plays without one */
  gameMaster: EscapeGameMasterView | null
  /** The game master's latest lines, newest last */
  narration: EscapeNarrationView[]
  /** The background sound to play now: the current stage's, or the room's */
  soundscape: Soundscape
  /** A generated picture of the stage in front of the group (the room's cover in the lobby and at the end), or null */
  artUrl: string | null
  difficulty: EscapeDifficulty
  /** The spots to search in the stage in front of the group, or null when it has none */
  scene: EscapeSceneView | null
  /** What the group has found out, oldest first */
  notebook: EscapeNoteView[]
  /** A video the host uploaded to play when the clock starts, or null. Public, like the intro */
  introVideoUrl: string | null
  /** A video the host uploaded for the stage in front of the group (never a later one), or null */
  stageVideoUrl: string | null
  /** A recorded background sound to loop now (the current stage's, or the room's), or null for the made-up one */
  ambienceUrl: string | null
  /** The game master reading the intro (the AI's Voice role), or null: the browser reads it */
  introVoiceUrl: string | null
  /** The game master reading the current stage's description, or null. Never a later stage's */
  stageVoiceUrl: string | null
  /** Who may answer a puzzle as the game plays now: 'anyone' with a single player, whatever was chosen */
  answering: AnswerRule
  /** What a search that turns up nothing new costs, in seconds (0 on Easy) */
  searchPenaltySeconds: number
  /** The AI's clip of the stage in front of the group (never a later one), played silently in place of its picture at the reveal, or null */
  stageFilmUrl: string | null
  /** The host printed the escape kit (#153): handouts are in envelopes, and the cards say which one to open */
  printedHandouts: boolean
}

/** What the host's kit panel shows (#153): how many envelopes this game has, and whether the party plays with them. */
export interface EscapeKitInfo {
  envelopes: number
  printed: boolean
}

/** What a room's media place holds (C# MediaKind; a room never holds a "photo", which is a guest's selfie). */
export type RoomMediaKind = 'image' | 'video' | 'audio'

/** One place in a room for a picture, a video or a sound (#110 step 2). */
export interface RoomMediaSlot {
  key: string
  kind: RoomMediaKind
  /** The stage it belongs to, or null for the whole room (the cover, the intro video, the room's sound) */
  stageId: string | null
  stageTitle: string | null
  /** What's there now, or null when it's empty */
  url: string | null
  /** Someone uploaded it, rather than the AI painting it */
  uploaded: boolean
  sizeBytes: number | null
  /** For a handout's picture (#153): the handout's title */
  handout: string | null
}

export interface MediaLimits {
  imageBytes: number
  videoBytes: number
  audioBytes: number
  /** How much this host can upload in all, or null for no limit (the admin) */
  allowanceBytes: number | null
  /** How much they've uploaded so far, across all their rooms and mysteries */
  usedBytes: number
}

export interface RoomMediaView {
  roomId: string
  /** The owner or the admin; for a built-in room, only the admin */
  canEdit: boolean
  builtIn: boolean
  slots: RoomMediaSlot[]
  limits: MediaLimits
}

/** One place in a mystery for a picture, a video or a sound. */
export interface MysteryMediaSlot {
  key: string
  kind: RoomMediaKind
  /** The whole evening, the cast, the acts or the clues */
  section: 'mystery' | 'cast' | 'acts' | 'clues'
  /** The character, act or clue it belongs to; null for the whole mystery */
  itemId: string | null
  /** That character's name, act's title or clue's title (or the victim's name, or the setting) */
  itemTitle: string | null
  /** What's there now, or null when it's empty */
  url: string | null
  /** Someone uploaded it, rather than the AI painting it */
  uploaded: boolean
  sizeBytes: number | null
}

export interface MysteryMediaView {
  scenarioId: string
  canEdit: boolean
  /** A hand-written mystery: only the admin can change its media, and every host's games get it */
  builtIn: boolean
  /** It has versions with other killers, which all play these files */
  hasVersions: boolean
  slots: MysteryMediaSlot[]
  limits: MediaLimits
}

/** Background sound presets, synthesised in the browser by lib/sound.ts (both games; C# Soundscape). */
export type Soundscape =
  | 'silence'
  | 'drone'
  | 'workshop'
  | 'carnival'
  | 'sea'
  | 'space'
  | 'haunted'
  | 'manor'
  | 'storm'
  | 'train'
  | 'night'
  | 'lounge'
  | 'arcade'
  | 'concert'
  | 'stadium'
  | 'meadow'
  | 'cave'
  | 'tension'

export interface EscapeGameMasterView {
  name: string
  voice: VoiceProfile
  /** It reacts out loud to what the group does */
  narrates: boolean
  /** Its hints are written for where the group is stuck */
  writesHints: boolean
  /** Lines come with a recording (otherwise the browser reads them) */
  voiced: boolean
}

export interface EscapeNarrationView {
  id: number
  text: string
  audioUrl: string | null
  at: string
}

export interface EscapePieceView {
  puzzleId: string
  puzzleTitle: string
  text: string
  /** Where this player found it, for a piece that was hidden in the room */
  foundIn: string | null
}

/** One phone: the TV's view plus this player's own clue pieces. */
export interface EscapePlayerView {
  version: number
  stage: EscapeStageView
  seatId: string
  name: string
  isHost: boolean
  pieces: EscapePieceView[]
}


/**
 * The page after an escape (C# EscapeRecapView, #111). Never spoils the room: no answers, prompts, hints,
 * solved texts or clue pieces, and only the stages the group reached.
 */
export interface EscapeRecapView {
  roomId: string
  roomTitle: string
  synopsis: string
  theme: string
  contentRating: ContentRating
  /** The room's cover picture, if one has been painted */
  coverUrl: string | null
  escaped: boolean
  endText: string
  startedAt: string
  elapsedSeconds: number
  /** What was left on the clock at the end: 0 when time ran out */
  secondsLeft: number
  timeLimitMinutes: number
  difficulty: EscapeDifficulty
  hintsUsed: number
  hintPenaltySeconds: number
  wrongAttempts: number
  /** What the leaderboard sorts by: the time plus what the hints cost */
  score: number
  solvedCount: number
  puzzleCount: number
  stageCount: number
  daily: boolean
  puzzleSet: number
  team: EscapeRecapPlayer[]
  /** The stages the group reached, in order */
  stages: EscapeRecapStage[]
  highlights: EscapeRecapHighlight[]
  /** The game master's name, when it spoke during the game */
  gameMasterName: string | null
  /** Its latest lines, oldest first */
  gameMasterLines: string[]
}

export interface EscapeRecapPlayer {
  name: string
  photoUrl: string | null
  /** How many puzzles this player opened */
  solved: number
}

export interface EscapeRecapStage {
  number: number
  title: string
  /** Seconds from the start */
  openedAt: number
  /** Seconds from the start; null when time ran out first */
  clearedAt: number | null
  hints: number
  puzzles: EscapeRecapPuzzle[]
}

export interface EscapeRecapPuzzle {
  title: string
  kind: PuzzleKind
  /** Null when it was still locked at the end */
  solvedBy: string | null
  solvedAt: number | null
  hints: number
}

export interface EscapeRecapHighlight {
  icon: string
  title: string
  detail: string
}

export interface EscapeRecapPage {
  recap: EscapeRecapView
  hostName: string
  /** Where the escape placed on its leaderboard; null when the group didn't escape */
  rank: number | null
}

export interface EscapeRecapSharing {
  shared: boolean
  url: string | null
  page: EscapeRecapPage
}

// ------------------------------------------------------------------ feedback and insights (#130; C# Insights/*)

export type FeedbackDifficulty = 'justRight' | 'tooEasy' | 'tooHard'

export interface FeedbackRequest {
  /** 1 to 5 stars */
  rating: number
  difficulty: FeedbackDifficulty
  comment: string | null
}

/** For the phone: whether it can ask yet, whether a comment box is offered (never on Family games), and the answer given */
export interface SeatFeedbackView {
  open: boolean
  commentsAllowed: boolean
  given: FeedbackRequest | null
}

/** For the phone, when an evening of parlor games is over (#194): what this guest played, and the stars they gave */
export interface ParlorFeedbackView {
  open: boolean
  games: RatedGame[]
}

export interface RatedGame {
  id: string
  title: string
  icon: string
  rating: number | null
}

/** A card's summary on My mysteries or My escape rooms */
export interface PlaySummary {
  plays: number
  rating: number | null
  ratings: number
}

export interface InsightsView {
  kind: GameKind
  contentId: string
  title: string
  plays: number
  lastPlayed: string | null
  averageMinutes: number
  averagePlayers: number
  rating: { average: number | null; count: number; stars: number[] }
  difficulty: { tooEasy: number; justRight: number; tooHard: number }
  comments: { rating: number; difficulty: FeedbackDifficulty; comment: string; at: string }[]
  mystery: MysteryInsights | null
  escape: EscapeInsights | null
  parlor: ParlorInsights | null
}

export interface ParlorInsights {
  /** Evenings it was played on */
  evenings: number
  /** Of them, those where people wanted another round of it */
  again: number
}

export interface MysteryInsights {
  /** Guests who accused someone, over every game */
  accusers: number
  /** Of them, those who named the killer */
  correct: number
  versions: {
    id: string
    label: string
    plays: number
    accusers: number
    correct: number
    killerName: string
    accused: { characterId: string; name: string; count: number; killer: boolean }[]
  }[]
}

export interface EscapeInsights {
  /** Games the group got out of */
  escaped: number
  /** In stage order. averageSeconds: from the stage opening to the solve; hintRate: share of games that bought a hint; stuck: games that ran out of time on it */
  puzzles: { puzzleId: string; title: string; stageTitle: string; plays: number; solved: number; averageSeconds: number | null; hintRate: number; stuck: number }[]
}

// ---- Parlor games (#156): mirrors ButlerDidIt.Parlor/Engine/ParlorViews.cs

/**
 * A parlor game: its name and rules come from the server, which is the one place they're written. With the game on the TV
 * comes what the programme goes by (`mood`, `breaksTheIce`), which no screen needs.
 */
export interface ParlorGame {
  id: string
  title: string
  icon: string
  summary: string
  minPlayers: number
  maxPlayers: number
  /** Not offered at Family parties (#165) */
  adultsOnly: boolean
  /** The app can play for empty chairs (#181) */
  hasBots: boolean
  /** It can fill a whole evening (#196): a poker tournament, or blackjack for as long as anybody likes */
  hasNights: boolean
}

/** A game in the list of them all (#194; C# ParlorGameSummary), with what it asks of you */
export interface ParlorGameSummary extends ParlorGame {
  /** What winning looks like */
  aim: string
  steps: string[]
}

export type ParlorPhase = 'lobby' | 'playing' | 'finished'
export type Pace = 'normal' | 'quick' | 'relaxed' | 'noClock'
export type RelayStage = 'passing' | 'reveal' | 'scores'
export type RelayTaskKind = 'draw' | 'guess'
export type PageKind = 'drawing' | 'guess' | 'blank'

// A host's own decks (#164): ButlerDidIt.Parlor/Decks/PersonalDeck.cs and ButlerDidIt.Api/Parlor/ParlorDeckShelf.cs

/** A Blend In board: what it's about, and 16 words. */
export interface WordGrid {
  topic: string
  words: string[]
}

/** One host's own deck, for every game at once. A game it has nothing (new) for plays with our cards. */
export interface PersonalDeck {
  title: string
  rating: ContentRating
  doodleRelay: string[]
  flockTogether: string[]
  blendIn: WordGrid[]
  slipUp: string[]
  mindTheButler: string[]
  ringForService: TriviaCard[]
  /** Prompts for a funny answer */
  bestServedWitty: string[]
  /** Things that go missing in Nobody Leaves This House */
  nobodyLeaves: string[]
  /** Questions for A Pinch of Truth: what's true, and what the house makes up about it */
  pinchOfTruth: TriviaCard[]
  /** Lines between two opposites: "Cold / Hot" */
  somewhereBetween: string[]
}

/** A question for Ring for Service or A Pinch of Truth, with its right answer and three wrong ones. */
export interface TriviaCard {
  question: string
  answer: string
  wrong: string[]
  /** One more true thing about it, to go with the answer */
  note?: string | null
}

export interface ParlorDeckSummary {
  id: string
  title: string
  rating: ContentRating
  /** How many cards each game gets, by the game's id */
  cards: Record<string, number>
  updatedAt: string
}

export interface ParlorShelf {
  decks: ParlorDeckSummary[]
  /** How many of our own cards this host's parties have had, of how many there are */
  seen: number
  inAll: number
}

export interface ParlorDeckDetail {
  id: string
  deck: PersonalDeck
}

/** One line, from finger down to finger up, on a 1000 × 1000 page. */
export interface Stroke {
  color: number
  width: number
  /** x, y, x, y… */
  points: number[]
}

export interface Drawing {
  strokes: Stroke[]
}

/** The TV: public to everyone in the room. */
export interface ParlorStageView {
  version: number
  phase: ParlorPhase
  rating: ContentRating
  /** The name of the host's own deck they're playing with (#164), or null for ours. Never what's in it */
  deck: string | null
  players: ParlorPlayerView[]
  round: number
  /** The game being played, or the last one; null before the first round */
  game: ParlorGame | null
  pace: Pace
  /** The host can start a round now */
  betweenRounds: boolean
  /** The next game, while everybody reads how it goes (#191). Nothing else is on the screens then */
  rules: RulesView | null
  relay: RelayView | null
  flock: FlockView | null
  blend: BlendView | null
  slip: SlipView | null
  butler: ButlerView | null
  blackjack: BlackjackView | null
  poker: PokerView | null
  ring: RingView | null
  wit: WitView | null
  house: HouseView | null
  pinch: PinchView | null
  between: BetweenView | null
  eights: EightsView | null
  cheat: CheatView | null
  /** A card table is having a break (`on`), or is about to (#196). `nobody`: everyone has stepped away */
  break: { on: boolean; nobody: boolean } | null
  /** Who decides what's next (#196) */
  nextBy: NextBy
  /** The vote for the next game, while it's on and once it's counted. Only between rounds */
  vote: VoteView | null
  /** The line-up for the evening, when there is one. Only between rounds */
  plan: PlanView | null
  /** A group's records that the last round has just broken; at the end, all of tonight's */
  records: RecordView[]
  /** What everybody goes home with, once the evening is over: the winner's comes last */
  titles: EveningTitle[]
  /** The standings of the host's season, tonight included (#167). Only between rounds and at the end; null without a season */
  season: SeasonView | null
  /** There's something for the recap to tell */
  hasRecap: boolean
  /** The butler, when it hosts the evening (#168) */
  aiHost: AiHostView | null
  serverNow: string
}

export type NextBy = 'host' | 'vote' | 'programme'

/** A vote for the next game (#196). Nobody sees what anybody likes before it's counted. */
export interface VoteView {
  /** Sent back with every tap */
  number: number
  /** What can be played with these people. Once it's counted with their hearts, and the winner first */
  games: { id: string; title: string; icon: string; hearts: number | null }[]
  voters: { seatId: string; name: string; voted: boolean }[]
  counted: boolean
  winner: string | null
}

/** The line-up for the evening (#196): what has been played, and then what's still to come. */
export interface PlanView {
  /** What they said they have */
  minutes: number
  /** About how long what's still to come will take */
  left: number
  /** `winners` is null while it's still to come */
  games: { id: number; gameId: string; title: string; icon: string; minutes: number; winners: string[] | null }[]
}

/** The best anybody in a group has done at something (#196). `was` and `wasWho`: before tonight. */
export interface RecordView {
  icon: string
  title: string
  value: string
  who: string[]
  was: string | null
  wasWho: string[] | null
  on: string | null
}

export interface EveningTitle {
  seatId: string
  name: string
  icon: string
  title: string
  /** What they got it for: "got 9 laughs" */
  why: string
}

/** How the next game goes, and who has read it. `round` is sent back with every tap. */
export interface RulesView {
  game: ParlorGame
  round: number
  /** What winning looks like, in a sentence */
  aim: string
  steps: string[]
  readers: { seatId: string; name: string; ready: boolean }[]
}

/** `line` is what it has just said, while that's still about what's on the TV. */
export interface AiHostView {
  voice: VoiceProfile
  line: SpokenLine | null
}

/** Something an AI narrator says out loud on the TV. Without a recording, the browser's own voice reads it. */
export interface SpokenLine {
  id: number
  text: string
  audioUrl: string | null
}

/** A season's standings (#167), best first. */
export interface SeasonView {
  id: string
  title: string
  number: number
  /** `points` are over the whole season; `tonight` is how many of them are tonight's, null for someone who isn't here */
  players: { name: string; points: number; tonight: number | null }[]
}

/** The evening's recap (#167): C# ParlorRecapView. */
export interface ParlorRecapView {
  rating: ContentRating
  /** Best first */
  players: { name: string; photoUrl: string | null; score: number; place: number; roundsWon: number }[]
  rounds: { number: number; game: string; icon: string; winners: string[]; moments: { icon: string; text: string }[] }[]
  /** What the host left on the page. Their own preview has the rest too, with `shown: false` */
  keepsakes: KeepsakeView[]
  /** What everybody went home with (#196) */
  titles: { name: string; icon: string; title: string; why: string }[]
}

/** A drawing, or something someone said, with what it was about. */
export interface KeepsakeView {
  id: number
  round: number
  game: string
  icon: string
  by: string
  title: string
  drawing: Drawing | null
  text: string | null
  foot: string | null
  shown: boolean
}

export interface ParlorRecapPage {
  recap: ParlorRecapView
  hostName: string
  playedAt: string
  /** How the evening's players stood in their season after it; null without one */
  season: { title: string; number: number; players: { name: string; points: number; place: number }[] } | null
}

export interface ParlorRecapSharing {
  shared: boolean
  url: string | null
  page: ParlorRecapPage
}

/** A group that meets again, on its host's page (#167; C# ParlorSeason). */
export interface ParlorSeason {
  id: string
  title: string
  number: number
  evenings: number
  players: { name: string; points: number; evenings: number; wins: number }[]
  /** The seasons before, the latest first */
  past: { number: number; evenings: number; winners: string[]; points: number }[]
  /** The best anybody has done, in all of its seasons (#196) */
  records: RecordView[]
}

export interface ParlorPlayerView {
  seatId: string
  name: string
  photoUrl: string | null
  score: number
  /** Playing this round. Someone who came late is in from the next one */
  inRound: boolean
}

export interface RelayView {
  stage: RelayStage
  step: number
  steps: number
  deadline: string | null
  /** While the pads are passed: who has handed in their page. Never what's on it */
  seats: { seatId: string; name: string; done: boolean }[]
  /** In the reveal: the pad on the TV, as far as its pages have been turned */
  pad: RelayPadView | null
  padCount: number
  /** At the end: everyone's stars and what they're worth, best first. Empty before */
  results: RelayResultView[]
}

export interface RelayResultView {
  seatId: string
  name: string
  /** Stars for right guesses */
  guessed: number
  /** Stars for drawings somebody guessed right */
  drawn: number
  /** Stars for pages that were a pad's favorite */
  favorites: number
  points: number
}

export interface RelayPadView {
  /** Which pad it is, from 0: sent back with every tap */
  number: number
  ownerSeatId: string
  ownerName: string
  /** The secret phrase it started with */
  phrase: string
  /** Only the ones turned so far */
  pages: RelayPageView[]
  pageCount: number
  /** Its owner's favorite page, once picked */
  favorite: number | null
  /** The pages its owner can choose between, once every page is turned */
  canPick: number[]
  /** While the others decide which guesses were right: who hasn't voted yet. Never what anyone voted */
  voting: { seatId: string; name: string }[]
}

/** A guess on the open pad for this player to vote on. `page` and `drawing` are numbers of the pad's pages. */
export interface RelayGuessView {
  page: number
  drawing: number
  /** What the drawing was supposed to be */
  words: string
}

/** A page that has been turned. A hidden one comes without what's on it. */
export interface RelayPageView {
  seatId: string
  name: string
  kind: PageKind
  drawing: Drawing | null
  text: string | null
  hidden: boolean
  /** A guess: whether it was right, once that's settled */
  right: boolean | null
}

/** One player's phone: the TV's view, and what only they may see. */
export interface ParlorPlayerScreen {
  version: number
  stage: ParlorStageView
  seatId: string
  /** Doodle Relay: what to do with the pad in front of them; null when there's nothing to do */
  task: RelayTaskView | null
  /** Flock Together: their own answer to this question; null when they aren't in the round */
  answer: FlockAnswerView | null
  /** Blend In: what this player was told, and what they can do now; null when they aren't in the round */
  card: BlendCardView | null
  /** Slip-Up: this player's part in the turn, and what they can do now; null when they aren't in the round */
  part: SlipPartView | null
  /** Mind the Butler: this player's part in the turn, and the doors they know about; null when they aren't in the round */
  butler: ButlerPartView | null
  /** Blackjack: what this player can do now; null when they aren't in the game */
  turn: BlackjackTurnView | null
  /** Poker: this player's own two cards, and what they can do now; null when they aren't in the game */
  cards: PokerCardsView | null
  /** Doodle Relay: the guesses on the open pad that this player still has to vote on */
  toJudge: RelayGuessView[]
  /** Ring for Service: this player's bell, and the answers once they've rung it; null when they aren't in the round */
  bell: RingBellView | null
  /** Best Served Witty: what this player still has to write, and their vote; null when they aren't in the round */
  wit: WitPartView | null
  /** Nobody Leaves This House: who this player is, and what they can do now; null when they aren't in the round */
  house: HousePartView | null
  /** A Pinch of Truth: what this player made up, and what they believe; null when they aren't in the round */
  pinch: PinchPartView | null
  /** Somewhere Between: this player's lines with their hidden points, and their marker; null when they aren't in the round */
  between: BetweenPartView | null
  /** Crazy Eights: this player's own cards, and what they can do now; null when they aren't in the game */
  eights: EightsHandView | null
  /** Cheat: the same */
  cheat: CheatHandView | null
  /** A poker or blackjack night: whether this player can sit down, or step away. Null at any other time */
  seat: TableSeatView | null
  /** What this player gave their hearts to, or null while they haven't */
  hearts: string[] | null
  /** At the end: what they did better than on any evening before with this group */
  bests: RecordView[]
}

/** At a poker or blackjack night people come and go (#196). */
export interface TableSeatView {
  /** Sent back with every tap */
  round: number
  /** There's a chair for them: they came late, or they had stepped away */
  canSitDown: boolean
  /** They're out, and can come back once, with this many chips */
  againWith: number | null
  canStepAway: boolean
  /** They've said so, and get cards with the next hand */
  coming: boolean
  /** They're out for good, and that's where they came in */
  place: number | null
}

/** A playing card: its rank, then its suit. "QS" is the queen of spades, and "TH" the ten of hearts. */
export type CardCode = string

export type BlackjackStageName = 'betting' | 'playing' | 'settled' | 'scores'
export type BlackjackMove = 'hit' | 'stand' | 'double' | 'split'
export type BlackjackResultName = 'lost' | 'bust' | 'push' | 'won' | 'blackjack'

/** A game of Blackjack (#165). Everyone's cards are face up, except the house's second until the hand is settled. */
export interface BlackjackView {
  stage: BlackjackStageName
  hand: number
  /** How many the host picked, or null to keep playing until they say so (#173) */
  hands: number | null
  /** The scores come after this hand */
  last: boolean
  /** Players can ask for help with their next move (#175) */
  hints: boolean
  decks: number
  /** Still in the shoe */
  cardsLeft: number
  deadline: string | null
  /** Only the first while people are playing */
  house: CardCode[]
  /** What they come to, once they're all there to see */
  houseTotal: number | null
  players: BlackjackSeatView[]
  night: BlackjackNightView | null
}

/** A blackjack night (#196) goes on until the host stops it, and is scored every so many hands. */
export interface BlackjackNightView {
  /** Hands until the next score */
  toGo: number
  /** This hand was the last of them: `last` says how they went */
  justScored: boolean
  last: { seatId: string; name: string; won: number; points: number }[]
}

/** What a player could do now, and why: the answer to "CardsHint", for the one who asked. */
export interface CardHint {
  title: string
  why: string
  /** How often it works out, where that can be worked out */
  winsIn100: number | null
}

export interface BlackjackSeatView {
  seatId: string
  name: string
  /** The app plays for this chair (#181) */
  bot: boolean
  /** In front of them: what they've bet has left it */
  chips: number
  bet: number | null
  /** Has bet, or has played, depending on the stage */
  done: boolean
  /** They had run out, and got a few chips to carry on with */
  onTheHouse: boolean
  /** What the hand won or cost them, once it's settled */
  change: number | null
  /** None once the cards are dealt: they're sitting this one out */
  hands: BlackjackHandView[]
  /** Once the game is over: what it gave them. At a night of it, so far */
  points: number | null
  /** A night of it: they've stepped away */
  resting: boolean
  /** A night of it: what they've won, or lost, since the last score */
  soFar: number | null
}

export interface BlackjackHandView {
  cards: CardCode[]
  total: number
  /** An ace in it still counts as 11 */
  soft: boolean
  bet: number
  done: boolean
  result: BlackjackResultName | null
}

export interface BlackjackTurnView {
  round: number
  hand: number
  /** Moves made in this hand: sent back with the next one */
  step: number
  canBet: boolean
  leastBet: number
  /** Which of their hands they're deciding about, from 0; null when there's nothing to decide */
  active: number | null
  moves: BlackjackMove[]
  canGoOn: boolean
}

export type PokerStageName = 'betting' | 'handOver' | 'scores'
export type PokerMove = 'fold' | 'check' | 'call' | 'raise'

/** A game of Poker (#165). Nobody's own two cards are in it until they're on the table, nor any that are still to come. */
export interface PokerView {
  stage: PokerStageName
  hand: number
  /** How many the host picked, or null to keep playing until they say so (#173) */
  hands: number | null
  /** The scores come after this hand */
  last: boolean
  /** Players can ask for help with their next move (#175) */
  hints: boolean
  deadline: string | null
  smallBlind: number
  bigBlind: number
  /** The cards turned so far */
  board: CardCode[]
  /** Everything put in during this hand */
  pot: number
  /** Whose turn it is */
  up: string | null
  /** In the order they sit */
  players: PokerSeatView[]
  /** Who won what, once the hand is over */
  pots: { chips: number; winners: string[]; hand: string | null }[]
  night: PokerNightView | null
}

/** A poker night (#196): a tournament. */
export interface PokerNightView {
  level: number
  /** When the blinds go up, with the first hand after that. Null during a break: the clock stands still */
  levelEnds: string | null
  /** The small blind after that */
  nextSmall: number
  /** How many levels latecomers can still sit down in, this one included */
  openFor: number
  /** Who gets cards with the next hand */
  arriving: string[]
  /** Who went out in the hand that has just been played */
  knockouts: { name: string; by: string[] }[]
  /** It's over, unless somebody who is out takes their second chance */
  waiting: boolean
  /** What the host picked for it: another night starts from the same */
  minutes: number
  secondChance: boolean
}

export interface PokerSeatView {
  seatId: string
  name: string
  /** The app plays for this chair (#181) */
  bot: boolean
  chips: number
  /** Put in during this betting round */
  bet: number
  button: boolean
  /** Was dealt cards for this hand */
  inHand: boolean
  folded: boolean
  allIn: boolean
  /** Let their time run out, and hasn't been back */
  away: boolean
  lastMove: PokerMove | null
  /** Only once they're on the table */
  cards: CardCode[] | null
  /** What those cards make with the board */
  shows: string | null
  won: number
  /** Has lost every chip */
  out: boolean
  /** Once the game is over: what it gave them */
  points: number | null
  /** A poker night: they've stepped away, and their hands are folded for them */
  resting: boolean
  /** A poker night: where they came in, when they're out */
  place: number | null
}

/** For this player's own phone only. */
export interface PokerCardsView {
  round: number
  hand: number
  /** Sent back with the next move */
  turn: number
  cards: CardCode[]
  /** What they make with the board so far */
  makes: string | null
  isUp: boolean
  /** What it costs to stay in; 0 means they can check */
  toCall: number
  /** The least and the most they can raise the bet to; null when they can't */
  raiseFrom: number | null
  raiseTo: number | null
  /** The hand is over, and nobody has seen their cards */
  canShow: boolean
  canGoOn: boolean
}

/** Somebody at the table in Crazy Eights or Cheat (#181). */
export interface CardHolderView {
  seatId: string
  name: string
  /** The app plays for this chair */
  bot: boolean
  /** How many cards they have. Which ones is their own business */
  count: number
  /** Cheat: they've let it go, or nobody waits for them */
  done: boolean
  /** Let their time run out, and hasn't been back */
  away: boolean
  /** What they've been left with so far in this game: the fewest wins */
  against: number
  /** What this hand added to it, once it's over */
  added: number | null
  /** What they have left, once the hand is over */
  cards: CardCode[] | null
  /** Once the game is over: what it gave them */
  points: number | null
}

export type SuitCode = 'S' | 'H' | 'D' | 'C'
export type EightsStageName = 'playing' | 'handOver' | 'scores'

/** A game of Crazy Eights (#181). Nobody's cards are in it until the hand is over, nor what anybody has drawn. */
export interface EightsView {
  stage: EightsStageName
  hand: number
  hands: number | null
  last: boolean
  hints: boolean
  deadline: string | null
  /** The card on the pile */
  top: CardCode
  /** The suit that was asked for with an eight */
  asked: SuitCode | null
  /** How many cards are left to draw */
  stock: number
  up: string | null
  /** Whoever is up has drawn a card, and can still lay one */
  hasDrawn: boolean
  lastPlay: { seatId: string; move: 'laid' | 'drew' | 'passed'; card: CardCode | null } | null
  /** Who got rid of everything, once the hand is over; null when nobody could go on */
  wentOut: string | null
  /** In the order they sit */
  players: CardHolderView[]
}

/** For this player's own phone only. */
export interface EightsHandView {
  round: number
  hand: number
  /** Sent back with the next move */
  turn: number
  cards: CardCode[]
  isUp: boolean
  /** Which of their cards they can lay, when it's their turn */
  fits: CardCode[]
  canDraw: boolean
  /** What they've just drawn */
  drawn: CardCode | null
  canGoOn: boolean
}

export type CheatStageName = 'playing' | 'doubting' | 'turned' | 'handOver' | 'scores'

/** A game of Cheat (#181). What's in the pile is in nobody's view, and what was put down only once it's been turned over. */
export interface CheatView {
  stage: CheatStageName
  hand: number
  hands: number | null
  last: boolean
  hints: boolean
  deadline: string | null
  /** Sent back to go on from the turned cards */
  turn: number
  /** What the cards are supposed to be this turn, as it's printed on a card: "K" */
  rank: string
  /** How many cards are on the table, without the ones that were just put down */
  pile: number
  up: string | null
  claim: CheatClaimView | null
  /** Who got rid of everything, once the hand is over; null when it had gone on for long enough */
  wentOut: string | null
  players: CardHolderView[]
}

export interface CheatClaimView {
  seatId: string
  name: string
  /** What they say it is */
  rank: string
  count: number
  /** What it is, and whether that's the same. Null until somebody doubts it */
  cards: CardCode[] | null
  true: boolean | null
  /** Who doubted it */
  by: string | null
  /** Who was wrong, and took this many cards */
  took: string | null
  tookCards: number
}

/** For this player's own phone only. */
export interface CheatHandView {
  round: number
  hand: number
  turn: number
  cards: CardCode[]
  isUp: boolean
  /** What they have to put down when it's their turn: now, or the next time */
  rank: string | null
  /** How many they can put down at once */
  most: number
  /** There's something on the table they can still doubt or let go */
  canDoubt: boolean
  canGoOn: boolean
  canStartNext: boolean
}

export interface RelayTaskView {
  round: number
  step: number
  kind: RelayTaskKind
  /** The words to draw */
  phrase: string | null
  /** The drawing to guess */
  drawing: Drawing | null
  /** It's the secret phrase itself, not someone's guess */
  first: boolean
}

export type FlockStageName = 'answering' | 'sorting' | 'counted' | 'scores'

/** A round of Flock Together on the TV. */
export interface FlockView {
  stage: FlockStageName
  /** Which question it is, from 0: sent back with every tap */
  number: number
  count: number
  question: string
  deadline: string | null
  seats: FlockSeatView[]
  /** The answers, once the question has closed: the biggest flock first. Empty until then */
  flocks: FlockGroupView[]
  /** Who didn't answer, once it has closed */
  silent: string[]
  /** Who has just been handed the Odd Duck, once the flocks are counted */
  newDuck: string | null
}

export interface FlockSeatView {
  seatId: string
  name: string
  /** Has answered. Never what */
  done: boolean
  /** So far this round */
  feathers: number
  duck: boolean
  /** Once the round is over: what it gave them */
  points: number | null
}

export interface FlockGroupView {
  id: number
  /** The different ways they put it, as typed. Empty when the host has hidden them */
  answers: string[]
  members: { seatId: string; name: string }[]
  /** Put together by the host, so it can be taken apart */
  merged: boolean
  hidden: boolean
  /** Once counted: everyone in it earned a feather */
  feather: boolean
}

export interface FlockAnswerView {
  round: number
  question: number
  /** What this player said; null before they've answered */
  text: string | null
  canAnswer: boolean
}

export type BlendStageName = 'clues' | 'voting' | 'guessing' | 'scores'
export type BlendOutcome = 'gotAway' | 'namedIt' | 'caught' | 'calledOff'

/** A round of Blend In on the TV. Nothing in it says who the impostor is, or which word is the secret, until the result does. */
export interface BlendView {
  stage: BlendStageName
  /** Sent back with every clue */
  turn: number
  deadline: string | null
  topic: string
  words: string[]
  /** In the order they give clues. done: has voted. Never for whom */
  seats: { seatId: string; name: string; done: boolean }[]
  clues: BlendClueView[]
  /** Whose turn it is to give a clue */
  speaker: string | null
  /** Clues still to come, this one included */
  cluesLeft: number
  /** Once the vote is in */
  result: BlendResultView | null
}

export interface BlendClueView {
  turn: number
  seatId: string
  name: string
  /** Null when they ran out of time, or the host has hidden it */
  text: string | null
  hidden: boolean
}

export interface BlendResultView {
  impostor: string
  impostorName: string
  votes: { from: string; for: string; forName: string }[]
  /** Null while a caught impostor is having their one try at the word */
  outcome: BlendOutcome | null
  word: string | null
  guess: string | null
  /** What each seat took from the round; those who got nothing aren't in it */
  points: Record<string, number>
}

export interface BlendCardView {
  round: number
  turn: number
  impostor: boolean
  /** The secret word, or null for the impostor */
  word: string | null
  canClue: boolean
  canVote: boolean
  canGuess: boolean
  /** Who this player voted for, for their own phone only */
  vote: string | null
}

export type ButlerStageName = 'choosing' | 'clue' | 'opening' | 'scores'
export type DoorKind = 'empty' | 'find' | 'butler'
/** Gives this turn's clue, opens doors for it, or it's the other team's turn */
export type ButlerRole = 'hints' | 'opens' | 'waits'
export type ButlerOutcome = 'allFound' | 'caught' | 'outOfClues' | 'calledOff'

/** A round of Mind the Butler on the TV: a door says what's behind it once it's open, or once the round is over. */
export interface ButlerView {
  stage: ButlerStageName
  /** Two or three players, all on one side: everyone is a side of their own, and the others open their doors */
  together: boolean
  /** Which turn it is, from 0: sent back with every tap */
  turn: number
  /** Playing together: this one and the ones to come */
  turnsLeft: number | null
  /** The side whose turn it is, by its place in sides */
  up: number
  deadline: string | null
  sides: ButlerSideView[]
  doors: DoorView[]
  /** This turn's is the last one while doors are being opened */
  clues: ButlerClueView[]
  /** Doors opened this turn: sent back with every tap */
  opened: number
  /** How many have to point at a door before it can be opened */
  needed: number
  outcome: ButlerOutcome | null
  /** The team that won, once it's over. Playing together there isn't one */
  winner: number | null
}

export interface ButlerSideView {
  name: string
  clueGiver: string
  /** Who gives the clues has said yes */
  ready: boolean
  /** Doors it still has to find */
  left: number
  /** pointing: a door's number, or -1 for stopping here. points: once the round is over, what it gave them */
  seats: { seatId: string; name: string; pointing: number | null; points: number | null }[]
}

export interface DoorView {
  word: string
  open: boolean
  /** What's behind it and whose it is, or null while nobody may know */
  kind: DoorKind | null
  side: number | null
}

export interface ButlerClueView {
  turn: number
  side: number
  text: string | null
  count: number
  found: number
  hidden: boolean
}

export interface ButlerPartView {
  round: number
  role: ButlerRole
  /** Asked to give the clues: the floor plan is theirs when they say yes */
  asked: boolean
  /** The doors they know about, by number. All of them for who gives a team's clues, and none for the others. Playing together, their own */
  plan: { door: number; kind: DoorKind; side: number | null }[]
  /** Enough people are pointing at what they're pointing at */
  canOpen: boolean
}

/** Who gets to answer in Ring for Service (#186). */
export type RingStyle = 'everyone' | 'firstToRing'
export type RingStageName = 'ready' | 'asking' | 'answering' | 'told' | 'scores'

/** A round of Ring for Service on the TV (#176). */
export interface RingView {
  stage: RingStageName
  /** Whether everybody answers, or the first to ring (#186) */
  style: RingStyle
  /** Which question it is, from 0 (-1 before the first): sent back with every tap */
  number: number
  count: number
  /** All of it while it's going up: every screen shows the words in step. Once somebody rings early, only as far as it got */
  question: string | null
  /** There's more to come: somebody rang before the end */
  cut: boolean
  /** When its first word went up; null when it's all there, or has stopped */
  askedAt: string | null
  msPerWord: number
  /** When everyone answers: the moment the answers go up, in the server's time */
  opensAt: string | null
  /** When everyone answers: what there is to pick from. Which is right, and who picked it, only once it's told. The fastest first */
  answers: { number: number; text: string; right: boolean | null; picks: { seatId: string; name: string; ms: number; tips: number }[] }[]
  deadline: string | null
  /** Who's answering */
  rangBy: string | null
  rangByName: string | null
  /** What it isn't, and who thought so. `answer` is null when they ran out of time */
  tries: { name: string; answer: string | null }[]
  /** The right answer, once it's told, with a line about it */
  answer: string | null
  note: string | null
  gotBy: string | null
  gotByName: string | null
  /** out: has answered this question, or doesn't know it. points: once the round is over, what it gave them */
  seats: { seatId: string; name: string; tips: number; out: boolean; points: number | null }[]
  /** Too few people were left to play on */
  cutShort: boolean
}

/** A player's bell. */
export interface RingBellView {
  round: number
  question: number
  /** How many wrong answers there have been: sent back with the ring */
  try: number
  canRing: boolean
  /** The answers to pick from: for everyone who hasn't yet, or only for whoever rang */
  choices: { number: number; text: string }[]
  /** When everyone answers: which one they picked */
  picked: number | null
  /** There's no clock, so anyone can go on to the next question */
  canGoOn: boolean
}

export type HouseStageName = 'briefing' | 'night' | 'day' | 'verdict' | 'scores'
export type HousePart = 'guest' | 'culprit' | 'inspector' | 'housekeeper'

/** A game of Nobody Leaves This House on the TV (#178): only what everybody in the room may know. */
export interface HouseView {
  stage: HouseStageName
  house: string
  /** Why nobody can leave it */
  why: string
  /** Which night it is, or the day after it, from 1: sent back with every tap */
  night: number
  /** How many the storm lasts */
  nights: number
  deadline: string | null
  /** What has gone missing so far */
  loot: string[]
  /** How many there were at the start */
  culprits: number
  /** How many have tapped a name tonight, out of everyone upstairs. Never who */
  tapped: number
  upstairs: number
  /** What the last night brought. By day, until the next night */
  news: { line: string; taken: string | null; part: HousePart | null; suspects: string[] } | null
  seats: HouseSeatView[]
  /** Who the vote sent to the cellar, with the verdict. Null when they couldn't agree */
  sent: { name: string; part: HousePart } | null
  outcome: 'caught' | 'gotAway' | 'calledOff' | null
}

export interface HouseSeatView {
  seatId: string
  name: string
  /** What they were. Only for somebody in the cellar, and for everyone once it's over */
  part: HousePart | null
  inCellar: boolean
  /** Before the first night: they've read their card (#187) */
  ready: boolean
  /** By day: they've voted. For whom comes with the verdict */
  voted: boolean
  /** With the verdict: the name they voted for, or "nobody" */
  vote: string | null
  /** From the cellar: whom they suspect */
  knock: string | null
  points: number | null
}

/** A player's own part in it, and what they know that nobody else does. */
export interface HousePartView {
  round: number
  night: number
  part: HousePart
  /** What they tap tonight does nothing yet */
  practice: boolean
  /** For a culprit: who's in it with them */
  partners: string[]
  /** For the inspector: what they've found out */
  findings: { night: number; name: string; culprit: boolean }[]
  /** For the housekeeper: who'd be in the cellar without them */
  saved: string[]
  /** Before the first night: they haven't said yet that they've read their card */
  canReady: boolean
  canTap: boolean
  /** Whom they tapped tonight */
  tapped: string | null
  /** For the housekeeper: whom they can't sit with again */
  notTonight: string | null
  canVote: boolean
  canKnock: boolean
  knock: string | null
  /** Anyone can go on from the verdict, since there's no clock to do it */
  canGoOn: boolean
}

export type WitStageName = 'writing' | 'voting' | 'counted' | 'scores'

/** A round of Best Served Witty on the TV (#177). */
export interface WitView {
  stage: WitStageName
  /** Which course is being served, from 0 (-1 while everyone writes): sent back with every tap */
  number: number
  count: number
  deadline: string | null
  prompt: string | null
  answers: WitAnswerView[]
  /** Only one of them had an answer, so there was no vote */
  uncontested: boolean
  /** Never who: whoever isn't a voter wrote one of the answers */
  votesIn: number
  voters: number
  /** done: while everyone writes, they've answered all of theirs. points: once the round is over, what it gave them */
  seats: { seatId: string; name: string; done: boolean; laughs: number; points: number | null }[]
  /** Too few people were left to vote */
  cutShort: boolean
}

export interface WitAnswerView {
  number: number
  /** Null when the host has hidden it, or they had nothing to say */
  text: string | null
  hidden: boolean
  /** They had nothing to say. Only told with the names */
  blank: boolean
  /** Who wrote it, and what it got, once the votes are counted */
  by: string | null
  laughs: number | null
}

export interface WitPartView {
  round: number
  /** This player's prompts without an answer yet */
  toWrite: { course: number; prompt: string }[]
  /** How many they got in all */
  prompts: number
  /** Which answer on the TV is theirs */
  mine: number | null
  canVote: boolean
  vote: number | null
  /** There's no clock, so anyone can go on from the result */
  canGoOn: boolean
}

export type PinchStageName = 'writing' | 'picking' | 'told' | 'scores'

/** A round of A Pinch of Truth on the TV (#179). */
export interface PinchView {
  stage: PinchStageName
  /** Which question it is, from 0: sent back with every tap */
  number: number
  count: number
  deadline: string | null
  question: string | null
  /** Once everyone has written: what there is to pick from */
  options: PinchOptionView[]
  /** Once it's told: one more true thing about it */
  note: string | null
  /** done: they've written, or picked. points: once the round is over, what it gave them */
  seats: { seatId: string; name: string; done: boolean; pinches: number; points: number | null }[]
  /** Too few people were left */
  cutShort: boolean
}

export interface PinchOptionView {
  number: number
  /** Null while the host has it hidden */
  text: string | null
  hidden: boolean
  /** Only once it's told, like who made it up (nobody: the truth, or the house's own) and who picked it */
  true: boolean | null
  by: string[]
  believers: string[]
}

export interface PinchPartView {
  round: number
  canWrite: boolean
  wrote: string | null
  /** Which option is theirs, and so can't be picked */
  mine: number | null
  canPick: boolean
  pick: number | null
  /** There's no clock, so anyone can go on from the result */
  canGoOn: boolean
}

export type BetweenStageName = 'writing' | 'placing' | 'shown' | 'scores'

/** A round of Somewhere Between on the TV (#180). */
export interface BetweenView {
  stage: BetweenStageName
  /** Which turn it is, from 0 (-1 while everyone writes): sent back with every tap */
  number: number
  count: number
  deadline: string | null
  turn: BetweenTurnView | null
  /** How far from the point a marker can be for 4 marks, 3, 2 and 1 */
  near: number[]
  /** done: they've written all of theirs, or put their marker down. points: once the round is over, what it gave them */
  seats: { seatId: string; name: string; done: boolean; marks: number; points: number | null }[]
  /** For two, who play together: all the marks there were to get */
  best: number | null
  /** There weren't two people left */
  cutShort: boolean
}

export interface BetweenTurnView {
  /** Whoever gave the clue */
  seatId: string
  name: string
  left: string
  right: string
  /** Null while the host has it hidden */
  clue: string | null
  hidden: boolean
  /** Where it was, from 0 to 100: only once it's shown, like what the clue was worth and where everybody looked */
  point: number | null
  forClue: number | null
  markers: BetweenMarkerView[]
}

export interface BetweenMarkerView {
  seatId: string
  name: string
  at: number
  marks: number
}

export interface BetweenPartView {
  round: number
  /** This player's lines without a clue yet */
  toWrite: { turn: number; left: string; right: string; point: number }[]
  /** How many they got in all */
  lines: number
  /** While their own clue is on the TV: where its point is */
  point: number | null
  canPlace: boolean
  marker: number | null
  /** There's no clock, so anyone can go on once it's shown */
  canGoOn: boolean
}

export type SlipStageName = 'ready' | 'talking' | 'buzzed' | 'scores'
export type SlipRole = 'describer' | 'guesser' | 'buzzer'
export type SlipCardResult = 'guessed' | 'slipped' | 'skipped' | 'outOfTime'

/** A round of Slip-Up on the TV, which the guessers are looking at: the phrase being described isn't in it. */
export interface SlipView {
  stage: SlipStageName
  /** Which turn it is, from 0: sent back with every tap */
  turn: number
  turnCount: number
  /** Which phrase of the turn it is, from 1: sent back with every tap */
  card: number
  deadline: string | null
  /** What's left on the clock while it stands still */
  pausedSeconds: number | null
  /** This turn's, on top of no "um" */
  rule: string | null
  describer: { seatId: string; name: string } | null
  buzzedBy: { seatId: string; name: string } | null
  sides: SlipSideView[]
  /** This turn's phrases that are done with. Between turns, the last one's */
  cards: { phrase: string; result: SlipCardResult }[]
  /** Who described those */
  cardsBy: string | null
  /** Too few people were left to play on */
  cutShort: boolean
}

export interface SlipSideView {
  name: string
  /** It's a team, and not one player on their own */
  team: boolean
  points: number
  /** role: in this turn, null once the round is over. points: once it's over, what it gave them */
  seats: { seatId: string; name: string; role: SlipRole | null; points: number | null }[]
}

export interface SlipPartView {
  round: number
  role: SlipRole
  /** For whoever describes it, and for the buzzers, who have to know which words are out. Never for a guesser */
  phrase: string | null
  skipsLeft: number
}
