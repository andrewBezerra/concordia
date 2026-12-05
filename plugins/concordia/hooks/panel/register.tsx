import { atom, read, update } from 'claude-code'
import type { EngineInterface, On, Register, RenderInput, ThemeKey, Timer } from 'claude-code'

import type { AgentBirth, AgentProgress, AgentRow, BackgroundSession, CiState, ConversationLine, ProjectCiTime, TokensSummary } from '../../types'

import { agentFacts, agentsCard, bar, ciCard, decisionsCard, FINISHED, SYMBOL, tokensCard, type AgentFace, type Card, type Tone } from './cards'
import { elapsed, STATUS_NAME } from './cards'
import { ciPollIsDue, explainGhFailure, explainGhStartFailure, isFinished, statusLine, summarize, type Check, OPEN_PRS_QUERY, parseOpenPrs, type OpenPr } from './ci-state'
import { mainWorkflow, measure, needsMeasuring, remember, type Job, type Run, type RunWithJobs } from './ci-times'
import { conversationLines, SCREEN_LINES } from './conversation'
import { isCurrentProgress, parseProgress, progressFileName } from './progress'
import { isMissingFile, parseDecisions, type Decision } from './decisions'
import { exclusive, safely } from './safely'
import { altOf, animates, FRAME_MS, frameAt, icon, RASTER, rasterCells, roleOf, sprite, stateOf, toSvg } from './sprites'
import { composeStatus } from './status'
import { add, addAgentTokens, promptExcerpt, summarizeTokens, tokensReport, tokensStatusLine, total, usageTotal, WINDOW, zero, type PartialRecord, type PromptRecord } from './tokens-stats'

// The one hooks module of the plugin. The command hooks in hooks.json are the gate; this is the panel. Everything that
// touches $ is in this file, because the engine refuses a module that passes $ across an import: the other files here
// are plain functions, tested on their own.

// ---- The shared status line. Each part lives in $.state, so a reload of the module keeps both.

const ciPart = atom({ plugin: 'concordia', key: 'statusCi' } as const, null as string | null)
const tokensPart = atom({ plugin: 'concordia', key: 'statusTokens' } as const, null as string | null)

async function setStatus($: EngineInterface, part: 'ci' | 'tokens', text: string | undefined): Promise<void> {
  if (part === 'ci') await update($, ciPart, () => text ?? null)
  else await update($, tokensPart, () => text ?? null)
  $.ui.status(composeStatus(await read($, ciPart), await read($, tokensPart)))
}

// ---- Agents. The subagents of this session and the background sessions. An agent's percentage only appears when the
// agent itself writes it to a progress file: the API has no percentage, and the panel never invents one from the status
// or the elapsed time. Its tokens are the sum of what each of its turns reported (turn.complete with its agentId).
//
// The file: ~/.claude/concordia/agent-progress/<slug of the agent's description>.json, documented in the README.

const AGENTS_PANE = 'concordia-agents'
const AGENT_SCREEN = 'concordia-agent'
const AGENTS_PERIOD_MS = 2_000
const SESSIONS_PERIOD_MS = 10_000
const WIDE_BAR = 20

const births = atom({ plugin: 'concordia', key: 'agentBirths' } as const, {} as Record<string, AgentBirth>)
// When the engine announced each agent's end (SubagentStop), by agent id: $.agent.list() keeps saying "running" until the
// main session reads the end notification, which in a long turn can take hours.
const stops = atom({ plugin: 'concordia', key: 'agentStops' } as const, {} as Record<string, number>)
// The tokens each subagent spent so far, by agent id, summed from its turns.
const agentTokens = atom({ plugin: 'concordia', key: 'agentTokens' } as const, {} as Record<string, number>)
const agents = atom({ plugin: 'concordia', key: 'agents' } as const, [] as AgentRow[])
const sessions = atom({ plugin: 'concordia', key: 'sessions' } as const, [] as BackgroundSession[])

// The agent on the screen and the end of its conversation, or why it could not be read.
const openAgentId = atom({ plugin: 'concordia', key: 'openAgent' } as const, null as string | null)
const conversation = atom({ plugin: 'concordia', key: 'conversation' } as const, [] as ConversationLine[])
const conversationError = atom({ plugin: 'concordia', key: 'conversationError' } as const, null as string | null)

function progressLine(p: AgentProgress): string {
  const percent = Math.round((100 * p.done) / p.total)
  return `${bar(p.done / p.total, WIDE_BAR)} ${percent}% (${p.done} of ${p.total})` + (p.step ? ` · ${p.step}` : '')
}

async function progressFolder($: EngineInterface): Promise<string | undefined> {
  const home = (await $.env.get('USERPROFILE')) ?? (await $.env.get('HOME'))
  return home ? `${home}/.claude/concordia/agent-progress` : undefined
}

