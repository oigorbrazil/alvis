// @vitest-environment happy-dom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import { ContextIndicator, QuestionCards, QueuePanel } from '../../../../../config/playbooks-editor/AgentRuntimePanels'

afterEach(cleanup)
it('keeps a question unanswered until the user explicitly responds', async () => {
  const reply = vi.fn().mockResolvedValue(undefined)
  render(<QuestionCards cards={[{id:'question',state:'pending',questions:[{id:'database',question:'Qual banco?',options:['SQLite','PostgreSQL']}]}]} reply={reply}/>)
  expect(reply).not.toHaveBeenCalled()
  fireEvent.click(screen.getByRole('button',{name:'SQLite'}))
  expect(reply).not.toHaveBeenCalled()
  fireEvent.click(screen.getByRole('button',{name:'Responder'}))
  await waitFor(()=>expect(reply).toHaveBeenCalledWith('question',{database:'SQLite'},false))
})
it('cancels the selected queued delivery and keeps controls explicit', () => {
  const change=vi.fn().mockResolvedValue(undefined)
  render(<QueuePanel queue={{paused:false,items:[{id:'delivery',chat_id:'chat',title:'Chat',prompt:'Next request',state:'queued',mode:'read-only'}]}} remote={false} chat="chat" change={change}/>)
  fireEvent.click(screen.getByRole('button',{name:'Cancelar pedido'}))
  expect(change).toHaveBeenCalledWith('cancel',{delivery:'delivery'})
})
it('does not display a guessed or stale context number', () => {
  render(<ContextIndicator usage={{usedTokens:180,windowTokens:200,stale:true,compaction:'completed'}}/>)
  expect(screen.getByText('Contexto compactado; aguardando nova medição')).toBeDefined()
  expect(screen.queryByText('180')).toBeNull()
})
