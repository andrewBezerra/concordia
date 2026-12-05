import type { AgentRow, CiState, ProjectCiTime, TokensSummary } from '../../types'
import type { OpenPr } from './ci-state'
import type { Decision } from './decisions'
import { roleOf, stateOf, type SpriteRole, type SpriteState } from './sprites'

// The panel's content without the drawing: one card per feature, with what it does, how it stands now in plain words,
// and the color of that state.

export type Tone = 'ok' | 'attention' | 'error' | 'neutral'

export type CardLink = { label: string; href: string }

/** An agent drawn as a character: its sprite, its name, and its facts in one line (the state always in words). */
export type AgentFace = { role: SpriteRole; state: SpriteState; name: string; facts: string }

export type CardLine = { tone: Tone; text: string; detail?: string; agentId?: string; agent?: AgentFace; links?: CardLink[] }

/** A card: its title, a short state at the header's right (the badge), what it is for, and its lines. */
export type Card = { title: string; badge?: string; role: string; tone: Tone; lines: CardLine[] }

export const SYMBOL: Record<Tone, string> = { ok: '✔', attention: '◐', error: '✘', neutral: '○' }

export const FINISHED = new Set(['completed', 'failed', 'killed'])

/** The words for an agent's status ($.agent.list()) or a session's (`claude agents --json`). */
export const STATUS_NAME: Record<string, string> = {
  pending: 'queued',
  running: 'working',
  waiting: 'waiting',
  idle: 'idle',
  completed: 'finished',
  failed: 'failed',
  killed: 'stopped',
  working: 'working',
  blocked: 'blocked',
  done: 'finished',
  stopped: 'stopped',
  busy: 'busy',
}

/** The time of an instant, like 14:05. */
export function clockTime(ms: number): string {
  const d = new Date(ms)
  return `${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`
}

const plural = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`

const projectName = (project: string) => project.split('/').pop() ?? project

/** A short elapsed time: 45 s, 3 min 05 s. */
export function elapsed(ms: number): string {
  const s = Math.max(0, Math.floor(ms / 1000))
  const m = Math.floor(s / 60)
  return m > 0 ? `${m} min ${String(s % 60).padStart(2, '0')} s` : `${s} s`
}

const OTHER_PROJECTS = 3

/** The current project's mean and tips, matched by name; then the means of up to 3 others, labelled by name. */
function timeLines(times: readonly ProjectCiTime[], project: string | null): CardLine[] {
  const current = times.find(t => t.project === project)
  const others = times.filter(t => t !== current).slice(0, OTHER_PROJECTS)
  const means = [...(current ? [current] : []), ...others].map<CardLine>(t => ({
    tone: 'neutral',
    text: `Mean time of ${projectName(t.project)}: ${elapsed(t.meanMs)}`,
    detail: `${t.workflow}, ${plural(t.samples, 'run', 'runs')} · measured at ${clockTime(t.measuredAt)}`,
  }))
  const tips = (current?.tips ?? []).map<CardLine>(text => ({ tone: 'attention', text }))
  return [...means, ...tips]
}

const SHOWN_OPEN_PRS = 5

const OPEN_PR_CI: Record<OpenPr['ci'], { tone: Tone; text: string }> = {
  passed: { tone: 'ok', text: 'all green' },
  failed: { tone: 'error', text: 'failed' },
  running: { tone: 'attention', text: 'running' },
  none: { tone: 'neutral', text: 'no checks' },
}

/** The open pull requests beyond the branch's own, the latest activity first; those that do not fit are only counted. */
function openPrLines(openPrs: readonly OpenPr[], state: CiState | null): CardLine[] {
  const others = openPrs.filter(p => !(state?.url && p.url && state.url === `${p.url}/checks`))
  const lines = others.slice(0, SHOWN_OPEN_PRS).map<CardLine>(p => ({
    tone: OPEN_PR_CI[p.ci].tone,
    text: `${projectName(p.repo)} #${p.number}: ${OPEN_PR_CI[p.ci].text}.`,
    detail: p.title,
    ...(p.url ? { links: [{ label: 'open the PR checks ›', href: `${p.url}/checks` }] } : {}),
  }))
  const hidden = others.length - lines.length
  return hidden > 0 ? [...lines, { tone: 'neutral', text: `And ${plural(hidden, 'more open pull request', 'more open pull requests')}.` }] : lines
}

