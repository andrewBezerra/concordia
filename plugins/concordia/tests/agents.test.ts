import { expect, test } from 'claude-code/testing'

import { isCurrentProgress, parseProgress, progressFileName, slug } from '../hooks/panel/progress'

const VIEW = { component: 'Pane', requestId: 'concordia-agents', props: {} } as any
const SCREEN = { component: 'Pane', requestId: 'concordia-agent', props: {} } as any
const run = ($: any, command: string, args = '') => $.command.run({ command, args })

test('the slug drops accents and turns everything else into dashes', () => {
  expect(slug('Corrigir achados Sonar do Módulo!')).toBe('corrigir-achados-sonar-do-modulo')
})

test('a progress file reads in English or with the old field names, and a bad one counts as none', () => {
  expect(parseProgress('{"done":3,"total":9,"step":"x"}')).toEqual({ done: 3, total: 9, step: 'x' })
  expect(parseProgress('{"feitos":3,"total":9,"etapa":"x"}')).toEqual({ done: 3, total: 9, step: 'x' })
  expect(parseProgress('{"done":3,"total":0}')).toBeUndefined()
  expect(parseProgress('{"total":9}')).toBeUndefined()
})

test('without subagents, the view says there are none', async ($, on) => {
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('agent.list', (): any => ({ value: [] }))
  on('env.get', () => ({ value: undefined }))
  on('process.run', (): any => ({ value: { exitCode: 1, stdout: '', stderr: '' } }))
  await run($, 'concordia-agents')
  const ui = await $.ui.mount({ plugin: 'concordia', surface: 'terminal', ...VIEW })
  expect(await ui.find({ type: 'Text', text: /No subagents in this session/ })).toBeDefined()
  await ui.unmount()
})

const spawned = (on: any, at: number) => {
  on('agent.spawn', (): any => ({ model: 'm', agentId: 'a1' }))
  on('fs.stat', (): any => ({ value: { kind: 'file', size: 1, mtimeMs: at } }))
}
const spawn = ($: any) => $.agent.spawn({ subagentType: 'general-purpose', description: 'x', prompt: 'x' })

test('an agent with a current progress file in the new folder shows the real percentage', async ($, on) => {
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('agent.list', (): any => ({ value: [{ id: 'a1', description: 'Fix the Engine findings', type: 'general-purpose', status: 'running' }] }))
  on('env.get', () => ({ value: 'C:/Users/test' }))
  on('process.run', (): any => ({ value: { exitCode: 1, stdout: '', stderr: '' } }))
  spawned(on, Date.now() + 60_000)
  on('fs.read', ($, e): any =>
    String(e.path).replaceAll('\\', '/').endsWith('/.claude/concordia/agent-progress/fix-the-engine-findings.json')
      ? { value: JSON.stringify({ done: 34, total: 89, step: 'S1192' }) }
      : { deny: 'ENOENT' },
  )
  await spawn($)
  await run($, 'concordia-agents')
  const ui = await $.ui.mount({ plugin: 'concordia', surface: 'terminal', ...VIEW })
  expect(await ui.find({ type: 'Text', text: /38% \(34 of 89\) · S1192/ })).toBeDefined()
  await ui.unmount()
})

test('the view counts the finished agents', async ($, on) => {
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('agent.list', (): any => ({
    value: [
      { id: 'a1', description: 'One', type: 'general-purpose', status: 'running' },
      { id: 'a2', description: 'Two', type: 'general-purpose', status: 'completed' },
    ],
  }))
  on('env.get', () => ({ value: undefined }))
  on('process.run', (): any => ({ value: { exitCode: 1, stdout: '', stderr: '' } }))
  await run($, 'concordia-agents')
  const ui = await $.ui.mount({ plugin: 'concordia', surface: 'terminal', ...VIEW })
  expect(await ui.find({ type: 'Text', text: /1 of 2 finished/ })).toBeDefined()
  await ui.unmount()
})