// A file older than the agent is another run's, left under the same description. Without a start time there is no way
// to tell, so no progress shows rather than perhaps a stale one.
async function readProgress($: EngineInterface, folder: string, description: string, startedAt: number | undefined): Promise<AgentProgress | undefined> {
  const name = progressFileName(description)
  if (!name || startedAt === undefined) return undefined
  try {
    const path = `${folder}/${name}`
    if (!isCurrentProgress((await $.fs.stat(path)).mtimeMs, startedAt)) return undefined
    return parseProgress(await $.fs.read(path))
  } catch {
    return undefined
  }
}

// A finished subagent can be resumed by a message under the same id: the end recorded for it no longer holds.
async function forgetStop($: EngineInterface, id: string | undefined): Promise<void> {
  try {
    if (id && id in (await read($, stops))) await update($, stops, ({ [id]: _gone, ...rest }) => rest)
  } catch {
    // The agent keeps showing as the list says.
  }
}

async function refreshAgents($: EngineInterface): Promise<void> {
  const list = await $.agent.list()
  const known = await read($, births)
  const folder = await progressFolder($)
  const shown = await read($, agents)
  const stopped = await read($, stops)
  const spent = await read($, agentTokens)
  const rows: AgentRow[] = []
  for (const a of list) {
    const birth = known[a.id]
    // The list's own end wins; otherwise the end the engine announced makes it finished even while the list says running.
    const listEnded = FINISHED.has(a.status)
    const stoppedAt = listEnded ? undefined : stopped[a.id]
    const status = stoppedAt === undefined ? a.status : 'completed'
    // A finished agent writes nothing more: its last progress stands.
    const before = shown.find(row => row.id === a.id)
    const last = before?.progress
    rows.push({
      id: a.id,
      description: a.description,
      type: a.type,
      status,
      model: birth?.model,
      startedAt: birth?.startedAt,
      endedAt: stoppedAt ?? (listEnded ? (before?.endedAt ?? Date.now()) : undefined),
      progress: listEnded ? last : folder ? await readProgress($, folder, a.description, birth?.startedAt) : undefined,
      tokens: spent[a.id],
    })
  }
  await update($, agents, () => rows)
  await refreshOpenScreen($)
  await safely(() => syncAnimation($))()
}

async function readConversation($: EngineInterface, id: string): Promise<void> {
  const messages = await $.session.messages({ agentId: id })
  if ('deny' in messages) {
    await update($, conversationError, () => messages.deny)
    return
  }
  await update($, conversationError, () => null)
  await update($, conversation, () => conversationLines(messages))
}

// Only while the screen is open: closed, the timer reads nobody's conversation.
async function refreshOpenScreen($: EngineInterface): Promise<void> {
  const id = await read($, openAgentId)
  if (id === null) return
  if ((await $.ui.panes()).some(p => p.id === AGENT_SCREEN)) await readConversation($, id)
  else await update($, openAgentId, () => null)
}

/** Opens the screen of an agent of this session; false when it is not on the list. */
async function openAgent($: EngineInterface, id: string): Promise<boolean> {
  const agent = (await $.agent.list()).find(a => a.id === id)
  if (!agent) return false
  await update($, conversation, () => [])
  await update($, openAgentId, () => id)
  await readConversation($, id)
  await $.ui.open({ id: AGENT_SCREEN, title: `Agent: ${agent.description}` })
  return true
}

async function refreshSessions($: EngineInterface): Promise<void> {
  try {
    const r = await $.process.run(['claude', 'agents', '--json'], { timeoutMs: 15_000 })
    if (r.exitCode !== 0) return
    const parsed = JSON.parse(r.stdout) as Array<Record<string, unknown>>
    const background = parsed
      .filter(s => s.kind === 'background')
      .map(s => ({
        name: String(s.name ?? s.id ?? 'unnamed'),
        folder: String(s.cwd ?? ''),
        kind: String(s.kind),
        status: String(s.state ?? s.status ?? '?'),
        startedAt: Number(s.startedAt ?? 0),
        waitingFor: typeof s.waitingFor === 'string' ? s.waitingFor : undefined,
      }))
    await update($, sessions, () => background)
  } catch {
    // No claude on PATH, or JSON that does not parse: the sessions section stays as it was.
  }
}

// The panel's card reads the agents too, so it counts as much as the two agent panes. Nothing open, nothing to read.
async function refreshAgentsIfShown($: EngineInterface): Promise<void> {
  if ((await $.ui.panes()).some(p => p.id === PANE || p.id === AGENTS_PANE || p.id === AGENT_SCREEN)) await refreshAgents($)
}

// Spawning `claude agents` costs a process, so it only runs while the pane that shows its answer is open.
async function refreshSessionsIfShown($: EngineInterface): Promise<void> {
  if ((await $.ui.panes()).some(p => p.id === AGENTS_PANE)) await refreshSessions($)
}