/** The CI card: the branch's PR, whether checks run, passed or failed; the other open PRs; the mean time and tips; or what is missing. */
export function ciCard(state: CiState | null, checkedAt: number, times: readonly ProjectCiTime[] = [], problem: string | null = null, project: string | null = null, openPrs: readonly OpenPr[] = []): Card {
  const card = prCard(state, checkedAt, problem)
  return { ...card, ...(state ? { badge: `PR #${state.pr} · ${ciWord(state)}` } : {}), lines: [...card.lines, ...openPrLines(openPrs, state), ...timeLines(times, project)] }
}

function ciWord(state: CiState): string {
  if (state.total === 0) return 'no checks'
  if (state.failures.length > 0) return 'failed'
  return state.running > 0 ? 'running' : 'green'
}

function prCard(state: CiState | null, checkedAt: number, problem: string | null): Card {
  const base = { title: 'Pull request CI', role: "Follows the GitHub checks of the current branch's pull request and of your other open ones." }
  const checked = checkedAt > 0 ? `checked at ${clockTime(checkedAt)}` : undefined
  // A state kept through a failed look says so beside its time.
  const when = state && problem ? `${checked} · refresh failed: ${problem}` : checked
  if (checkedAt === 0) return { ...base, tone: 'neutral', lines: [{ tone: 'neutral', text: 'Checking CI…' }] }
  if (problem && !state) return { ...base, tone: 'neutral', lines: [{ tone: 'neutral', text: problem, detail: when }] }
  if (!state) return { ...base, tone: 'neutral', lines: [{ tone: 'neutral', text: 'No open pull request on this branch.', detail: when }] }
  const pr = `PR #${state.pr}`
  const links: CardLink[] = state.url ? [{ label: 'open the PR checks ›', href: state.url }] : []
  if (state.total === 0) return { ...base, tone: 'neutral', lines: [{ tone: 'neutral', text: `${pr}: no checks yet.`, detail: when, links }] }
  if (state.failures.length > 0) {
    // The problem first: that is where someone looking at the card wants to go.
    const failed = state.failureLinks.map(f => ({ label: `see the failure in ${f.name} ›`, href: f.url }))
    return { ...base, tone: 'error', lines: [{ tone: 'error', text: `${pr}: failed in ${state.failures.join(', ')}.`, detail: when, links: [...failed, ...links] }] }
  }
  if (state.running > 0)
    return { ...base, tone: 'attention', lines: [{ tone: 'attention', text: `${pr}: running, ${bar(state.passed / state.total)} ${state.passed} of ${state.total} checks passed.`, detail: when, links }] }
  return { ...base, tone: 'ok', lines: [{ tone: 'ok', text: `${pr}: all green (${plural(state.total, 'check', 'checks')}).`, detail: when, links }] }
}

/** The decisions card: what blocks in red and what carries a risk in yellow, each with what it blocks, its risk and its link. */
export function decisionsCard(decisions: readonly Decision[], problem: string | null): Card {
  const base = { title: 'Pending decisions', role: 'What we still have to decide, with what blocks and what carries a risk.' }
  if (problem) return { ...base, tone: 'attention', lines: [{ tone: 'attention', text: problem }] }
  if (decisions.length === 0) return { ...base, tone: 'ok', badge: 'none', lines: [{ tone: 'ok', text: 'No pending decisions.' }] }
  const lines = decisions.map<CardLine>(d => {
    const facts = [d.blocks && `Blocks: ${d.blocks}`, d.risk && `Risk: ${d.risk}`].filter(Boolean).join(' · ')
    const marks = [d.blocks && 'BLOCKING', d.risk && 'RISK'].filter(Boolean).join(' + ')
    return {
      tone: d.blocks ? 'error' : d.risk ? 'attention' : 'neutral',
      text: marks ? `${marks}: ${d.title}` : d.title,
      ...(facts ? { detail: facts } : {}),
      ...(d.url ? { links: [{ label: 'read the decision ›', href: d.url }] } : {}),
    }
  })
  const tone = decisions.some(d => d.blocks) ? 'error' : decisions.some(d => d.risk) ? 'attention' : 'neutral'
  return { ...base, tone, badge: `${decisions.length} pending`, lines }
}

/** A bar of the given cells, full in the given proportion. */
export function bar(fraction: number, cells = 10): string {
  const full = Math.max(0, Math.min(cells, Math.round(fraction * cells)))
  return '█'.repeat(full) + '░'.repeat(cells - full)
}

function agentTone(status: string): Tone {
  if (status === 'failed' || status === 'killed') return 'error'
  if (status === 'completed') return 'ok'
  return 'attention'
}