test('an agent whose end the engine announced counts as finished while $.agent.list() still says running', async ($, on) => {
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('agent.list', (): any => ({
    value: [
      { id: 'a1', description: 'Still going', type: 'general-purpose', status: 'running' },
      { id: 'a2', description: 'Already done', type: 'general-purpose', status: 'running' },
    ],
  }))
  on('env.get', () => ({ value: undefined }))
  on('process.run', (): any => ({ value: { exitCode: 1, stdout: '', stderr: '' } }))
  on('classic.SubagentStop', (): any => ({}))
  await $.classic.SubagentStop({ agent_id: 'a2', agent_type: 'general-purpose', agent_transcript_path: '', stop_hook_active: false })
  await run($, 'concordia-agents')
  const ui = await $.ui.mount({ plugin: 'concordia', surface: 'terminal', ...VIEW })
  expect(await ui.find({ type: 'Text', text: /1 of 2 finished/ })).toBeDefined()
  expect(await ui.find({ type: 'Text', text: /^working/ })).toBeDefined()
  expect(await ui.find({ type: 'Text', text: /^finished/ })).toBeDefined()
  await ui.unmount()
})

for (const [how, resume] of [
  ['SubagentStart', ($: any) => $.classic.SubagentStart({ agent_id: 'a2', agent_type: 'general-purpose' })],
  ['a tool of its own', ($: any) => $.classic.PostToolUse({ agent_id: 'a2', tool_name: 'Bash', tool_input: {}, tool_response: '', tool_use_id: 't' })],
] as const) {
  test(`a stopped agent that is resumed (${how}) is at work again`, async ($, on) => {
    on('ui.open', () => ({ value: { isPlaced: true } }))
    on('agent.list', (): any => ({ value: [{ id: 'a2', description: 'Resumed', type: 'general-purpose', status: 'running' }] }))
    on('env.get', () => ({ value: undefined }))
    on('process.run', (): any => ({ value: { exitCode: 1, stdout: '', stderr: '' } }))
    on('classic.SubagentStop', (): any => ({}))
    on('classic.SubagentStart', (): any => ({}))
    on('classic.PostToolUse', (): any => ({}))
    await $.classic.SubagentStop({ agent_id: 'a2', agent_type: 'general-purpose', agent_transcript_path: '', stop_hook_active: false })
    await resume($)
    await run($, 'concordia-agents')
    const ui = await $.ui.mount({ plugin: 'concordia', surface: 'terminal', ...VIEW })
    expect(await ui.find({ type: 'Text', text: /0 of 1 finished/ })).toBeDefined()
    await ui.unmount()
  })
}

for (const [name, spawnIt, mtime] of [['older than the agent', true, 0], ['of an agent whose start was not seen', false, Date.now() + 60_000]] as const) {
  test(`a progress file ${name} shows no percentage`, async ($, on) => {
    on('ui.open', () => ({ value: { isPlaced: true } }))
    on('agent.list', (): any => ({ value: [{ id: 'a1', description: 'Fix it', type: 'general-purpose', status: 'running' }] }))
    on('env.get', () => ({ value: 'C:/Users/test' }))
    on('process.run', (): any => ({ value: { exitCode: 1, stdout: '', stderr: '' } }))
    spawned(on, mtime)
    on('fs.read', (): any => ({ value: JSON.stringify({ done: 1, total: 2 }) }))
    if (spawnIt) await spawn($)
    await run($, 'concordia-agents')
    const ui = await $.ui.mount({ plugin: 'concordia', surface: 'terminal', ...VIEW })
    expect(await ui.find({ type: 'Text', text: /50%/ })).toBeUndefined()
    await ui.unmount()
  })
}

test('an empty slug is no file, and a file from before the start is not current', () => {
  expect(progressFileName('!!!')).toBeUndefined()
  expect(progressFileName('Fix it')).toBe('fix-it.json')
  expect(isCurrentProgress(99, 100)).toBe(false)
  expect(isCurrentProgress(100, 100)).toBe(true)
})

