import type { PlayerView, StageView } from './types'

/**
 * The live "What now?" guide. A pure function of what the screen already knows
 * (phase, act, step, and for a guest their own dossier), so it never needs its own
 * server call and always matches the moment.
 *
 * Wording principle: say what is happening, then what to do, in the order to do it.
 */
export interface Guide {
  /** One line: where we are in the evening. */
  title: string
  /** What to do now, in order. */
  steps: string[]
  /** An optional tip, shown smaller. */
  tip?: string
}

/** The evening at a glance, in order. Used by the live guide's progress line and the printable guide. */
export const EVENING = [
  { id: 'lobby', label: 'Arrive and choose characters' },
  { id: 'castReveal', label: 'Meet the suspects' },
  { id: 'prologue', label: 'The prologue: the murder' },
  { id: 'act', label: 'Acts: a scene, then mingling' },
  { id: 'accusation', label: 'Accusations' },
  { id: 'reveal', label: 'The reveal' },
  { id: 'goals', label: 'Secret goals' },
  { id: 'awards', label: 'Awards' },
] as const

/** For the big screen. `host` adds the host's to-do items. */
export function stageGuide(stage: StageView, host: boolean): Guide {
  const act = `Act ${stage.actNumber} of ${stage.actCount}`
  switch (stage.phase) {
    case 'lobby':
      return {
        title: 'Before the party',
        steps: host
          ? [
              'Guests join by scanning the QR code or typing the party code on their phones.',
              'Each guest picks a character (or you press "Auto-assign" later). They can read who they are and what to wear, but their secrets stay locked until the evening begins.',
              'Optional: print the party kit (name tags, character booklets) and the how-to-play sheet.',
              'Optional: press "Use my phone as a remote" to run the evening from your phone, then hide the controls on this screen. Press "Enable sound on this screen" first so the TV can play the story.',
              'When everyone is here, press "Begin the evening".',
            ]
          : ['Scan the QR code or go to the join page and type the party code.', 'Pick a character on your phone. Dress the part if you like!'],
        tip: 'Characters nobody takes are played by the narrator, so you can start with as few as the minimum number of players.',
      }
    case 'castReveal':
      return {
        title: 'Meet the suspects',
        steps: [
          'Everyone opens their phone and reads their dossier: who they are, their alibi, their goals, and their secrets.',
          'Go round the room: each guest introduces their character in one or two sentences, using the public bio. Stay in character!',
          ...(host
            ? [
                'Use "🎲 Spin" or "Spotlight" to show whose turn it is. Characters the narrator plays get a turn too: the narrator introduces them.',
                'When everyone has introduced themselves, press "Play the prologue".',
              ]
            : []),
        ],
        tip: 'Never show your phone to anyone. Everything on it is private to your character.',
      }
    case 'prologue':
      return {
        title: 'The prologue',
        steps: [
          'Watch and listen: the narrator sets the scene and the murder happens.',
          ...(host ? ['When it ends, press "Begin Act One".'] : []),
        ],
      }
    case 'act':
      if (stage.actStep === 'cinematic')
        return {
          title: `${act}: ${stage.actTitle ?? ''} (the scene)`,
          steps: [
            'Watch the scene. Characters played by the narrator speak their lines here.',
            'New clues and, sometimes, newly unlocked secrets arrive when the investigation starts.',
            ...(host ? ['When the scene ends, press "Start mingling".'] : []),
          ],
        }
      return {
        title: `${act}: ${stage.actTitle ?? ''} (investigate)`,
        steps: [
          'Mingle in character until the timer runs out. Question each other about alibis, motives and the clues.',
          'Guests: check your phone. If it shows lines under "Say this aloud during this act", find a good moment to say them.',
          'Read new clues as they appear. More are found halfway through.',
          'Once per act, anyone can confront a suspect with a clue from their phone (Clues tab). And keep your "who looks guiltiest?" pick up to date: the big screen shows the totals.',
          ...(stage.ai.npcQuestions ? ['Question the characters nobody is playing from the Question tab. The whole room hears the answer.'] : []),
          ...(host
            ? [
                'Use "🎲 Spin" to hand the floor to someone who hasn\'t spoken yet: the big screen shows a question for them and a 90-second turn. Narrator-played characters take turns too.',
                `Pause or add time if a conversation is going well. When the timer ends, press "${stage.actNumber < stage.actCount ? `End Act ${stage.actNumber}` : 'Time for accusations'}".`,
              ]
            : []),
        ],
        tip: stage.prompts[0] ? `Stuck for something to say? Try: “${stage.prompts[0]}”` : undefined,
      }
    case 'accusation':
      return {
        title: 'Accusations',
        steps: [
          'Everyone privately chooses who did it, why and how, on their phone, then locks it in.',
          'You can change your mind until the host reveals the truth.',
          ...(host ? ['When everyone has locked in (the big screen counts), press "Reveal the truth".'] : []),
        ],
        tip: 'The murderer accuses someone else: they score a point for everyone they fool.',
      }
    case 'reveal':
      return {
        title: 'The reveal',
        steps: [
          'Watch the big screen: the accusations one by one, then the innocent are crossed off until two are left, and then the killer is unmasked and the whole story is told.',
          ...(host ? ['The button always says what comes next. Take your time: let people gasp, and let the accused say something.'] : []),
        ],
      }
    case 'goals':
      return {
        title: 'Secret goals',
        steps: [
          'One guest at a time: everybody finally sees the goals they were chasing all evening.',
          'The game settles the ones it can. For the others, that guest says how they did it, and everybody else votes on their phone. A tie goes to the guest.',
          'Every goal pulled off is a point.',
          ...(host ? ['Press "Next guest" when the votes are in, and "On to the awards" after the last one.'] : []),
        ],
      }
    case 'awards':
      return {
        title: 'Awards',
        steps: ['Vote on your phone for the best performance and the best costume.', ...(host ? ['When the votes are in, press "Close voting & announce".'] : [])],
      }
    case 'finished':
      return {
        title: 'That’s a wrap',
        steps: host ? ['Share the recap page with your guests: the cast, the solution, everyone’s secrets and the scores.'] : ['Thanks for playing! The host may share a recap page with everything that happened.'],
      }
  }
}