function progressOf(a: AgentRow): string {
  if (!a.progress) return 'no progress file'
  const p = a.progress
  const line = `${bar(p.done / p.total)} ${Math.round((100 * p.done) / p.total)}% (${p.done} of ${p.total})`
  return p.step ? `${line} · ${p.step}` : line
}

/** An agent's facts in one line: its status in words first, then model, time and tokens, each only when known. */
export function agentFacts(a: AgentRow, now: number): string {
  const status = STATUS_NAME[a.status] ?? a.status
  return [status, a.model, a.startedAt ? elapsed(now - a.startedAt) : undefined, a.tokens ? `${shortTokens(a.tokens)} tok` : undefined].filter(Boolean).join(' · ')
}

/** How long a failed agent stays on the card after it ended. */
export const FAILURE_VISIBLE_MS = 10 * 60_000

/** The card lists the agents at work, and the failed ones for a while: they ask for attention. */
function onCard(a: AgentRow, now: number): boolean {
  if (!FINISHED.has(a.status)) return true
  if (a.status === 'completed') return false
  return a.endedAt === undefined || now - a.endedAt < FAILURE_VISIBLE_MS
}

/**
 * The agents card: how many finished, then the agents at work (and the recent failures), each with its status, model and
 * time; the percentage only when the agent writes its progress file. Without the file, no number: the panel never
 * invents progress. The finished ones are counted, not listed: /concordia-agents has them all.
 */
export function agentsCard(agents: readonly AgentRow[], now: number): Card {
  const base = { title: 'Agents', role: 'The subagents at work in this session, and the progress each one writes.' }
  if (agents.length === 0) return { ...base, tone: 'neutral', lines: [{ tone: 'neutral', text: 'No subagents in this session.' }] }
  const finished = agents.filter(a => FINISHED.has(a.status)).length
  let tone: Tone = 'attention'
  if (agents.some(a => onCard(a, now) && agentTone(a.status) === 'error')) tone = 'error'
  else if (finished === agents.length) tone = 'ok'
  const lines: CardLine[] = [{ tone, text: `${bar(finished / agents.length)} ${finished} of ${agents.length} finished` }]
  for (const a of agents.filter(x => onCard(x, now))) {
    const model = a.model ? ` (${a.model})` : ''
    const time = a.startedAt ? ` · ${elapsed(now - a.startedAt)}` : ''
    const tokens = a.tokens ? ` · ${shortTokens(a.tokens)} tok` : ''
    const status = STATUS_NAME[a.status] ?? a.status
    lines.push({
      tone: agentTone(a.status),
      text: `${a.description}${model}: ${status}${time}${tokens}`,
      detail: progressOf(a),
      agentId: a.id,
      agent: { role: roleOf(a.type), state: stateOf(a.status), name: a.description, facts: agentFacts(a, now) },
    })
  }
  const atWork = agents.filter(a => !FINISHED.has(a.status)).length
  return { ...base, tone, badge: atWork > 0 ? `${atWork} at work` : `${finished} finished`, lines }
}

/** Tokens in few letters: 950, 12k, 1.4M. */
export function shortTokens(n: number): string {
  return n >= 1_000_000 ? `${(n / 1_000_000).toFixed(1)}M` : n >= 1_000 ? `${Math.round(n / 1_000)}k` : `${Math.round(n)}`
}

/** The tokens card: the last prompt against the mean, and the first suggestion when there is one. */
export function tokensCard(summary: TokensSummary | null): Card {
  const base = { title: 'Tokens per prompt', role: 'Counts the tokens of each prompt and suggests how to spend less.' }
  if (!summary) return { ...base, tone: 'neutral', lines: [{ tone: 'neutral', text: 'No prompts counted yet.', detail: 'the first shows when its turn ends' }] }
  const tone: Tone = summary.aboveMean ? 'attention' : 'ok'
  const lines: CardLine[] = [
    {
      tone,
      text: `Last: ${shortTokens(summary.last)} tokens · mean of the last ${summary.prompts}: ${shortTokens(summary.mean)}`,
      ...(summary.aboveMean ? { detail: 'more than twice the mean' } : {}),
    },
    { tone: 'neutral', text: `Context: ${shortTokens(summary.context)} · ${summary.meanSteps.toFixed(1)} steps per prompt` },
  ]
  if (summary.tip) lines.push({ tone: 'attention', text: summary.tip, detail: 'the other suggestions are in /concordia-tokens' })
  return { ...base, tone: summary.tip && tone === 'ok' ? 'attention' : tone, badge: `last ${shortTokens(summary.last)}`, lines }
}