test('an agent without a progress file gets no invented percentage', async ($, on) => {
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('agent.list', (): any => ({ value: [{ id: 'a1', description: 'Fix the Model', type: 'general-purpose', status: 'running' }] }))
  on('env.get', () => ({ value: 'C:/Users/test' }))
  on('process.run', (): any => ({ value: { exitCode: 1, stdout: '', stderr: '' } }))
  on('fs.read', (): any => ({ deny: 'ENOENT' }))
  await run($, 'concordia-agents')
  const ui = await $.ui.mount({ plugin: 'concordia', surface: 'terminal', ...VIEW })
  expect(await ui.find({ type: 'Text', text: /no progress file/ })).toBeDefined()
  expect(await ui.find({ type: 'Text', text: /\d+%/ })).toBeUndefined()
  await ui.unmount()
})

const CONVERSATION = [
  { role: 'user', text: 'Fix the findings', toolUses: [] },
  { role: 'assistant', text: 'Starting with the Engine.', toolUses: [{ tool_use_id: 't1', tool: 'Bash', input: { description: 'Runs the tests', command: 'dotnet test' } }] },
  { role: 'assistant', text: '', toolUses: [{ tool_use_id: 't2', tool: 'Edit', input: { file_path: 'a.cs' }, isError: true }] },
]

test('the agent link opens the screen with what it said and the tools it used', async ($, on) => {
  const opened: unknown[] = []
  on('ui.open', ($, e) => (opened.push(e), { value: { isPlaced: true } }))
  on('ui.panes', (): any => ({ value: [{ id: 'concordia-agent' }] }))
  on('agent.list', (): any => ({ value: [{ id: 'a1', description: 'Fix the Engine', type: 'general-purpose', status: 'running' }] }))
  on('env.get', () => ({ value: undefined }))
  on('process.run', (): any => ({ value: { exitCode: 1, stdout: '', stderr: '' } }))
  on('session.messages', ($, e): any => (e.agentId === 'a1' ? { value: CONVERSATION } : { value: { deny: 'other' } }))
  await run($, 'concordia-agents')
  const view = await $.ui.mount({ plugin: 'concordia', surface: 'terminal', ...VIEW })
  await view.press({ key: 'view:a1' })
  await view.unmount()
  expect(opened.at(-1)).toMatchObject({ id: 'concordia-agent', title: 'Agent: Fix the Engine' })
  const screen = await $.ui.mount({ plugin: 'concordia', surface: 'terminal', ...SCREEN })
  expect(await screen.find({ type: 'Text', text: /Starting with the Engine/ })).toBeDefined()
  expect(await screen.find({ type: 'Text', text: /Bash: Runs the tests/ })).toBeDefined()
  expect(await screen.find({ type: 'Text', text: /Edit: a\.cs \(failed\)/ })).toBeDefined()
  await screen.unmount()
})

test('the agent command with an unknown id says so and opens nothing', async ($, on) => {
  const opened: unknown[] = []
  on('ui.open', ($, e) => (opened.push(e), { value: { isPlaced: true } }))
  on('agent.list', (): any => ({ value: [] }))
  on('env.get', () => ({ value: undefined }))
  const r = await run($, 'concordia-agent', 'nope')
  expect(String(r.text)).toMatch(/No agent nope/)
  expect(opened).toEqual([])
})

test('a conversation the session cannot read says why on the screen', async ($, on) => {
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('ui.panes', (): any => ({ value: [{ id: 'concordia-agent' }] }))
  on('agent.list', (): any => ({ value: [{ id: 'a1', description: 'Fix', type: 'general-purpose', status: 'running' }] }))
  on('env.get', () => ({ value: undefined }))
  on('session.messages', (): any => ({ value: { deny: 'transcript unavailable' } }))
  await run($, 'concordia-agent', 'a1')
  const screen = await $.ui.mount({ plugin: 'concordia', surface: 'terminal', ...SCREEN })
  expect(await screen.find({ type: 'Text', text: /transcript unavailable/ })).toBeDefined()
  await screen.unmount()
})

