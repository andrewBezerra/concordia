// The agents' pixel art: one 16×16 character per role, drawn from a short fixed palette, in four states. Plain functions
// only: the grid, its terminal cells (half blocks, two pixels per cell) and its SVG. The art is original to this plugin.

/** Who the sprite is: the plugin's three agents, and the main session for any other agent type. */
export type SpriteRole = 'planner' | 'reviewer' | 'test-author' | 'orchestrator'

export type SpriteState = 'idle' | 'working' | 'done' | 'failed'

/** Sixteen rows of sixteen palette letters; `.` is transparent. */
export type Grid = readonly string[]

export const SIZE = 16

/**
 * The whole palette. A dark outline and a light highlight around every shape, so a sprite reads on a light theme (the
 * outline) and on a dark one (the fills and the highlight).
 */
export const PALETTE: Readonly<Record<string, number>> = {
  o: 0x1e1b2e, // outline
  w: 0xf5f3ea, // highlight
  s: 0xe8b07a, // skin
  b: 0x3d7be0, // planner
  r: 0xe0564a, // reviewer, failure
  g: 0x3fb76a, // test author, success
  y: 0xf2c23a, // gold
  p: 0x8a5cd6, // orchestrator
}

/** How many frames each state has; only work moves. */
export const FRAMES: Readonly<Record<SpriteState, number>> = { idle: 1, working: 2, done: 1, failed: 1 }

// The body every role shares; `C` takes the role's color.
const BODY: Grid = [
  '................',
  '.....oooooo.....',
  '....oCCCCCCo....',
  '...oCwCCCCCCo...',
  '...oCCCCCCCCo...',
  '...oossssssoo...',
  '...osossssoso...',
  '...osssssssso...',
  '....ossoosso....',
  '.....oooooo.....',
  '....oCCCCCCo....',
  '...oCCwCCCCCo...',
  '...oCCCCCCCCo...',
  '...oCCCCCCCCo...',
  '....oCCooCCo....',
  '....ooo..ooo....',
]

const COLOR: Readonly<Record<SpriteRole, string>> = { planner: 'b', reviewer: 'r', 'test-author': 'g', orchestrator: 'p' }

// What each role holds, drawn over the body; `.` keeps what is beneath. Work lifts it by one pixel every other frame.
const PROP: Readonly<Record<SpriteRole, Grid>> = {
  // A sheet with a plan on it.
  planner: [
    '................',
    '................',
    '................',
    '................',
    '................',
    '................',
    '................',
    '................',
    '................',
    '................',
    '...........ooooo',
    '...........owwwo',
    '...........obbwo',
    '...........owbbo',
    '...........ooooo',
    '................',
  ],
  // A magnifying glass.
  reviewer: [
    '................',
    '................',
    '................',
    '................',
    '................',
    '................',
    '................',
    '................',
    '............ooo.',
    '...........owwwo',
    '...........owywo',
    '...........owwwo',
    '............ooo.',
    '...........o....',
    '................',
    '................',
  ],
  // A flask.
  'test-author': [
    '................',
    '................',
    '................',
    '................',
    '................',
    '................',
    '................',
    '................',
    '............oo..',
    '............ow..',
    '...........owwo.',
    '..........oggggo',
    '..........ogwggo',
    '..........oggggo',
    '...........oooo.',
    '................',
  ],
  // A conductor's baton.
  orchestrator: [
    '................',
    '................',
    '................',
    '................',
    '................',
    '................',
    '................',
    '..............w.',
    '.............o..',
    '............o...',
    '...........o....',
    '................',
    '................',
    '................',
    '................',
    '................',
  ],
}

// The orchestrator's crown, over its head.
const CROWN: Grid = ['.....y.yy.y.....', '.....yyyyyy.....']

// At work the eyes look at what the hands hold.
const FOCUSED_EYES: Grid = ['', '', '', '', '', '', '...ossossssoo...']

// A spark on the free side, away from every prop: the second frame of work.
const SPARK: Grid = ['', '', '', '', '', '', '', '', '.y..............', 'y.y.............', '.y..............']

const DONE_BADGE: Grid = ['..........oooooo', '..........ogggwo', '..........owgwgo', '..........ogwggo', '..........oooooo']
const FAILED_BADGE: Grid = ['..........oooooo', '..........owrrwo', '..........orwwro', '..........owrrwo', '..........oooooo']

/** The role for an agent type: the plugin's own agents by name (with or without the plugin prefix), the rest the main session's. */
export function roleOf(type: string | undefined): SpriteRole {
  const name = (type ?? '').split(':').pop()?.toLowerCase() ?? ''
  if (name === 'planner' || name === 'plan') return 'planner'
  if (name === 'reviewer') return 'reviewer'
  if (name === 'test-author') return 'test-author'
  return 'orchestrator'
}

/** The state for an agent's status ($.agent.list() or a session's). */
export function stateOf(status: string): SpriteState {
  if (status === 'completed' || status === 'done') return 'done'
  if (status === 'failed' || status === 'killed' || status === 'stopped') return 'failed'
  if (status === 'running' || status === 'working' || status === 'busy') return 'working'
  return 'idle'
}

function overlay(base: string[], layer: Grid, dy = 0): void {
  layer.forEach((row, y) => {
    const at = y + dy
    if (at < 0 || at >= SIZE) return
    const line = base[at]!.split('')
    for (let x = 0; x < row.length && x < SIZE; x++) if (row[x] !== '.') line[x] = row[x]!
    base[at] = line.join('')
  })
}

