// The agents' pixel art: one 12×12 character per role, drawn from a short fixed palette, in four states. Plain functions
// only: the grid, its terminal cells (half blocks, two pixels per cell) and its SVG. The art is original to this plugin.

/** Who the sprite is: the plugin's three agents, and the main session for any other agent type. */
export type SpriteRole = 'planner' | 'reviewer' | 'test-author' | 'orchestrator'

export type SpriteState = 'idle' | 'working' | 'done' | 'failed'

/** Twelve rows of twelve palette letters; `.` is transparent. */
export type Grid = readonly string[]

export const SIZE = 12

/**
 * The whole palette. A dark outline and a light highlight around every shape, so a sprite reads on a light theme (the
 * outline) and on a dark one (the fills and the highlight).
 */
export const PALETTE: Readonly<Record<string, number>> = {
  o: 0x1e1b2e, // outline
  w: 0xf5f3ea, // highlight, paper
  W: 0xcfc9b8, // a page in the air
  k: 0x14161f, // screen
  l: 0x8b8a96, // metal: stand, rack, baton, glasses
  d: 0x7a5a3c, // desk
  s: 0xf0c8a0, // skin
  S: 0xa8693f, // skin
  h: 0x5a3a24, // hair
  n: 0x26222c, // hair, tailcoat
  a: 0xb4542c, // hair
  x: 0xc9c8d2, // grey hair
  b: 0x3d7be0, // planner
  r: 0xe0564a, // reviewer, failure
  g: 0x3fb76a, // test author, success
  y: 0xf2c23a, // gold
  p: 0x8a5cd6, // orchestrator
  c: 0x5ec8e0, // chart line
  K: 0x1f3a66, // chart area
}

/** How many frames each state has; only work moves. */
export const FRAMES: Readonly<Record<SpriteState, number>> = { idle: 1, working: 4, done: 1, failed: 1 }

// Each character is a person on the left (columns 0–5) and the tool of the trade on the right (columns 6–11), at a desk.

const SHIRT: Readonly<Record<SpriteRole, string>> = { planner: 'b', reviewer: 'r', 'test-author': 'g', orchestrator: 'p' }
const HAIR: Readonly<Record<SpriteRole, string>> = { planner: 'h', reviewer: 'n', 'test-author': 'a', orchestrator: 'x' }
const SKIN: Readonly<Record<SpriteRole, string>> = { planner: 's', reviewer: 'S', 'test-author': 's', orchestrator: 'S' }

function person(role: SpriteRole): string[] {
  const h = HAIR[role]
  const s = SKIN[role]
  const C = SHIRT[role]
  const g = [
    '......', '.oooo.', `o${h}${h}${h}${h}o`, `o${h}${s}${s}${s}o`, `ok${s}k${s}o`, `o${s}${s}${s}${s}o`,
    '.oooo.', `o${C}${C}${C}${C}o`, `o${C}w${C}${C}o`, `o${C}${C}${C}${C}o`, `o${C}${C}${C}${C}o`, 'dddddd',
  ]
  if (role === 'planner') g[0] = '...o..'
  // The reviewer's glasses.
  if (role === 'reviewer') g[4] = `oklk${s}o`
  if (role === 'test-author') {
    g[1] = `.o${h}${h}o.`
    g[5] = `${h}${s}${s}${s}${s}${h}`
  }
  // The conductor: wild grey hair, a tailcoat and a bow tie.
  if (role === 'orchestrator') {
    g[0] = `.${h}.${h}${h}.`
    g[1] = `${h}oooo${h}`
    g[7] = 'onppno'
    g[8] = 'onwwno'
    g[9] = 'onwwno'
    g[10] = 'onnnno'
  }
  return g
}

function put(g: string[], y: number, x: number, letter: string): void {
  const row = g[y]
  if (row === undefined || x < 0 || x >= row.length) return
  g[y] = row.slice(0, x) + letter + row.slice(x + 1)
}

// The heights of the planner's line chart, one per column; work slides it left by one column a frame.
const SERIES = [0, 2, 1, 3]