async function startAgents($: EngineInterface, isInteractive: boolean): Promise<void> {
  await $.command.register({ name: 'concordia-agents', description: 'Open the view of the subagents and background sessions, with their progress.' })
  await $.command.register({ name: 'concordia-agent', description: 'Open the screen of one subagent, by id, with what it is doing.', argumentHint: '<id>' })
  if (!isInteractive) return
  $.clock.every(AGENTS_PERIOD_MS, exclusive(safely(() => refreshAgentsIfShown($))))
  $.clock.every(SESSIONS_PERIOD_MS, exclusive(safely(() => refreshSessionsIfShown($))))
}

// ---- The agents' sprites. A character per agent beside its facts: a Raster of half blocks on the terminal, an SVG on
// the other surfaces, and a two-character icon where the room is too narrow for either. The state is always in the
// facts too, in words: a Raster has no alt text.

/** Below this many usable columns an agent gets its icon, not its sprite. */
const NARROW_COLUMNS = 60
/** The columns a card's border and padding take from the pane's body. */
const CARD_FRAME = 4
const SPRITE_PX = 36

// The `animate_sprites` setting (on by default), as the module was loaded with it.
let animationEnabled = true
// The clock that repaints the working agents' sprites, while one runs.
let animation: Timer | undefined
// The sprites whose blit was denied (`requestId|key`): no Raster is mounted there (an Svg surface, or the narrow icon), so
// the clock does not run for them until a render draws their Raster again.
const unmounted = new Set<string>()
// The frames painted since `checkedAt`, by which `syncAnimation` tells a clock the engine ended (a refused period ends an
// interval, and nothing tells the plugin) from one that runs.
let framesSinceCheck = 0
let checkedAt = 0
/** How long a running clock may go without a frame before it counts as ended. */
const STALL_MS = 4 * FRAME_MS

/** The frame to draw now: the clock's, or the first when animation is off. */
const currentFrame = () => (animationEnabled ? frameAt(Date.now()) : 0)

const spriteKey = (agentId: string) => `sprite:${agentId}`

// The panes that draw sprites: the panel's Agents card and the agents view.
const SPRITE_PANES = new Set(['concordia-panel', 'concordia-agents'])

async function shownSpritePanes($: EngineInterface): Promise<string[]> {
  return (await $.ui.panes()).filter(p => p.isShown && SPRITE_PANES.has(p.id)).map(p => p.id)
}

const workingAgents = (rows: readonly AgentRow[]) => rows.filter(a => stateOf(a.status) === 'working')

const site = (requestId: string, agentId: string) => `${requestId}|${spriteKey(agentId)}`

/** The sprites the clock would repaint: each working agent on each shown pane, less those with no Raster mounted. */
async function spriteSites($: EngineInterface): Promise<{ requestId: string; agent: AgentRow }[]> {
  const panes = await shownSpritePanes($)
  const working = workingAgents(await read($, agents))
  return panes.flatMap(requestId => working.filter(a => !unmounted.has(site(requestId, a.id))).map(agent => ({ requestId, agent })))
}

const shouldAnimate = (sites: readonly unknown[]) => animates({ enabled: animationEnabled, shownPanes: sites.length, working: sites.length })

/** One frame: the working agents' Rasters repainted in place, with no redraw. A denied blit marks its sprite unmounted. */
async function paintFrame($: EngineInterface): Promise<void> {
  framesSinceCheck++
  const sites = await spriteSites($)
  if (!shouldAnimate(sites)) return stopAnimation()
  const frame = currentFrame()
  let taken = 0
  for (const { requestId, agent } of sites) {
    // A blit that throws took nothing either: counted as taken, it would keep the clock running on a sprite it never paints.
    const result = await $.ui.blit({ requestId, key: spriteKey(agent.id), cells: rasterCells(sprite(roleOf(agent.type), 'working', frame)) }).catch(() => ({ deny: true }))
    if (result?.deny) unmounted.add(site(requestId, agent.id))
    else taken++
  }
  if (taken === 0) stopAnimation()
}

function stopAnimation(): void {
  animation?.cancel()
  animation = undefined
}

/**
 * Starts the clock when something on screen should move, and stops it when nothing does. A clock that painted no frame
 * for a while was ended by the engine, so it is started again.
 */
async function syncAnimation($: EngineInterface): Promise<void> {
  if (!shouldAnimate(await spriteSites($))) return stopAnimation()
  const now = await $.clock.now()
  if (animation && framesSinceCheck === 0 && now - checkedAt >= STALL_MS) stopAnimation()
  if (!animation || framesSinceCheck > 0) {
    framesSinceCheck = 0
    checkedAt = now
  }
  animation ??= $.clock.every(FRAME_MS, exclusive(safely(() => paintFrame($))))
}

type PaneRender = RenderInput<'Pane'>

/** The columns a pane's tree can use, less what wraps it: the body's, the surface's, or a common width. */
function usableColumns(e: PaneRender, inset: number): number {
  return (e.props.bodyColumns || e.viewport?.columns || 80) - inset
}