/** The sprite of a role in a state, at a frame (wrapped to the state's frames). */
export function sprite(role: SpriteRole, state: SpriteState, frame = 0): Grid {
  const f = ((frame % FRAMES[state]) + FRAMES[state]) % FRAMES[state]
  const grid = BODY.map(row => row.replaceAll('C', COLOR[role]))
  if (role === 'orchestrator') overlay(grid, CROWN)
  const lifted = state === 'working' && f === 1
  if (state === 'working') overlay(grid, FOCUSED_EYES)
  overlay(grid, PROP[role], lifted ? -1 : 0)
  if (lifted) overlay(grid, SPARK)
  if (state === 'done') overlay(grid, DONE_BADGE)
  if (state === 'failed') overlay(grid, FAILED_BADGE)
  return grid
}

// ---- The terminal: a Raster of half blocks, the top pixel in the foreground and the bottom one in the background.

/** The terminal's own color, in a Raster cell. */
export const DEFAULT_COLOR = 0x01000000

const UPPER = 0x2580 // ▀
const LOWER = 0x2584 // ▄
const BLANK = 0x20

const colorAt = (grid: Grid, x: number, y: number) => {
  const letter = grid[y]?.[x] ?? '.'
  return letter === '.' ? undefined : PALETTE[letter]
}

/** The cells of a grid as [codePoint, foreground, background] triplets, row-major: SIZE columns by SIZE / 2 rows. */
export function toCells(grid: Grid): number[] {
  const words: number[] = []
  for (let y = 0; y < SIZE; y += 2)
    for (let x = 0; x < SIZE; x++) {
      const top = colorAt(grid, x, y)
      const bottom = colorAt(grid, x, y + 1)
      // A transparent top draws the lower half instead: the terminal's foreground would show where nothing is.
      if (top === undefined && bottom === undefined) words.push(BLANK, DEFAULT_COLOR, DEFAULT_COLOR)
      else if (top === undefined) words.push(LOWER, bottom!, DEFAULT_COLOR)
      else words.push(UPPER, top, bottom ?? DEFAULT_COLOR)
    }
  return words
}

const ALPHABET = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/'

/** Standard padded base64 of bytes; written out so it does not depend on the runtime having Uint8Array.toBase64. */
export function toBase64(bytes: Uint8Array): string {
  let out = ''
  for (let i = 0; i < bytes.length; i += 3) {
    const a = bytes[i]!
    const b = bytes[i + 1]
    const c = bytes[i + 2]
    const n = (a << 16) | ((b ?? 0) << 8) | (c ?? 0)
    out += ALPHABET[(n >> 18) & 63]! + ALPHABET[(n >> 12) & 63]!
    out += b === undefined ? '=' : ALPHABET[(n >> 6) & 63]!
    out += c === undefined ? '=' : ALPHABET[n & 63]!
  }
  return out
}

/** The Raster `cells` of a grid: its triplets as little-endian u32, in base64. */
export function rasterCells(grid: Grid): string {
  const words = toCells(grid)
  const view = new DataView(new ArrayBuffer(words.length * 4))
  words.forEach((w, i) => view.setUint32(i * 4, w, true))
  return toBase64(new Uint8Array(view.buffer))
}

/** The Raster's size for one sprite. */
export const RASTER = { columns: SIZE, rows: SIZE / 2 } as const

// ---- Other surfaces: an SVG of rectangles, one per run of a color along a row, with crisp edges.

const hex = (color: number) => `#${color.toString(16).padStart(6, '0')}`

/** The SVG of a grid, `scale` CSS pixels per sprite pixel. */
export function toSvg(grid: Grid, scale = 3): string {
  const rects: string[] = []
  grid.forEach((row, y) => {
    let x = 0
    while (x < SIZE) {
      const letter = row[x] ?? '.'
      let end = x + 1
      while (end < SIZE && row[end] === letter) end++
      if (letter !== '.') rects.push(`<rect x="${x}" y="${y}" width="${end - x}" height="1" fill="${hex(PALETTE[letter]!)}"/>`)
      x = end
    }
  })
  const px = SIZE * scale
  return `<svg xmlns="http://www.w3.org/2000/svg" width="${px}" height="${px}" viewBox="0 0 ${SIZE} ${SIZE}" shape-rendering="crispEdges">${rects.join('')}</svg>`
}

// ---- Narrow places: two characters, the role's letter and the state's mark; work turns a quarter each frame.

const LETTER: Readonly<Record<SpriteRole, string>> = { planner: 'P', reviewer: 'R', 'test-author': 'T', orchestrator: 'S' }
const SPINNER = ['◐', '◓', '◑', '◒']
const MARK: Readonly<Record<Exclude<SpriteState, 'working'>, string>> = { idle: '·', done: '✔', failed: '✘' }

/** The two-character icon for a role in a state, at a frame. */
export function icon(role: SpriteRole, state: SpriteState, frame = 0): string {
  const mark = state === 'working' ? SPINNER[((frame % SPINNER.length) + SPINNER.length) % SPINNER.length]! : MARK[state]
  return LETTER[role] + mark
}

/** The state in words, which every surface shows beside the sprite: a Raster has no alt text. */
export const STATE_WORD: Readonly<Record<SpriteState, string>> = { idle: 'idle', working: 'working', done: 'done', failed: 'failed' }

/** What a sprite says to someone who cannot see it. */
export const altOf = (role: SpriteRole, state: SpriteState) => `${role}: ${STATE_WORD[state]}`

// ---- Animation: four frames a second, only while it shows something that moves.

export const FRAME_MS = 250

/** The frame for an instant: one more every FRAME_MS, so a redraw and a repaint at the same time agree. */
export const frameAt = (nowMs: number) => Math.max(0, Math.floor(nowMs / FRAME_MS))

/** The clock runs only when the setting allows it, a pane with sprites is on screen, and some agent is at work. */
export const animates = (o: { enabled: boolean; shownPanes: number; working: number }) => o.enabled && o.shownPanes > 0 && o.working > 0
