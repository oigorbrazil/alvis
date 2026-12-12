// @vitest-environment happy-dom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import { ChatMarkdown, ChatMessage } from '../../../../../config/playbooks-editor/ChatMessage'

afterEach(() => { cleanup(); vi.restoreAllMocks() })

it('renders readable Markdown and copies the original code without markup', async () => {
  const writeText = vi.fn().mockResolvedValue(undefined)
  vi.spyOn(navigator.clipboard, 'writeText').mockImplementation(writeText)
  render(<ChatMarkdown text={'## Resultado\n\nUse **SQLite** e `context.md`.\n\n- Revisar\n- Testar\n\n```ts\nconst ready = true\n```'}/>)
  expect(screen.getByRole('heading', { name: 'Resultado' })).toBeTruthy()
  expect(screen.getAllByRole('listitem')).toHaveLength(2)
  fireEvent.click(screen.getByRole('button', { name: 'Copiar código' }))
  await waitFor(() => expect(writeText).toHaveBeenCalledExactlyOnceWith('const ready = true'))
  await screen.findByText('Copiado')
})

it('keeps markup inert and does not make executable links', () => {
  render(<ChatMarkdown text={'<script>throw new Error("unsafe")</script>\n\n[Abrir](javascript:alert)\n\n[Docs](https://example.com/docs)'}/>)
  expect(screen.getAllByRole('link')).toHaveLength(1)
  expect(screen.getByRole('link', { name: 'Docs' }).getAttribute('rel')).toBe('noreferrer')
  expect(document.querySelector('script')).toBeNull()
})

it('keeps activity separate from the response and exposes failure and question states', () => {
  render(<ChatMessage turn={{ id: 'turn', profile_id: 'owner', profile: 'Revisão', provider: 'claude', prompt: 'Confira o projeto', reset: false, state: 'failed', created: '2026-12-11T12:00:00-03:00', partial: 'Revisei **dois arquivos**.', activity: 'Verificando arquivos', error: 'A conexão caiu. Tente novamente.' }}><p>Pergunta do agente</p></ChatMessage>)
  expect(screen.getByText('Verificando arquivos').closest('details')?.open).toBe(false)
  expect(screen.getByRole('alert').textContent).toContain('A conexão caiu')
  expect(screen.getByText('Pergunta do agente')).toBeTruthy()
  expect(screen.getByRole('button', { name: 'Copiar resposta' })).toBeTruthy()
})