function drawFace($: EngineInterface, e: PaneRender, agentId: string, face: AgentFace, tone: Tone, wide: boolean) {
  if (!wide) {
    const { Text } = $.ui.resolve(e)
    return (
      <Text color={COLOR[tone]} bold>
        {icon(face.role, face.state, currentFrame())}
      </Text>
    )
  }
  const grid = sprite(face.role, face.state, currentFrame())
  if (e.surface === 'terminal') {
    const { Raster } = $.ui.resolve(e)
    unmounted.delete(site(e.requestId, agentId))
    return <Raster key={spriteKey(agentId)} columns={RASTER.columns} rows={RASTER.rows} cells={rasterCells(grid)} />
  }
  if (e.surface === 'mobile' || e.surface === 'desktop' || e.surface === 'vscode') {
    const { Svg } = $.ui.resolve(e)
    return <Svg source={toSvg(grid)} alt={altOf(face.role, face.state)} width={SPRITE_PX} height={SPRITE_PX} />
  }
  return null
}

/** An agent as a character: the sprite on the left, then its name, its facts, its progress and the way to its screen. */
function drawAgent($: EngineInterface, e: PaneRender, agentId: string, face: AgentFace, tone: Tone, progress: string | undefined, inset: number) {
  const { Box, Button, Text } = $.ui.resolve(e)
  const wide = usableColumns(e, inset) >= NARROW_COLUMNS
  return (
    <Box flexDirection="row">
      <Box flexShrink={0}>{drawFace($, e, agentId, face, tone, wide)}</Box>
      <Box flexDirection="column" marginLeft={wide ? 2 : 1} flexGrow={1}>
        <Text bold wrap="truncate-end">
          {face.name}
        </Text>
        <Text color={COLOR[tone]} wrap="truncate-end">
          {face.facts}
        </Text>
        {progress && (
          <Text dimColor wrap="truncate-end">
            {progress}
          </Text>
        )}
        <Button key={`view:${agentId}`} plain onPress={safely(() => openAgent($, agentId))}>
          see what it is doing ›
        </Button>
      </Box>
    </Box>
  )
}

function registerAgents(on: On): void {
  // $.agent.list() has neither the model nor the start time, so they are kept when the agent starts. next comes first
  // and nothing after it throws: the panel never stops or repeats an agent's start. No .catch for the same reason: one
  // that called next again could start the agent twice.
  on('agent.spawn', async ($, e, next) => {
    // Before next: the agent can write its first progress file before next resolves.
    const startedAt = Date.now()
    const started = await next(e)
    try {
      if (started && !started.deny && started.agentId) {
        const id = started.agentId
        await update($, births, current => ({ ...current, [id]: { model: started.model, startedAt } }))
      }
    } catch {
      // Without the model and the time, the agent shows with its status alone.
    }
    return started
  })

  // The end of a subagent, as the engine announces it when the agent stops, not when the main session reads the
  // notification. Remembered by id; nothing here may stop the event, so it always goes on.
  on('classic.SubagentStop', async ($, e, next) => {
    try {
      if (e.agent_id) await update($, stops, current => ({ ...current, [e.agent_id]: Date.now() }))
    } catch {
      // Without it the agent shows as the list says.
    }
    return next(e)
  })

  // A finished subagent can be resumed by a message under the same id. The types do not say SubagentStart fires then,
  // so a tool the agent itself uses (PostToolUse with its agent_id) clears the end too.
  on('classic.SubagentStart', async ($, e, next) => {
    await forgetStop($, e.agent_id)
    return next(e)
  })
  on('classic.PostToolUse', async ($, e, next) => {
    await forgetStop($, e.agent_id)
    return next(e)
  })

  on('command.run', { command: 'concordia-agents' }, async $ => {
    await safely(() => refreshAgents($))()
    await $.ui.open({ id: AGENTS_PANE, title: 'Concordia agents' })
    void safely(() => refreshSessions($))()
    return {}
  })

  on('command.run', { command: 'concordia-agent' }, async ($, e) => {
    const id = e.args.trim()
    return (await openAgent($, id)) ? {} : { text: `No agent ${id} in this session.` }
  })

  on('ui.render', { component: 'Pane', requestId: AGENT_SCREEN }, async ($, e) => {
    const { Box, Button, Text } = $.ui.resolve(e)
    const id = await read($, openAgentId)
    const lines = await read($, conversation)
    const problem = await read($, conversationError)
    const agent = (await read($, agents)).find(a => a.id === id)
    return (
      <Box flexDirection="column">
        {agent && <Text bold>{(STATUS_NAME[agent.status] ?? agent.status) + (agent.progress ? ` · ${progressLine(agent.progress)}` : '')}</Text>}
        {problem && <Text color="error">{`Could not read the conversation: ${problem}`}</Text>}
        {!problem && lines.length === 0 && <Text dimColor>No messages yet.</Text>}
        {lines.length === SCREEN_LINES && <Text dimColor>{`The last ${SCREEN_LINES} lines.`}</Text>}
        {lines.map(l => (
          <Box marginTop={l.kind === 'text' ? 1 : 0}>
            <Text color={l.kind === 'error' ? 'error' : undefined} dimColor={l.kind === 'request' || l.kind === 'tool'} wrap="wrap">
              {(l.kind === 'tool' || l.kind === 'error' ? '› ' : '') + l.text}
            </Text>
          </Box>
        ))}
        <Box marginTop={1}>
          <Button key="close" role="dismiss" onPress={safely(() => $.ui.close({ id: AGENT_SCREEN }))}>
            Close
          </Button>
        </Box>
      </Box>
    )
  })

  on('ui.render', { component: 'Pane', requestId: AGENTS_PANE }, async ($, e) => {
    const { Box, Text } = $.ui.resolve(e)
    const list = await read($, agents)
    const background = await read($, sessions)
    const now = Date.now()
    const finished = list.filter(a => FINISHED.has(a.status)).length

    return (
      <Box flexDirection="column">
        <Text bold>Subagents of this session</Text>
        {list.length === 0 && <Text dimColor>No subagents in this session.</Text>}
        {list.length > 0 && <Text>{`${bar(finished / list.length, WIDE_BAR)} ${finished} of ${list.length} finished`}</Text>}
        <Box flexDirection="column" rowGap={1} marginTop={list.length > 0 ? 1 : 0}>
        {list.map(a =>
          drawAgent(
            $,
            e,
            a.id,
            { role: roleOf(a.type), state: stateOf(a.status), name: a.description, facts: agentFacts(a, now) },
            a.status === 'failed' || a.status === 'killed' ? 'error' : a.status === 'completed' ? 'ok' : 'attention',
            a.progress ? progressLine(a.progress) : 'no progress file',
            0,
          ),
        )}
        </Box>
        <Box marginTop={1}>
          <Text bold>Background sessions</Text>
        </Box>
        {background.length === 0 && <Text dimColor>None.</Text>}
        {background.map(s => (
          <Text>
            {`${s.name}: ${STATUS_NAME[s.status] ?? s.status}` + (s.waitingFor ? ` (${s.waitingFor})` : '') + (s.startedAt ? ` · ${elapsed(now - s.startedAt)}` : '')}
          </Text>
        ))}
      </Box>
    )
  })
}

