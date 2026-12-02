import { describe, expect, test } from 'claude-code/testing'

import { altOf, DEFAULT_COLOR, FRAMES, icon, PALETTE, RASTER, rasterCells, roleOf, SIZE, sprite, stateOf, toBase64, toCells, toSvg, type SpriteRole, type SpriteState } from '../hooks/panel/sprites'

const ROLES: SpriteRole[] = ['planner', 'reviewer', 'test-author', 'orchestrator']
const STATES: SpriteState[] = ['idle', 'working', 'done', 'failed']
const every = ROLES.flatMap(role => STATES.flatMap(state => Array.from({ length: FRAMES[state] }, (_, frame) => ({ role, state, frame }))))

const fromBase64 = (text: string) => {
  const alphabet = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/'
  const bits = [...text.replace(/=+$/, '')].map(c => alphabet.indexOf(c).toString(2).padStart(6, '0')).join('')
  const bytes = bits.match(/.{8}/g) ?? []
  return Uint8Array.from(bytes.map(b => parseInt(b, 2)))
}

describe('the sprites', () => {
  test('every role, state and frame is 16 by 16, in palette letters only', () => {
    for (const { role, state, frame } of every) {
      const grid = sprite(role, state, frame)
      expect(grid).toHaveLength(SIZE)
      for (const row of grid) {
        expect(row).toHaveLength(SIZE)
        for (const letter of row) expect(letter === '.' || letter in PALETTE).toBe(true)
      }
    }
  })

  test('the roles and states differ from each other, and work moves', () => {
    const drawn = new Set(every.map(({ role, state, frame }) => sprite(role, state, frame).join('\n')))
    expect(drawn.size).toBe(every.length)
    expect(FRAMES.working).toBeGreaterThanOrEqual(2)
    expect(FRAMES.working).toBeLessThanOrEqual(4)
    // Frames wrap around.
    expect(sprite('planner', 'working', FRAMES.working)).toEqual(sprite('planner', 'working', 0))
    expect(sprite('planner', 'idle', 7)).toEqual(sprite('planner', 'idle', 0))
  })

  test('the palette is short, with a dark outline and a light highlight', () => {
    expect(Object.keys(PALETTE).length).toBeLessThanOrEqual(8)
    const light = (c: number) => ((c >> 16) & 255) + ((c >> 8) & 255) + (c & 255)
    expect(light(PALETTE.o!)).toBeLessThan(150)
    expect(light(PALETTE.w!)).toBeGreaterThan(650)
  })

  test('agent types map to roles, the plugin prefix optional, and anything else is the main session', () => {
    expect(roleOf('concordia:planner')).toBe('planner')
    expect(roleOf('reviewer')).toBe('reviewer')
    expect(roleOf('concordia:test-author')).toBe('test-author')
    expect(roleOf('general-purpose')).toBe('orchestrator')
    expect(roleOf(undefined)).toBe('orchestrator')
  })

  test('statuses map to states', () => {
    expect(['running', 'pending', 'completed', 'failed', 'killed', 'waiting'].map(stateOf)).toEqual(['working', 'idle', 'done', 'failed', 'failed', 'idle'])
  })
})

describe('the terminal cells', () => {
  test('two pixels per cell, width-1 half blocks or a space, and never the default foreground over a pixel', () => {
    for (const { role, state, frame } of every) {
      const words = toCells(sprite(role, state, frame))
      expect(words).toHaveLength(RASTER.columns * RASTER.rows * 3)
      for (let i = 0; i < words.length; i += 3) {
        expect([0x20, 0x2580, 0x2584]).toContain(words[i]!)
        if (words[i] !== 0x20) expect(words[i + 1]).not.toBe(DEFAULT_COLOR)
      }
    }
  })

  test('the base64 is standard, and decodes back to the same triplets, little-endian', () => {
    expect(toBase64(Uint8Array.of(77, 97, 110))).toBe('TWFu')
    expect(toBase64(Uint8Array.of(77, 97))).toBe('TWE=')
    expect(toBase64(Uint8Array.of(77))).toBe('TQ==')
    const grid = sprite('reviewer', 'failed')
    const bytes = fromBase64(rasterCells(grid))
    const view = new DataView(bytes.buffer)
    const back = Array.from({ length: bytes.length / 4 }, (_, i) => view.getUint32(i * 4, true))
    expect(back).toEqual(toCells(grid))
  })
})

describe('the SVG and the narrow icon', () => {
  test('the SVG is crisp, sized by its scale, and far under the engine limit', () => {
    for (const { role, state, frame } of every) {
      const svg = toSvg(sprite(role, state, frame))
      expect(svg.startsWith('<svg ')).toBe(true)
      expect(svg).toContain('shape-rendering="crispEdges"')
      expect(svg).toContain('width="48"')
      expect(svg.length).toBeLessThan(131_072 / 4)
    }
  })

  test('the icon is two characters, and work turns', () => {
    for (const { role, state, frame } of every) expect([...icon(role, state, frame)]).toHaveLength(2)
    expect(icon('planner', 'done')).toBe('P✔')
    expect(icon('reviewer', 'failed')).toBe('R✘')
    expect(icon('test-author', 'working', 0)).not.toBe(icon('test-author', 'working', 1))
    expect(altOf('planner', 'working')).toBe('planner: working')
  })
})
