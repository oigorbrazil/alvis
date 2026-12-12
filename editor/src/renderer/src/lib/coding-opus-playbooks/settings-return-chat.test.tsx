// @vitest-environment happy-dom
import { useEffect, useState } from 'react'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import { CodingOpusEditorApp } from '../../../../../config/playbooks-editor/CodingOpusEditorApp'

vi.mock('../../../../../config/playbooks-editor/AgentWorkspacePage', () => ({
  agentPost: vi.fn().mockResolvedValue({ theme: 'light' }), localWorkspace: vi.fn(),
  AgentWorkspacePage: ({ onLoadSettled }: { onLoadSettled: () => void }) => {
    const [text, setText] = useState('')
    useEffect(onLoadSettled, [onLoadSettled])
    return <textarea aria-label="Rascunho de teste" value={text} onChange={event => setText(event.target.value)}/>
  }
}))
vi.mock('../../../../../config/playbooks-editor/AppSettingsPage', () => ({
  applyAppTheme: vi.fn(), appSettingsSections: [],
  AppSettingsPage: ({ onClose }: { onClose: () => void }) => <button onClick={onClose}>Voltar ao chat de teste</button>
}))
vi.mock('../../../../../config/playbooks-editor/KnowledgePage', () => ({ KnowledgePage: () => null }))
vi.mock('../../../../../config/playbooks-editor/AutomationsPage', () => ({ AutomationsPage: () => null }))
vi.mock('../../../../../config/playbooks-editor/StartupSplash', () => ({ StartupSplash: ({ onComplete }: { onComplete: () => void }) => { useEffect(onComplete, [onComplete]); return null } }))
afterEach(cleanup)
it('returns from the settings gear without unmounting the unsent chat draft', async () => {
  window.history.replaceState(null, '', '#token=test&view=projects')
  render(<CodingOpusEditorApp/>)
  const input = await screen.findByLabelText('Rascunho de teste')
  fireEvent.change(input, { target: { value: 'Continuar este trabalho' } })
  fireEvent.click(screen.getAllByRole('button', { name: /^(Configurações|Settings)$/ })[0])
  fireEvent.click(screen.getByRole('button', { name: 'Voltar ao chat de teste' }))
  await waitFor(() => expect((screen.getByLabelText('Rascunho de teste') as HTMLTextAreaElement).value).toBe('Continuar este trabalho'))
})