// ---- Pending decisions. The file is kept by whoever works with the person, and the panel only reads it.

const DECISIONS_PERIOD_MS = 5_000

const pendingDecisions = atom({ plugin: 'concordia', key: 'pendingDecisions' } as const, [] as Decision[])
const decisionsProblem = atom({ plugin: 'concordia', key: 'decisionsProblem' } as const, null as string | null)

async function refreshDecisions($: EngineInterface): Promise<void> {
  const home = (await $.env.get('USERPROFILE')) ?? (await $.env.get('HOME'))
  if (!home) return
  let found: Decision[] = []
  let problem: string | null = null
  try {
    found = parseDecisions(await $.fs.read(`${home}/.claude/concordia/pending-decisions.json`))
  } catch (error) {
    if (!isMissingFile(error)) problem = 'pending-decisions.json could not be read: the list on screen may be old.'
  }
  // A failed read keeps the last list, and the card says so.
  await update($, decisionsProblem, () => problem)
  if (!problem) await update($, pendingDecisions, () => found)
}

function startDecisions($: EngineInterface): void {
  const poll = exclusive(safely(() => refreshDecisions($)))
  $.clock.after(1, poll)
  $.clock.every(DECISIONS_PERIOD_MS, poll)
}

// ---- Pull request CI.

// Every 30 s, asks gh for the CI of the current branch's pull request and shows it in the status line. When a running CI
// ends, a toast says if it went green or what failed. Without gh or outside a repository, the card says what is missing.
const CI_PERIOD_MS = 30_000

// The last state seen, to tell only when running turns into finished. A reload clears it: at worst, one toast fewer.
let previous: CiState | undefined

const ciState = atom({ plugin: 'concordia', key: 'ciState' } as const, null as CiState | null)
const ciProblem = atom({ plugin: 'concordia', key: 'ciProblem' } as const, null as string | null)
const ciCheckedAt = atom({ plugin: 'concordia', key: 'ciCheckedAt' } as const, 0)
const ciTimes = atom({ plugin: 'concordia', key: 'ciTimes' } as const, [] as ProjectCiTime[])
const ciProject = atom({ plugin: 'concordia', key: 'ciProject' } as const, null as string | null)
const ciOpenPrs = atom({ plugin: 'concordia', key: 'ciOpenPrs' } as const, [] as OpenPr[])

// The last time gh was asked, answered or not: the backoff counts from it.
let lastAttemptAt = 0

// `no-pr` is the one definite answer that clears what is known. A failure may be the network for a moment.
type Lookup = { kind: 'pr'; state: CiState } | { kind: 'no-pr' } | { kind: 'problem'; problem: string }

