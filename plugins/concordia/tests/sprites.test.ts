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
  test('every role, state and frame is 12 by 12, in palette letters only', () => {
    for (const { role, state, frame } of every) {
      const grid = sprite(role, state, frame)
      expect(grid).toHaveLength(SIZE)
      for (const row of grid) {
        expect(row).toHaveLength(SIZE)
        for (const letter of row) expect(letter === '.' || letter in PALETTE).toBe(true)
      }
    }
  })

  test('the grid is 12 by 12, drawn as 12 columns by 6 rows of half blocks, with 4 working frames and 1 of the others', () => {
    expect(SIZE).toBe(12)
    expect(RASTER).toEqual({ columns: 12, rows: 6 })
    expect(FRAMES).toEqual({ idle: 1, working: 4, done: 1, failed: 1 })
  })

  test('the four working frames differ for every role, and the motion is in the tool on the right', () => {
    for (const role of ROLES) {
      const frames = [0, 1, 2, 3].map(f => sprite(role, 'working', f))
      expect(new Set(frames.map(g => g.join('\n'))).size).toBe(4)
      const tools = frames.map(g => g.map(r => r.slice(6)).join('\n'))
      expect(new Set(tools).size).toBe(4)
    }
  })

  test('done shows a green tick and failed a red cross in the top right corner, the same for every role', () => {
    const corner = (role: SpriteRole, state: SpriteState) => sprite(role, state).slice(0, 3).map(r => r.slice(9, 12))
    const colors = (rows: string[]) => rows.flatMap(r => [...r]).filter(l => l !== '.').map(l => PALETTE[l]!)
    const green = (c: number) => ((c >> 8) & 255) > ((c >> 16) & 255) && ((c >> 8) & 255) > (c & 255)
    const red = (c: number) => ((c >> 16) & 255) > ((c >> 8) & 255) && ((c >> 16) & 255) > (c & 255)
    for (const role of ROLES) {
      expect(corner(role, 'done')).toEqual(corner('planner', 'done'))
      expect(corner(role, 'failed')).toEqual(corner('planner', 'failed'))
    }
    expect(corner('planner', 'done')).not.toEqual(corner('planner', 'failed'))
    expect(colors(corner('planner', 'done')).some(green)).toBe(true)
    expect(colors(corner('planner', 'failed')).some(red)).toBe(true)
    expect(colors(corner('planner', 'idle')).some(green)).toBe(false)
  })

  test('the test author holds a tube whose liquid is red when the work failed', () => {
    const redBelowCorner = (state: SpriteState) =>
      sprite('test-author', state).slice(3).some(r => [...r.slice(6)].some(l => l !== '.' && ((PALETTE[l]! >> 16) & 255) > ((PALETTE[l]! >> 8) & 255) + 60))
    expect(redBelowCorner('failed')).toBe(true)
    expect(redBelowCorner('working')).toBe(false)
  })

  test('the roles and states differ from each other, and work moves', () => {
    const drawn = new Set(every.map(({ role, state, frame }) => sprite(role, state, frame).join('\n')))
    expect(drawn.size).toBe(every.length)
    // Frames wrap around.
    expect(sprite('planner', 'working', FRAMES.working)).toEqual(sprite('planner', 'working', 0))
    expect(sprite('planner', 'idle', 7)).toEqual(sprite('planner', 'idle', 0))
  })

  test('the palette is small (the approved design has 19 colors), with a dark outline and a light highlight', () => {
    expect(Object.keys(PALETTE).length).toBeLessThanOrEqual(20)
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
      expect(svg).toContain('width="36"')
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
