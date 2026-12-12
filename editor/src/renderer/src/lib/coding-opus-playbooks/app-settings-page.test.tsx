// @vitest-environment happy-dom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import { AppSettingsPage } from '../../../../../config/playbooks-editor/AppSettingsPage'
import { agentPost } from '../../../../../config/playbooks-editor/AgentWorkspacePage'

vi.mock('../../../../../config/playbooks-editor/AgentWorkspacePage', () => ({ agentPost: vi.fn() }))
vi.mock('../../../../../config/playbooks-editor/AccountsPage', () => ({ AccountsPage: () => <p>Contas locais</p> }))
vi.mock('../../../../../config/playbooks-editor/IntegrationsPage', () => ({ IntegrationsPage: () => <p>Ferramentas locais</p> }))
vi.mock('../../../../../config/playbooks-editor/AgentDevicesPage', () => ({ AgentDevicesPage: () => <p>Dispositivos locais</p> }))
vi.mock('../../../../../config/playbooks-editor/UpdateCheck', () => ({ useUpdateCheck: () => ({ button: <button>Verificar atualizações</button>, notice: null }) }))
afterEach(() => { cleanup(); vi.resetAllMocks(); delete document.documentElement.dataset.opusTheme })
it('finds the integration settings by a tool name', async () => {
  vi.mocked(agentPost).mockResolvedValue({ theme: 'light', notifications: true, nativeNotifications: true, version: '57' })
  render(<AppSettingsPage onClose={() => {}} onLoadSettled={() => {}}/>)
  await screen.findByText('Opus Agent · versão 57')
  fireEvent.change(screen.getByRole('searchbox'), { target: { value: 'RTK' } })
  fireEvent.click(screen.getByRole('button', { name: 'Skills e integrações' }))
  expect(screen.getByText('Ferramentas locais')).toBeDefined()
  expect(screen.queryByRole('button', { name: 'Contas e modelos' })).toBeNull()
})
it('keeps the saved theme when a preference update fails', async () => {
  vi.mocked(agentPost).mockResolvedValueOnce({ theme: 'light', notifications: true, nativeNotifications: true, version: '57' }).mockRejectedValueOnce(new Error('Falha ao salvar'))
  render(<AppSettingsPage initialSection="appearance" onClose={() => {}} onLoadSettled={() => {}}/>)
  await waitFor(() => expect((screen.getByRole('radio', { name: /^Claro/ }) as HTMLInputElement).disabled).toBe(false))
  fireEvent.click(screen.getByRole('radio', { name: /^Escuro/ }))
  await screen.findByRole('alert')
  expect(document.documentElement.dataset.opusTheme).toBe('light')
  expect((screen.getByRole('radio', { name: /^Claro/ }) as HTMLInputElement).checked).toBe(true)
})
