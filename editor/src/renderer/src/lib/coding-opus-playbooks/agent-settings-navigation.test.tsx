// @vitest-environment happy-dom
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import { AgentWorkspacePage, type AgentCall } from '../../../../../config/playbooks-editor/AgentWorkspacePage'

afterEach(() => { cleanup(); localStorage.clear(); vi.restoreAllMocks(); vi.unstubAllGlobals() })

async function openSettings(save?: Promise<unknown>) {
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ ok: true, json: async () => ({ ok: true, providers: { codex: { name: 'Codex', state: 'ok', remainingPercent: 75, windows: [{ id: '5h', label: '5 horas', remainingPercent: 75, resetsAt: '2030-01-02T00:00:00Z' }] } } }) }))
  const agent = { id: 'owner', name: 'Revisão', provider: 'codex', model: null, instructions: '', revision: 1 }
  const project = { id: 'project', name: 'Projeto', available: true, primary_folder: 'folder', remote: false }
  const call = vi.fn(async (body: Record<string, unknown>) => {
    if (body.action === 'projects' && body.catalog) return { workspaces: [{ id: 'principal', name: 'Principal' }, { id: 'outro', name: 'Outro perfil' }] }
    if (body.action === 'projects') return { projects: [project], bots: [{ ...agent, project_id: project.id, project_name: project.name, latest_chat: 'chat' }] }
    if (body.action === 'project') return { project, profiles: [agent], chats: [{ id: 'chat', title: 'Principal', agent_id: agent.id, is_agent_primary: true, folder_id: 'folder' }], folders: [{ id: 'folder', label: 'Projeto', available: true, remote: false }] }
    if (body.action === 'chat' || body.action === 'send') return { turns: [], checkpoint: {}, reset: true, hasOlder: false, cursor: 0, taskCompleted: false }
    if (body.action === 'edit-agent') return save ?? { profile: { ...agent, instructions: 'Novo contexto', revision: 2 } }
    throw new Error(`Unexpected call: ${String(body.action)}`)
  })
  render(<AgentWorkspacePage call={call as AgentCall}/>)
  fireEvent.click(await screen.findByRole('button', { name: /^Revisão/ }))
  fireEvent.click(await screen.findByRole('button', { name: 'Configurações do agente' }))
  fireEvent.change(await screen.findByLabelText('Instruções do agente'), { target: { value: 'Novo contexto' } })
  return call
}

it('keeps the settings draft across cancelled profile, task, roster, conversation and context navigation', async () => {
  const confirm = vi.fn().mockReturnValue(false)
  vi.stubGlobal('confirm', confirm)
  await openSettings()
  for (const name of ['Outro perfil', 'Tarefas', 'Projetos', 'Nova conversa']) {
    fireEvent.click(screen.getByRole('button', { name }))
    expect((screen.getByLabelText('Instruções do agente') as HTMLTextAreaElement).value).toBe('Novo contexto')
  }
  fireEvent.click(screen.getByLabelText('Ações da conversa'))
  fireEvent.click(screen.getByRole('button', { name: 'Configurações do projeto' }))
  expect((screen.getByLabelText('Instruções do agente') as HTMLTextAreaElement).value).toBe('Novo contexto')
  expect(confirm).toHaveBeenCalledTimes(5)
  expect(within(screen.getByRole('navigation', { name: 'Conversas do agente' })).getByRole('button', { name: 'Principal', current: true })).toBeTruthy()
  confirm.mockReturnValue(true)
  fireEvent.click(screen.getByRole('button', { name: 'Outro perfil' }))
  await waitFor(() => expect(screen.queryByLabelText('Instruções do agente')).toBeNull())
  expect(screen.getByRole('button', { name: 'Outro perfil', current: true })).toBeTruthy()
})

it('does not create another profile if discarding the agent draft is declined', async () => {
  vi.stubGlobal('confirm', vi.fn().mockReturnValue(false))
  const call = await openSettings()
  fireEvent.click(screen.getByLabelText(/Gerenciar perfis/))
  fireEvent.click(screen.getByRole('button', { name: 'Novo perfil' }))
  fireEvent.change(screen.getByLabelText('Nome do novo perfil'), { target: { value: 'Novo perfil' } })
  fireEvent.click(screen.getByRole('button', { name: 'Criar perfil' }))
  await screen.findByText(/As alterações do agente foram mantidas/)
  expect(call.mock.calls.some(([body]) => body.action === 'add-workspace')).toBe(false)
  expect((screen.getByLabelText('Instruções do agente') as HTMLTextAreaElement).value).toBe('Novo contexto')
})

