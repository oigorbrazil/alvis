// @vitest-environment happy-dom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import { AgentSettingsPanel } from '../../../../../config/playbooks-editor/AgentSettingsPanel'

afterEach(() => { cleanup(); vi.restoreAllMocks(); vi.unstubAllGlobals() })
it('saves the agent revision without sending a chat request', async () => {
  const agent = { id: 'owner', name: 'Revisão', provider: 'codex' as const, model: null, instructions: '', revision: 3 }
  const call = vi.fn().mockResolvedValue({ profile: { ...agent, instructions: 'Use SQLite', revision: 4 } })
  const saved = vi.fn().mockResolvedValue(undefined)
  render(<AgentSettingsPanel agent={agent} project="project" chat="chat" call={call} access={null} remote={false} onSaved={saved} onClose={() => {}}/>)
  fireEvent.change(screen.getByLabelText('Instruções do agente'), { target: { value: 'Use SQLite' } })
  fireEvent.click(screen.getByRole('button', { name: 'Salvar alterações' }))
  await waitFor(() => expect(saved).toHaveBeenCalledOnce())
  expect(call).toHaveBeenCalledExactlyOnceWith({ action: 'edit-agent', project: 'project', agent: 'owner', revision: 3, name: 'Revisão', model: '', instructions: 'Use SQLite' })
})
it('keeps unsaved settings when the user cancels leaving', () => {
  vi.stubGlobal('confirm', vi.fn().mockReturnValue(false))
  const close = vi.fn()
  render(<AgentSettingsPanel agent={{ id: 'owner', name: 'Agente', provider: 'claude', model: null, revision: 1 }} project="project" chat="" call={vi.fn()} access={null} remote={false} onSaved={async () => {}} onClose={close}/>)
  fireEvent.change(screen.getByLabelText('Nome do agente'), { target: { value: 'Novo nome' } })
  fireEvent.click(screen.getByRole('button', { name: 'Fechar configurações do agente' }))
  expect(close).not.toHaveBeenCalled()
  expect((screen.getByLabelText('Nome do agente') as HTMLInputElement).value).toBe('Novo nome')
})
it('uses the saved normalized values and does not warn about a clean form', async () => {
  const confirm = vi.fn().mockReturnValue(false)
  vi.stubGlobal('confirm', confirm)
  const close = vi.fn()
  const agent = { id: 'owner', name: 'Agente', provider: 'codex' as const, model: null, instructions: '', revision: 1 }
  const call = vi.fn().mockResolvedValue({ profile: { ...agent, name: 'Revisão', model: 'modelo', instructions: 'Use SQLite', revision: 2 } })
  render(<AgentSettingsPanel agent={agent} project="project" chat="chat" call={call} access={null} remote={false} onSaved={async () => {}} onClose={close}/>)
  fireEvent.change(screen.getByLabelText('Nome do agente'), { target: { value: ' Revisão ' } })
  fireEvent.change(screen.getByLabelText('Modelo padrão'), { target: { value: ' modelo ' } })
  fireEvent.change(screen.getByLabelText('Instruções do agente'), { target: { value: ' Use SQLite ' } })
  fireEvent.click(screen.getByRole('button', { name: 'Salvar alterações' }))
  await waitFor(() => expect(screen.getByRole('button', { name: 'Salvar alterações' }).hasAttribute('disabled')).toBe(true))
  expect((screen.getByLabelText('Nome do agente') as HTMLInputElement).value).toBe('Revisão')
  expect((screen.getByLabelText('Modelo padrão') as HTMLInputElement).value).toBe('modelo')
  expect((screen.getByLabelText('Instruções do agente') as HTMLTextAreaElement).value).toBe('Use SQLite')
  fireEvent.click(screen.getByRole('button', { name: 'Fechar configurações do agente' }))
  expect(confirm).not.toHaveBeenCalled()
  expect(close).toHaveBeenCalledOnce()
})