async function lookUp($: EngineInterface): Promise<Lookup> {
  try {
    const r = await $.process.run(['gh', 'pr', 'view', '--json', 'number,url,statusCheckRollup'], { timeoutMs: 20_000 })
    if (r.exitCode !== 0) {
      const problem = explainGhFailure(r.stderr)
      return problem === null ? { kind: 'no-pr' } : { kind: 'problem', problem }
    }
    const pr = JSON.parse(r.stdout) as { number: number; url?: string; statusCheckRollup?: Check[] }
    return { kind: 'pr', state: summarize(pr.number, pr.statusCheckRollup ?? [], pr.url) }
  } catch (error) {
    return { kind: 'problem', problem: explainGhStartFailure(error) }
  }
}

async function refreshCi($: EngineInterface): Promise<void> {
  lastAttemptAt = await $.clock.now()
  const found = await lookUp($)
  if (found.kind === 'problem') {
    // The last state stays, with the time it was really checked; the card shows the problem beside it.
    await update($, ciProblem, () => found.problem)
    if ((await read($, ciState)) === null) await update($, ciCheckedAt, () => Date.now())
    return
  }
  const state = found.kind === 'pr' ? found.state : null
  await setStatus($, 'ci', state ? statusLine(state) : undefined)
  await update($, ciState, () => state)
  await update($, ciProblem, () => null)
  await update($, ciCheckedAt, () => Date.now())
  // Only when the same PR goes from running to finished: not on every look, nor when the session opens.
  if (state && previous && previous.pr === state.pr && !isFinished(previous) && isFinished(state))
    $.ui.toast(state.failures.length > 0 ? `PR #${state.pr}: CI failed in ${state.failures.join(', ')}` : `PR #${state.pr}: CI green`)
  previous = state ?? undefined
}

async function refreshCiIfDue($: EngineInterface): Promise<void> {
  if (ciPollIsDue(await read($, ciState), await read($, ciProblem), lastAttemptAt, await $.clock.now())) await refreshCi($)
}

// Every look, with no backoff: a pull request in another repository can open or start running at any moment. A failed
// look keeps the list, and the branch's own lookup already says what is missing.
async function refreshOpenPrs($: EngineInterface): Promise<void> {
  const r = await $.process.run(['gh', 'api', 'graphql', '-f', `query=${OPEN_PRS_QUERY}`], { timeoutMs: 20_000 })
  if (r.exitCode === 0) await update($, ciOpenPrs, () => parseOpenPrs(r.stdout))
}

// The mean time changes slowly, and measuring costs several gh calls: far less often than the PR state.
const TIMES_PERIOD_MS = 30 * 60_000
const TIMES_KEY = 'ci-times'
const MEASURED_RUNS = 40
const DETAILED_RUNS = 5

async function gh<T>($: EngineInterface, args: string[]): Promise<T | undefined> {
  const r = await $.process.run(['gh', ...args], { timeoutMs: 30_000 })
  return r.exitCode === 0 ? (JSON.parse(r.stdout) as T) : undefined
}

async function measureProject($: EngineInterface, project: string): Promise<ProjectCiTime | undefined> {
  const runs = await gh<Run[]>($, ['run', 'list', '--status', 'completed', '--limit', String(MEASURED_RUNS), '--json', 'databaseId,workflowName,startedAt,updatedAt,conclusion,attempt'])
  const main = runs && mainWorkflow(runs)
  if (!runs || !main) return undefined
  const recent = runs.filter(r => r.workflowName === main.workflow && r.conclusion === 'success').slice(0, DETAILED_RUNS)
  const detailed: RunWithJobs[] = []
  for (const r of recent) {
    const run = await gh<{ jobs: Job[] }>($, ['run', 'view', String(r.databaseId), '--json', 'jobs'])
    if (run) detailed.push({ startedAt: r.startedAt, jobs: run.jobs })
  }
  return measure(project, runs, detailed, await $.clock.now())
}

async function refreshTimes($: EngineInterface): Promise<void> {
  const kept = ((await $.store.get(TIMES_KEY)) as ProjectCiTime[] | undefined) ?? []
  await update($, ciTimes, () => kept)
  const repo = await gh<{ nameWithOwner: string }>($, ['repo', 'view', '--json', 'nameWithOwner'])
  await update($, ciProject, () => repo?.nameWithOwner ?? null)
  if (!repo || !needsMeasuring(kept, repo.nameWithOwner, await $.clock.now(), TIMES_PERIOD_MS)) return
  const fresh = await measureProject($, repo.nameWithOwner)
  if (!fresh) return
  const list = remember(kept, fresh)
  await $.store.set(TIMES_KEY, list)
  await update($, ciTimes, () => list)
}

async function checksText($: EngineInterface): Promise<string> {
  try {
    const r = await $.process.run(['gh', 'pr', 'checks'], { timeoutMs: 20_000 })
    const out = r.stdout.trim()
    if (out) return out
    if (r.exitCode === 0) return 'This pull request has no checks yet.'
    return explainGhFailure(r.stderr) ?? 'This branch has no open pull request.'
  } catch (error) {
    return explainGhStartFailure(error)
  }
}