it('blocks navigation until saving finishes, then returns to the same conversation', async () => {
  let finish!: (value: unknown) => void
  const save = new Promise(resolve => { finish = resolve })
  const confirm = vi.fn()
  vi.stubGlobal('confirm', confirm)
  await openSettings(save)
  fireEvent.click(screen.getByRole('button', { name: 'Salvar alterações' }))
  expect(screen.getByRole('button', { name: 'Fechar configurações do agente' }).hasAttribute('disabled')).toBe(true)
  fireEvent.click(screen.getByRole('button', { name: 'Outro perfil' }))
  await screen.findByText('Aguarde a conclusão da operação nas configurações do agente.')
  expect(screen.getByLabelText('Instruções do agente')).toBeTruthy()
  finish({ profile: { id: 'owner', name: 'Revisão', provider: 'codex', model: null, instructions: 'Novo contexto', revision: 2 } })
  await waitFor(() => expect(screen.getByRole('button', { name: 'Fechar configurações do agente' }).hasAttribute('disabled')).toBe(false))
  fireEvent.click(screen.getByRole('button', { name: 'Fechar configurações do agente' }))
  expect(confirm).not.toHaveBeenCalled()
  expect(screen.queryByLabelText('Instruções do agente')).toBeNull()
  expect(within(screen.getByRole('navigation', { name: 'Conversas do agente' })).getByRole('button', { name: 'Principal', current: true })).toBeTruthy()
})

it('sends with Enter, while Shift+Enter and IME composition do not send', async () => {
  vi.stubGlobal('confirm', vi.fn().mockReturnValue(true))
  const call = await openSettings()
  fireEvent.click(screen.getByRole('button', { name: 'Fechar configurações do agente' }))
  const message = screen.getByRole('textbox', { name: 'Mensagem' })
  fireEvent.change(message, { target: { value: 'Revisar a alteração' } })
  fireEvent.keyDown(message, { key: 'Enter', shiftKey: true })
  fireEvent.keyDown(message, { key: 'Enter', isComposing: true })
  expect(call.mock.calls.some(([body]) => body.action === 'send')).toBe(false)
  fireEvent.keyDown(message, { key: 'Enter' })
  await waitFor(() => expect(call.mock.calls.filter(([body]) => body.action === 'send')).toHaveLength(1))
  const request = call.mock.calls.find(([body]) => body.action === 'send')![0]
  expect(request).toMatchObject({ chat: 'chat', profile: 'owner', mode: 'read-only', prompt: 'Revisar a alteração' })
})

it('starts a read-only conversation from the home screen with the chosen agent', async () => {
  const agent = { id: 'owner', name: 'Revisão', provider: 'codex', model: null, instructions: '', revision: 1 }
  const project = { id: 'project', name: 'Projeto', available: true, primary_folder: 'folder', remote: false }
  const call = vi.fn(async (body: Record<string, unknown>) => {
    if (body.action === 'projects' && body.catalog) return { workspaces: [{ id: 'principal', name: 'Principal' }] }
    if (body.action === 'projects') return { projects: [project], bots: [{ ...agent, project_id: project.id, project_name: project.name }] }
    if (body.action === 'project') return { project, profiles: [agent], chats: [], folders: [{ id: 'folder', label: 'Projeto', available: true, remote: false }] }
    if (body.action === 'new-chat') return { id: 'novo' }
    return { turns: [], checkpoint: {}, reset: true, hasOlder: false, cursor: 0, taskCompleted: false }
  })
  vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new Error('offline')))
  render(<AgentWorkspacePage call={call as AgentCall}/>)
  const field = await screen.findByRole('textbox', { name: 'Descreva o pedido' })
  fireEvent.change(field, { target: { value: 'Revisar a entrega' } })
  fireEvent.keyDown(field, { key: 'Enter' })
  await screen.findByRole('textbox', { name: 'Mensagem' })
  const sent = call.mock.calls.filter(([body]) => body.action === 'send').map(([body]) => body)
  expect(sent).toHaveLength(1)
  expect(sent[0]).toMatchObject({ project: 'project', chat: 'novo', profile: 'owner', mode: 'read-only', prompt: 'Revisar a entrega' })
  expect(screen.queryByRole('textbox', { name: 'Descreva o pedido' })).toBeNull()
})

it('opens the agent menu on right click and keeps the chat draft beside the settings', async () => {
  const confirm = vi.fn().mockReturnValue(false)
  vi.stubGlobal('confirm', confirm)
  await openSettings()
  const message = screen.getByRole('textbox', { name: 'Mensagem' })
  fireEvent.change(message, { target: { value: 'Rascunho do próximo pedido' } })
  fireEvent.contextMenu(screen.getByRole('button', { name: /^Revisão/ }), { clientX: 100, clientY: 150 })
  fireEvent.click(screen.getByRole('menuitem', { name: 'Uso restante' }))
  await screen.findByRole('meter', { name: '5 horas: 75% restante' })
  expect((screen.getByRole('textbox', { name: 'Mensagem' }) as HTMLTextAreaElement).value).toBe('Rascunho do próximo pedido')
  fireEvent.click(screen.getByRole('button', { name: /^Agente$/ }))
  expect((screen.getByLabelText('Instruções do agente') as HTMLTextAreaElement).value).toBe('Novo contexto')
  expect(confirm).not.toHaveBeenCalled()
  expect(screen.getByRole('complementary', { name: 'Configurações do agente' })).toBeTruthy()
})