test('an agent shows the tokens its turns spent, even with no prompt open', async ($, on) => {
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('agent.list', (): any => ({ value: [{ id: 'a1', description: 'Count me', type: 'general-purpose', status: 'running' }] }))
  on('env.get', () => ({ value: undefined }))
  on('process.run', (): any => ({ value: { exitCode: 1, stdout: '', stderr: '' } }))
  on('turn.complete', (_$: any, e: any) => ({ text: e.answer, usage: e.usage }))
  const usage = (input: number) => ({ input_tokens: input, cache_read_input_tokens: 0, cache_creation_input_tokens: 0, output_tokens: 0, model: 'm' })
  for (const [turnId, input] of [['t1', 9_000], ['t2', 3_000]] as const)
    await $.turn.complete({ turnId, agentId: 'a1', answer: '', durationMs: 1, isAborted: false, reason: 'answer', usage: usage(input) })
  await run($, 'concordia-agents')
  const ui = await $.ui.mount({ plugin: 'concordia', surface: 'terminal', ...VIEW })
  expect(await ui.find({ type: 'Text', text: /12k tok/ })).toBeDefined()
  await ui.unmount()
})

const PANEL = { component: 'Pane', requestId: 'concordia-panel', props: {} } as any

async function reviewerAtWork($: any, on: any, columns?: number) {
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('agent.list', (): any => ({ value: [{ id: 'a1', description: 'Review the diff', type: 'concordia:reviewer', status: 'running' }] }))
  on('env.get', () => ({ value: undefined }))
  on('process.run', (): any => ({ value: { exitCode: 1, stdout: '', stderr: '' } }))
  // The agents view refreshes the list the panel's card reads too.
  await run($, 'concordia-agents')
  return columns === undefined ? PANEL : { ...PANEL, props: { bodyColumns: columns } }
}

test('on the terminal an agent is a Raster sprite of its role, with its state in words beside it', async ($, on) => {
  const pane = await reviewerAtWork($, on, 100)
  const ui = await $.ui.mount({ plugin: 'concordia', surface: 'terminal', ...pane })
  const raster = await ui.find({ type: 'Raster', key: 'sprite:a1' })
  expect(raster?.props).toMatchObject({ columns: 12, rows: 6 })
  expect(await ui.find({ type: 'Text', text: /^working/ })).toBeDefined()
  expect(await ui.find({ type: 'Text', text: 'Review the diff' })).toBeDefined()
  expect(await ui.find({ key: 'view:a1' })).toBeDefined()
  await ui.unmount()
})

for (const surface of ['desktop', 'vscode', 'mobile'] as const) {
  test(`on ${surface} an agent is an SVG sprite that says its role and state`, async ($, on) => {
    const pane = await reviewerAtWork($, on, 100)
    const ui = await $.ui.mount({ plugin: 'concordia', surface, ...pane })
    const svg = await ui.find({ type: 'Svg' })
    expect(svg?.props.alt).toBe('reviewer: working')
    expect(String(svg?.props.source)).toContain('crispEdges')
    expect(await ui.find({ type: 'Raster' })).toBeUndefined()
    await ui.unmount()
  })
}

test('in a narrow pane an agent gets its two-character icon, not a sprite', async ($, on) => {
  const pane = await reviewerAtWork($, on, 50)
  const ui = await $.ui.mount({ plugin: 'concordia', surface: 'terminal', ...pane })
  expect(await ui.find({ type: 'Raster' })).toBeUndefined()
  expect(await ui.find({ type: 'Text', text: /^R[◐◓◑◒]$/ })).toBeDefined()
  expect(await ui.find({ type: 'Text', text: /^working/ })).toBeDefined()
  await ui.unmount()
})