/** People can come and go until the truth is out. After that everyone's part is over. */
export const canComeAndGo = (stage: StageView) => stage.phase !== 'reveal' && stage.phase !== 'goals' && stage.phase !== 'awards' && stage.phase !== 'finished'

/** What the host is asked before taking somebody out (#188), or null once it's too late for that. */
export function whenSomebodyLeaves(stage: StageView): ((person: { seatId: string }) => string) | null {
  if (!canComeAndGo(stage)) return null
  return ({ seatId }) => {
    const playing = stage.players.find((p) => p.seatId === seatId)?.characterId
    const character = stage.cast.find((c) => c.characterId === playing)?.name
    return stage.phase !== 'lobby' && character ? `The narrator takes over ${character}?` : 'Take them off the list?'
  }
}

/** For a guest's phone: the same moment, but personal. */
export function playerGuide(view: PlayerView): Guide {
  const stage = view.stage
  const d = view.dossier
  const lines = d?.linesThisAct ?? []
  const spotlightMe = stage.spotlight?.seatId === view.seatId

  if (view.openCharacters.length > 0)
    return {
      title: 'You arrived in the middle of it',
      steps: [
        'Choose who you will be from the characters nobody is playing.',
        'Read your dossier: who you are, your alibi, your goals and your secrets. Then tell the room who you are.',
        'The Clues tab has everything that has been found so far. You can still name the killer and win.',
      ],
    }

  switch (stage.phase) {
    case 'lobby':
      return {
        title: 'Before the party',
        steps: d
          ? [`You are ${d.character.name}. Read "What to wear" and dress the part if you can.`, 'Press "I\'m ready" when you are. Your secrets unlock when the evening begins.']
          : ['Choose a character from the list, or let the host assign one.'],
      }
    case 'castReveal':
      return {
        title: 'Meet the suspects',
        steps: [
          'Read your whole dossier now: Who you are, Your alibi, Your goals, and the Secrets tab.',
          spotlightMe
            ? 'You’re in the spotlight: introduce your character to the room using “What everyone knows about you”.'
            : 'When it’s your turn, introduce your character in a sentence or two. Stay in character from now on!',
        ],
        tip: 'Keep your phone to yourself. Everything on it is private.',
      }
    case 'act':
      if (stage.actStep === 'cinematic') return { title: 'Watch the scene', steps: ['Look up at the big screen and listen. The investigation starts right after.'] }
      return {
        title: `Investigate: ${stage.actTitle ?? ''}`,
        steps: [
          lines.length
            ? `You have ${lines.length} line${lines.length === 1 ? '' : 's'} to say aloud this act (on your Dossier tab). Say ${lines.length === 1 ? 'it' : 'them'} when the moment feels right: when someone questions you, or when the spotlight is on you.`
            : 'You have no scripted lines this act: improvise in character.',
          'Talk to everyone. Ask about alibis and motives; work towards your goals (on your Dossier tab): each is worth a point.',
          `Check the Clues tab${view.myClues.some((c) => c.isPrivate) ? ': some clues were given only to you. Share one with everyone if it helps you' : ''}.`,
          view.canConfront
            ? 'Found something damning? Press "⚖️ Confront someone with this" under a clue: it goes on the big screen and they must answer. Once per act.'
            : 'You have used this act\'s confrontation. You get a new one next act.',
          d?.isMurderer
            ? 'You’re the killer: lie, deflect and steer suspicion onto someone else. Don’t get caught!'
            : 'Keep your secrets unless revealing one helps clear your name. See "Secrets" below.',
        ],
        tip: spotlightMe ? 'You’re in the spotlight right now: the room is listening to you.' : undefined,
      }
    case 'accusation':
      return {
        title: 'Name the killer',
        steps: d?.isMurderer
          ? ['Accuse someone else to cover your tracks. You earn a point for every guest you fool.']
          : ['On the Accuse tab, choose who did it, why and how, then lock it in. You can change it until the reveal.', 'Points: 3 for the killer, 1 for the motive, 1 for the method.'],
      }
    case 'goals':
      if (stage.goals?.seatId === view.seatId)
        return {
          title: 'The floor is yours',
          steps: ['Everybody can see your goals now. Tell them how you pulled each one off: the best moment to brag you will ever have.', 'The others vote. A tie goes to you, and every goal is a point.'],
        }
      return stageGuide(stage, false)
    default:
      return stageGuide(stage, false)
  }
}