// The page of the reviewer's book in the air, per frame of work: lifting on the right, upright, landing on the left.
const PAGE: readonly (readonly [number, number][])[] = [[], [[6, 4], [6, 5], [5, 4]], [[4, 3], [5, 3], [6, 3]], [[6, 0], [6, 1], [5, 1]]]

// The test tube's bubble per frame of work: rising through the liquid, then out of the mouth.
const BUBBLE: readonly (readonly [number, number, 'w' | 'L'])[] = [[7, 3, 'w'], [6, 2, 'w'], [5, 3, 'w'], [1, 2, 'L']]

// The conductor's baton from the right hand: up-right, up, up-right, right; and lowered when idle.
const BATON: readonly (readonly [number, number][])[] = [
  [[6, 1], [5, 2], [4, 3]],
  [[6, 0], [5, 0], [4, 0]],
  [[6, 1], [5, 2], [4, 3]],
  [[7, 1], [7, 2], [7, 3]],
  [[9, 0], [10, 1], [10, 2]],
]

// The same mark for every role when an agent ends, in the top right corner, on a dark tile so it covers what is beneath.
const BADGE: Readonly<Partial<Record<SpriteState, Grid>>> = { done: ['oog', 'gog', 'ogo'], failed: ['ror', 'oro', 'ror'] }

function tool(role: SpriteRole, state: SpriteState, f: number): string[] {
  const g = Array.from({ length: SIZE - 1 }, () => '......').concat('dddddd')
  const working = state === 'working'
  if (role === 'planner') {
    // A monitor with a line chart.
    const heights = [0, 1, 2, 3].map(i => (state === 'idle' ? 0 : SERIES[(i + f) % SERIES.length]!))
    const line = state === 'idle' ? 'l' : 'c'
    const row = (y: number) => heights.map(h => (3 - y === h ? line : 3 - y < h ? 'K' : 'k')).join('')
    ;['oooooo', `o${row(0)}o`, `o${row(1)}o`, `o${row(2)}o`, `o${row(3)}o`, 'oooooo', '..ll..', '..ll..', '..ll..', '.llll.'].forEach((r, i) => (g[i + 1] = r))
  }
  if (role === 'reviewer') {
    // A book, closed while idle; open with lines of text otherwise, a page turning at work.
    if (state === 'idle') {
      g[9] = 'rrrrrr'
      g[10] = 'rwwwwr'
    } else {
      g[7] = 'wwwwww'
      g[8] = 'wlwwlw'
      g[9] = 'wlwwlw'
      g[10] = 'rrrrrr'
    }
    if (working) for (const [y, x] of PAGE[f]!) put(g, y, x, 'W')
  }
  if (role === 'test-author') {
    // A test tube in a rack; the liquid turns red when the agent fails.
    const L = state === 'failed' ? 'r' : 'g'
    ;['.oooo.', '.ow.o.', '.ow.o.', `.o${L}${L}o.`, `.o${L}${L}o.`, `.o${L}${L}o.`, '..oo..', '.llll.', '.l..l.'].forEach((r, i) => (g[i + 2] = r))
    if (working) {
      const [y, x, letter] = BUBBLE[f]!
      put(g, y, x, letter === 'L' ? L : letter)
    }
  }
  if (role === 'orchestrator') {
    // The hand, the baton with a white tip, and a note rising while the music plays.
    const pose = state === 'idle' ? 4 : working ? f : 1
    const baton = BATON[pose]!
    put(g, pose === 4 ? 9 : 7, 0, 's')
    baton.forEach(([y, x], i) => put(g, y, x, i === baton.length - 1 ? 'w' : 'l'))
    if (working) {
      put(g, 4 - f, 4, 'y')
      put(g, 3 - f, 5, 'y')
    }
  }
  BADGE[state]?.forEach((r, y) => [...r].forEach((letter, x) => put(g, y, x + 3, letter)))
  return g
}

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

/** The sprite of a role in a state, at a frame (wrapped to the state's frames). */
export function sprite(role: SpriteRole, state: SpriteState, frame = 0): Grid {
  const f = ((frame % FRAMES[state]) + FRAMES[state]) % FRAMES[state]
  const right = tool(role, state, f)
  return person(role).map((row, y) => row + right[y]!)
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
