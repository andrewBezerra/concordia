import { expect, mock, test } from 'claude-code/testing'

import { animates, FRAME_MS, frameAt, FRAMES, sprite } from '../hooks/panel/sprites'

test('the frame moves on every 250 ms, and a frame past the last wraps to the first', () => {
  expect(FRAME_MS).toBe(250)
  expect([0, 249, 250, 499, 500, 1_000].map(frameAt)).toEqual([0, 0, 1, 1, 2, 4])
  expect(sprite('reviewer', 'working', frameAt(250))).not.toEqual(sprite('reviewer', 'working', frameAt(0)))
  expect(sprite('reviewer', 'working', frameAt(FRAMES.working * FRAME_MS))).toEqual(sprite('reviewer', 'working', 0))
  // The still states draw the same at any frame.
  expect(sprite('planner', 'done', frameAt(750))).toEqual(sprite('planner', 'done', 0))
})

test('the clock runs only with the setting on, a sprite pane on screen and an agent at work', () => {
  expect(animates({ enabled: true, shownPanes: 1, working: 1 })).toBe(true)
  expect(animates({ enabled: false, shownPanes: 1, working: 1 })).toBe(false)
  expect(animates({ enabled: true, shownPanes: 0, working: 1 })).toBe(false)
  expect(animates({ enabled: true, shownPanes: 1, working: 0 })).toBe(false)
})

type World = { shown: boolean; status: string; deny?: string; refuse?: boolean; throws?: boolean }

const refresh = ($: any) => $.command.run({ command: 'concordia-agents', args: '' })

// The test's `on`, with each clock period refused while `world.refuse` is set: the kit takes one `clock.every` hook only.
const refusing = (on: any, world: World): any => (pattern: string, hook: any) =>
  on(pattern, pattern === 'clock.every' ? ($: any, e: any, next: any) => (world.refuse ? { deny: 'refused' } : hook($, e, next)) : hook)

async function animated($: any, on: any, world: World) {
  const clock = mock.clock(refusing(on, world))
  mock.store(on)
  const blits: { requestId: string; key: string }[] = []
  on('ui.blit', (_$: any, e: any) => {
    blits.push({ requestId: e.requestId, key: e.key })
    if (world.throws) throw new Error('blit failed')
    return { value: world.deny ? { deny: world.deny } : {} }
  })
  on('ui.panes', (): any => ({ value: [{ id: 'concordia-panel', title: 'Concordia', isShown: world.shown, isFocused: false, isPlaced: true }] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('agent.list', (): any => ({ value: [{ id: 'a1', description: 'Plan it', type: 'concordia:planner', status: world.status }] }))
  on('env.get', () => ({ value: undefined }))
  on('process.run', (): any => ({ value: { exitCode: 1, stdout: '', stderr: '' } }))
  await refresh($)
  return { clock, blits }
}

test('a working agent on a shown panel is repainted in place, four times a second', async ($, on) => {
  const { clock, blits } = await animated($, on, { shown: true, status: 'running' })
  await clock.advance(1_000)
  expect(blits.length).toBeGreaterThanOrEqual(3)
  expect(blits.every(b => b.requestId === 'concordia-panel' && b.key === 'sprite:a1')).toBe(true)
})

test('the clock stops once the panel is hidden or the agent ends', async ($, on) => {
  const world = { shown: true, status: 'running' }
  const { clock, blits } = await animated($, on, world)
  await clock.advance(500)
  world.shown = false
  await clock.advance(250)
  const atHide = blits.length
  await clock.advance(2_000)
  expect(blits.length).toBe(atHide)
  world.shown = true
  world.status = 'completed'
  await refresh($)
  await clock.advance(2_000)
  expect(blits.length).toBe(atHide)
})

test('nothing moves with no agent at work', async ($, on) => {
  const { clock, blits } = await animated($, on, { shown: true, status: 'completed' })
  await clock.advance(2_000)
  expect(blits).toEqual([])
})

test('with animate_sprites off, nothing is repainted', { options: { animate_sprites: false } }, async ($, on) => {
  const { clock, blits } = await animated($, on, { shown: true, status: 'running' })
  await clock.advance(2_000)
  expect(blits).toEqual([])
})

test('a sprite with no Raster mounted (an Svg surface, the narrow icon) stops the clock, and a refresh does not start it again', async ($, on) => {
  const { clock, blits } = await animated($, on, { shown: true, status: 'running', deny: 'not mounted' })
  await clock.advance(2_000)
  expect(blits.length).toBe(1)
  await refresh($)
  await clock.advance(2_000)
  expect(blits.length).toBe(1)
})

test('a blit that throws counts as not taken, so the clock stops as for a denied blit', async ($, on) => {
  const { clock, blits } = await animated($, on, { shown: true, status: 'running', throws: true })
  await clock.advance(2_000)
  expect(blits.length).toBe(1)
})

// The agents refresh runs every 2 s: the first after the refusal still counts the frames from before it, the next finds none.
test('a clock the engine ended by refusing a period is started again within two refreshes', async ($, on) => {
  const world: World = { shown: true, status: 'running' }
  const { clock, blits } = await animated($, on, world)
  await clock.advance(500)
  world.refuse = true
  await clock.advance(250)
  const atRefusal = blits.length
  await clock.advance(1_000)
  expect(blits.length).toBe(atRefusal)
  world.refuse = false
  await refresh($)
  await clock.advance(1_000)
  expect(blits.length).toBe(atRefusal)
  await refresh($)
  await clock.advance(1_000)
  expect(blits.length).toBeGreaterThan(atRefusal + 2)
})

test('a sprite drawn as a Raster again is animated again', async ($, on) => {
  const world: World = { shown: true, status: 'running', deny: 'not mounted' }
  const { clock, blits } = await animated($, on, world)
  await clock.advance(1_000)
  const atDeny = blits.length
  world.deny = undefined
  const ui = await $.ui.mount({ plugin: 'concordia', surface: 'terminal', requestId: 'concordia-panel', component: 'Pane', props: { bodyColumns: 100 } } as any)
  await refresh($)
  await clock.advance(1_000)
  expect(blits.length).toBeGreaterThan(atDeny + 2)
  await ui.unmount()
})