/** Answers to the questions new groups ask most, shown in the live guide and on the printable sheet. */
export const FAQ: { q: string; a: string }[] = [
  {
    q: 'When do I say the lines on my phone?',
    a: 'During the investigation (mingling) of the act they belong to. There’s no fixed moment: say them when someone questions you, when the topic comes up, or when the host puts you in the spotlight. Lines for the characters nobody is playing are spoken by the narrator during the scenes.',
  },
  {
    q: 'My dossier says to keep my secrets. How do they ever come out?',
    a: 'Three ways. (1) You choose to reveal one with the “Reveal to everyone” button on the Secrets tab, for example to explain a suspicious clue or clear your name. It then appears on the big screen. (2) Other guests uncover them: many clues hint at someone’s secret, so when you’re confronted with evidence, it’s good play to confess in character. (3) Everything comes out at the end: the recap page shows every secret. Some secrets only “surface” in later acts; your phone tells you when.',
  },
  {
    q: 'Is there a penalty for revealing a secret?',
    a: 'Only if keeping it is one of your goals: your Secrets tab says so next to it, and telling it costs you that point. Most secrets make you look guilty without making you the killer, so confessing one can still be a smart move. Only the killer’s real secret is truly dangerous to reveal.',
  },
  {
    q: 'What are my goals for?',
    a: 'Everybody has three, and nobody knows yours. Each one you pull off is worth a point. Your Dossier tab says how each is decided: some the game can tell by itself (naming the killer, staying out of trouble), and for the rest you tell your story at the end and the table votes.',
  },
  {
    q: 'Can I lie?',
    a: 'Yes, everyone can. The killer must lie. But never show your phone to anyone.',
  },
  {
    q: 'What are private clues and puzzles?',
    a: 'Some clues are given to just one character. You can keep them or press Share to show everyone. Some clues are puzzles: solving one earns a point and reveals more information.',
  },
  {
    q: 'Is the killer always one of the guests?',
    a: 'With “Surprise me”, almost always. Each story has several versions with a different killer, and the version is dealt when the host begins the evening, from the characters guests chose, preferring one the host hasn’t played. If none fits and the host allowed it, the AI writes a version where a guest is the killer (about a minute). Otherwise the narrator plays the killer, and you must unmask them from the clues.',
  },
  {
    q: 'How does the spotlight work?',
    a: 'The host gives someone the floor, by name or with “🎲 Spin” (a random pick among those who haven’t spoken yet in this scene). The big screen shows a question card for them and a 90-second turn. Characters the narrator plays get turns too: the narrator speaks for them. Any guest can also confront another once per act with a clue: the clue goes on the big screen and the suspect has a minute to answer.',
  },
  {
    q: 'What is “Who looks guiltiest?”',
    a: 'During the acts, everyone can pick the character they currently suspect most, on the Clues tab. Change it as often as you like. The big screen shows only the totals. Once the killer is unmasked, “How close were we?” shows whom everybody suspected and when. It’s for fun and for drama; only your final accusation scores.',
  },
  {
    q: 'Can the host run the evening from their phone?',
    a: 'Yes. On the big screen, press “Use my phone as a remote” and scan the code (sign in with your host account). Your phone gets every host button plus your to-do list for each moment, and the big screen can hide its controls. Tap “Enable sound on this screen” on the TV first, because browsers only play sound after a tap on that screen.',
  },
  {
    q: 'What if someone is late, or has to leave early?',
    a: 'Somebody who arrives after the evening has begun joins with the same code and takes over a character nobody is playing, right up to the accusations. If a guest has to go, the host presses “Had to leave” next to their name (under “👥 Guests” on the big screen, or on the remote): the narrator takes over their character, and the clues only they had go to the table so nothing is lost.',
  },
  {
    q: 'I’m not in the room with the others. How do I see the big screen?',
    a: 'Press “📺 See the TV” at the top of your phone. You get what’s on the big screen, and can send a cheer. “📱 Back to my phone” takes you to your dossier again, just as you left it; the button says so when there’s something new there. The sound starts off: turn it on at the top if nobody near you has the TV on.',
  },
  {
    q: 'How does scoring work?',
    a: 'At the accusation: 3 points for naming the killer, 1 for the motive, 1 for the method, plus 1 per puzzle solved. The killer scores 1 for every guest who didn’t name them. Everybody gets 1 for each of their secret goals they pull off. Everyone also votes for best performance and best costume.',
  },
]