async function startCi($: EngineInterface, isInteractive: boolean): Promise<void> {
  await $.command.register({ name: 'concordia-ci', description: 'The CI of the current branch pull request, check by check.' })
  if (!isInteractive) return
  // On timers: gh takes seconds, and session.start holds the first prompt.
  const pollCi = exclusive(safely(() => refreshCiIfDue($)))
  const pollTimes = exclusive(safely(() => refreshTimes($)))
  $.clock.after(1, pollCi)
  $.clock.every(CI_PERIOD_MS, pollCi)
  const pollOpenPrs = exclusive(safely(() => refreshOpenPrs($)))
  $.clock.after(1, pollOpenPrs)
  $.clock.every(CI_PERIOD_MS, pollOpenPrs)
  $.clock.after(1, pollTimes)
  $.clock.every(TIMES_PERIOD_MS, pollTimes)
}

function registerCi(on: On): void {
  on('command.run', { command: 'concordia-ci' }, async $ => {
    const text = await checksText($)
    await safely(() => refreshCi($))()
    return { text }
  })
}

// ---- Tokens per prompt.

const HISTORY_KEY = 'tokens-history'
async function history($: EngineInterface): Promise<PromptRecord[]> {
  return ((await $.store.get(HISTORY_KEY)) as PromptRecord[] | undefined) ?? []
}

const tokensSummary = atom({ plugin: 'concordia', key: 'tokensSummary' } as const, null as TokensSummary | null)

async function publish($: EngineInterface, list: readonly PromptRecord[]): Promise<void> {
  await setStatus($, 'tokens', tokensStatusLine(list))
  await update($, tokensSummary, () => summarizeTokens(list))
}

async function startTokens($: EngineInterface, isInteractive: boolean): Promise<void> {
  await $.command.register({
    name: 'concordia-tokens',
    description: 'The tokens of the last 20 prompts, the mean and what to change to spend less (clear resets it).',
    argumentHint: '[clear]',
  })
  if (isInteractive) $.clock.after(1, safely(async () => publish($, await history($))))
}

function registerTokens(on: On): void {
  // The prompt running now: the main loop's turn, which is what a prompt opens.
  let open: { turnId: string; prompt: string; partial: PartialRecord } | undefined

  on('turn.start', async ($, e, next) => {
    open = { turnId: e.turnId, prompt: e.text, partial: zero() }
    return next(e)
  })

  on('turn.step', async function* ($, e, next) {
    const answer = yield* next(e)
    if (open && !e.agentId && e.turnId === open.turnId) {
      open.partial.steps += 1
      open.partial.tools += answer.toolUses.length
      const u = answer.usage
      if (u) open.partial.context = Math.max(open.partial.context, u.input_tokens + u.cache_read_input_tokens + u.cache_creation_input_tokens)
    }
    return answer
  })

  on('turn.complete', async ($, e, next) => {
    const end = await next(e)

    // A subagent's run: what it spent counts for the agent's own card, whatever prompt is open.
    const agentId = e.agentId
    const usage = e.usage
    if (agentId && usage) await safely(() => update($, agentTokens, spent => addAgentTokens(spent, agentId, usage)))()
    if (!open) return end

    // And for the prompt that opened it.
    if (agentId) {
      if (usage) {
        add(open.partial, usage)
        open.partial.subagents += usageTotal(usage)
      }
      return end
    }

    if (e.turnId !== open.turnId) return end
    const partial = open.partial
    if (e.usage) add(partial, e.usage)
    const record: PromptRecord = { ...partial, at: new Date().toISOString(), prompt: promptExcerpt(open.prompt), durationMs: e.durationMs }
    open = undefined
    if (total(record) === 0) return end

    await safely(async () => {
      const list = [...(await history($)), record].slice(-WINDOW)
      await $.store.set(HISTORY_KEY, list)
      await publish($, list)
    })()
    return end
  })

  on('command.run', { command: 'concordia-tokens' }, async ($, e) => {
    if (e.args.trim() === 'clear') {
      await $.store.delete(HISTORY_KEY)
      await publish($, [])
      return { text: 'Token history cleared.' }
    }
    return { text: tokensReport(await history($)) }
  })
}

// ---- The panel.

// The panel: one pane with four cards, opened by itself when a session starts, and closed for good once the person
// closes it. The explicit command opens it again and forgets that choice.
const PANE = 'concordia-panel'
const TITLE = 'Concordia'
const CLOSED_KEY = 'panel-closed-by-user'

const openHintShown = atom({ plugin: 'concordia', key: 'openHintShown' } as const, false)

// The theme's colors, by what they mean (ThemeKey names, so light and dark themes each pick their own).
const COLOR: Record<Tone, ThemeKey> = { ok: 'success', attention: 'warning', error: 'error', neutral: 'inactive' }
// A neutral line reads in the text color; only its mark is dimmed.
const TEXT: Record<Tone, ThemeKey> = { ...COLOR, neutral: 'text' }

async function autoOpen($: EngineInterface): Promise<void> {
  if ((await $.store.get(CLOSED_KEY)) === true) return
  const opened = await $.ui.open({ id: PANE, title: TITLE })
  if (opened.isPlaced || (await read($, openHintShown))) return
  await update($, openHintShown, () => true)
  $.ui.toast('The Concordia panel needs a wider terminal. Type /concordia-panel to open it now.')
}

async function startPane($: EngineInterface, isInteractive: boolean): Promise<void> {
  await $.command.register({ name: 'concordia-panel', description: 'Open the Concordia panel: agents, pull request CI and tokens per prompt.' })
  // On a timer: nothing here may hold the first prompt.
  if (isInteractive) $.clock.after(1, safely(() => autoOpen($)))
}

function registerPane(on: On): void {
  on('command.run', { command: 'concordia-panel' }, async $ => {
    await $.store.delete(CLOSED_KEY)
    await safely(() => refreshAgents($))()
    await $.ui.open({ id: PANE, title: TITLE })
    return { text: 'Concordia panel opened.' }
  })

  // Only the person's close counts: `plugin` is this code, `unload` is the engine dropping the pane. next always runs,
  // since answering without it would keep the pane open.
  on('ui.close', { id: PANE }, async ($, e, next) => {
    const closed = await next(e)
    if (e.origin.kind === 'person') await safely(() => $.store.set(CLOSED_KEY, true))()
    return closed
  })

  on('ui.render', { component: 'Pane', requestId: PANE }, async ($, e) => {
    const { Box, Link, Text } = $.ui.resolve(e)
    const cards = [
      // First: it is what changes while agents work.
      agentsCard(await read($, agents), Date.now()),
      decisionsCard(await read($, pendingDecisions), await read($, decisionsProblem)),
      ciCard(await read($, ciState), await read($, ciCheckedAt), await read($, ciTimes), await read($, ciProblem), await read($, ciProject), await read($, ciOpenPrs)),
      tokensCard(await read($, tokensSummary)),
    ]

    // Every card the same: a rounded border in its state's color; a header with its mark and title, and its badge at the
    // right; what it is for, dimmed; then its lines, each mark in the state's color, details and links indented under the
    // text. Agents are rows of sprites, a blank line apart.
    const draw = (c: Card) => (
      <Box flexDirection="column" borderStyle="round" borderColor={COLOR[c.tone]} paddingX={1} marginBottom={1}>
        <Box flexDirection="row" justifyContent="space-between">
          <Text wrap="truncate-end">
            <Text color={COLOR[c.tone]} bold>
              {SYMBOL[c.tone]}
            </Text>
            <Text bold>{` ${c.title}`}</Text>
          </Text>
          {c.badge && (
            <Box flexShrink={0} marginLeft={1}>
              <Text color="subtle">{c.badge}</Text>
            </Box>
          )}
        </Box>
        <Text dimColor wrap="wrap">
          {c.role}
        </Text>
        <Box flexDirection="column" marginTop={1} rowGap={c.lines.some(l => l.agent) ? 1 : 0}>
          {c.lines.map(l =>
            l.agentId && l.agent ? (
              drawAgent($, e, l.agentId, l.agent, l.tone, l.detail, CARD_FRAME)
            ) : (
              <Box flexDirection="column">
                <Text wrap="wrap">
                  <Text color={COLOR[l.tone]}>{SYMBOL[l.tone]}</Text>
                  <Text color={TEXT[l.tone]}>{` ${l.text}`}</Text>
                </Text>
                {(Boolean(l.detail) || Boolean(l.links?.length)) && (
                  <Box flexDirection="column" paddingLeft={2}>
                    {l.detail && (
                      <Text dimColor wrap="truncate-end">
                        {l.detail}
                      </Text>
                    )}
                    {l.links?.map(link => (
                      <Text key={link.href}>
                        <Link href={link.href}>{link.label}</Link>
                      </Text>
                    ))}
                  </Box>
                )}
              </Box>
            ),
          )}
        </Box>
      </Box>
    )

    return (
      <Box flexDirection="column">
        {cards.map(draw)}
        <Text color="subtle" wrap="wrap">
          Updates by itself. /concordia-ci lists the checks · /concordia-tokens lists the prompts · /concordia-agents opens the full agents view · /concordia-panel reopens this panel.
        </Text>
      </Box>
    )
  })
}

export const register: Register = (on, options) => {
  animationEnabled = options.animate_sprites !== false
  registerPane(on)
  registerAgents(on)
  registerCi(on)
  registerTokens(on)

  // The engine takes one unmatched session.start per module. One feature failing here must not take the others down.
  // A headless run (the benchmark's claude -p) gets the commands, and no timers, gh calls or panel.
  on('session.start', async ($, e, next) => {
    await safely(() => startPane($, e.isInteractive))()
    await safely(() => startAgents($, e.isInteractive))()
    await safely(() => startCi($, e.isInteractive))()
    if (e.isInteractive) startDecisions($)
    await safely(() => startTokens($, e.isInteractive))()
    return next(e)
  })
}
