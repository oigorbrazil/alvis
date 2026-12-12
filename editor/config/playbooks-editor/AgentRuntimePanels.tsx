import { useEffect, useState } from 'react'
import type { AgentCall } from './AgentWorkspacePage'

export type Question = { id: string; state: string; cancelled?: boolean; answers?: Record<string, string>; questions: { id: string; question: string; options: string[] }[] }
export type DeliveryQueue = { paused: boolean; items: { id: string; chat_id: string; title: string; prompt: string; state: string; error?: string; mode: string }[] }
export type ContextUsage = { usedTokens?: number; windowTokens?: number; estimated?: boolean; stale?: boolean; compaction?: string }

export function ContextIndicator({ usage }: { usage?: ContextUsage }) {
  if (!usage) return null
  const available = !usage.stale && usage.usedTokens !== undefined && !!usage.windowTokens
  return <small className="agent-runtime-status" title="Janela desta conversa; separada da cota de cinco horas ou semanal.">
    {usage.compaction === 'running' ? 'Compactando contexto…' : available
      ? `Contexto: ${usage.estimated ? '≈ ' : ''}${usage.usedTokens?.toLocaleString()} / ${usage.windowTokens?.toLocaleString()} tokens`
      : usage.compaction === 'completed' ? 'Contexto compactado; aguardando nova medição' : 'Medição de contexto indisponível'}
  </small>
}

export function QuestionCards({ cards = [], reply }: { cards?: Question[]; reply: (id: string, answers: Record<string, string>, cancelled?: boolean) => Promise<void> }) {
  return <>{cards.map(card => <QuestionForm key={card.id} card={card} reply={reply}/>)}</>
}

function QuestionForm({ card, reply }: { card: Question; reply: (id: string, answers: Record<string, string>, cancelled?: boolean) => Promise<void> }) {
  const [answers, setAnswers] = useState<Record<string, string>>({})
  const [busy, setBusy] = useState(false)
  async function send(cancelled = false) { setBusy(true); try { await reply(card.id, answers, cancelled) } finally { setBusy(false) } }
  return <form className="agent-question-card" onSubmit={event => { event.preventDefault(); void send() }}>
    {card.questions.map(question => <fieldset key={question.id}>
      <legend>{question.question}</legend>
      {card.state === 'pending' ? <>
        <div className="agent-actions">{question.options.map(option => <button key={option} type="button" disabled={busy}
          onClick={() => setAnswers(previous => ({ ...previous, [question.id]: option }))}>{option}</button>)}</div>
        <textarea aria-label={question.question} value={answers[question.id] ?? ''} maxLength={4000} required disabled={busy}
          onChange={event => setAnswers(previous => ({ ...previous, [question.id]: event.target.value }))}/>
      </> : <p>{card.cancelled ? 'Pergunta recusada.' : card.answers?.[question.id] ?? 'Pergunta encerrada.'}</p>}
    </fieldset>)}
    {card.state === 'pending' && <div className="agent-actions"><button className="agent-primary" disabled={busy}>Responder</button>
      <button type="button" disabled={busy} onClick={() => void send(true)}>Recusar</button></div>}
  </form>
}

export function QueuePanel({ queue, remote, chat, change }: { queue?: DeliveryQueue; remote: boolean; chat: string; change: (operation: string, data?: Record<string, unknown>) => Promise<void> }) {
  const [edit, setEdit] = useState(''), [text, setText] = useState('')
  if (!queue || !queue.paused && !queue.items.length) return null
  const queued = queue.items.filter(item => item.state === 'queued')
  function move(id: string, delta: number) { const ids = queued.map(item => item.id); const index = ids.indexOf(id); [ids[index], ids[index + delta]] = [ids[index + delta], ids[index]]; void change('reorder', { ids }) }
  return <details className="agent-queue"><summary>Fila · {queue.items.length} pedido(s){queue.paused ? ' · Pausada' : ''}</summary>
    {!remote && <button type="button" onClick={() => void change(queue.paused ? 'resume' : 'pause')}>{queue.paused ? 'Retomar fila' : 'Pausar fila'}</button>}
    <p className="agent-muted">Cada pedido mantém seu provedor e sua permissão.</p>
    <ol>{queue.items.map(item => <li key={item.id}>
      <strong>{item.prompt}</strong><small>{item.title} · {item.mode === 'write' ? 'Pode alterar arquivos' : 'Somente leitura'}</small>
      {item.error && <p role="alert">{item.error}</p>}
      {edit === item.id && <label>Editar pedido<textarea value={text} maxLength={24000} onChange={event => setText(event.target.value)}/>
        <button type="button" disabled={!text.trim()} onClick={() => void change('edit', { delivery: item.id, prompt: text }).then(() => setEdit(''))}>Salvar pedido</button>
        <button type="button" onClick={() => setEdit('')}>Cancelar edição</button></label>}
      {(!remote || item.chat_id === chat) && <div className="agent-actions">
        {item.state === 'queued' ? <button type="button" onClick={() => { setEdit(item.id); setText(item.prompt) }}>Editar</button>
          : <button type="button" onClick={() => void change('retry', { delivery: item.id })}>Tentar novamente</button>}
        {!remote && item.state === 'queued' && <><button type="button" disabled={queued[0]?.id === item.id} onClick={() => move(item.id, -1)}>Subir</button>
          <button type="button" disabled={queued.at(-1)?.id === item.id} onClick={() => move(item.id, 1)}>Descer</button></>}
        <button type="button" onClick={() => void change('cancel', { delivery: item.id })}>Cancelar pedido</button>
      </div>}
    </li>)}</ol>
  </details>
}

type Memory = { id: string; text: string; inclusion: string; revision: number }
export function AgentKnowledgePanel({ call, project, agent, chat, remote }: { call: AgentCall; project: string; agent: string; chat: string; remote: boolean }) {
  const [memories, setMemories] = useState<Memory[]>([]), [query, setQuery] = useState(''), [note, setNote] = useState('')
  const [history, setHistory] = useState<{ id: string; text: string }[]>([]), [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  async function load() { const data = await call<{ memories: Memory[] }>({ action: 'memory', project, agent, query }); setMemories(data.memories) }
  useEffect(() => { let live = true; void call<{ memories: Memory[] }>({ action: 'memory', project, agent }).then(data => { if (live) setMemories(data.memories) }).catch(error => { if (live) setError(String(error)) }); return () => { live = false } }, [call, project, agent])
  async function run(action: () => Promise<void>) { setBusy(true); setError(''); try { await action() } catch (error) { setError((error as Error).message) } finally { setBusy(false) } }
  return <section className="agent-knowledge-tools"><h3>Conhecimento do agente</h3>
    <p className="agent-muted">Essencial fica no contexto; o restante é consultado quando necessário.</p>
    <form onSubmit={event => { event.preventDefault(); void run(async () => { await load(); if (query.trim()) { const data = await call<{ results: { id: string; text: string }[] }>({ action: 'history', project, agent, query }); setHistory(data.results) } else setHistory([]) }) }}>
      <label>Buscar memórias e histórico<input value={query} maxLength={160} onChange={event => setQuery(event.target.value)}/></label><button disabled={busy}>Buscar</button>
    </form>
    {memories.map(memory => <div className="agent-memory-row" key={memory.id}><p>{memory.text}</p><small>{memory.inclusion === 'essential' ? 'Essencial' : 'Pesquisável'}</small>
      {!remote && <div className="agent-actions"><button type="button" disabled={busy} onClick={() => void run(async () => { await call({ action: 'memory', operation: 'save', project, agent, chat, ...memory, inclusion: memory.inclusion === 'essential' ? 'searchable' : 'essential' }); await load() })}>{memory.inclusion === 'essential' ? 'Desafixar' : 'Fixar'}</button>
        <button type="button" disabled={busy} onClick={() => { if (window.confirm('Excluir esta memória? O histórico será preservado.')) void run(async () => { await call({ action: 'memory', operation: 'delete', project, agent, id: memory.id, revision: memory.revision }); await load() }) }}>Excluir</button></div>}
    </div>)}
    {!remote && <form onSubmit={event => { event.preventDefault(); void run(async () => { await call({ action: 'memory', operation: 'save', project, agent, chat, text: note, inclusion: 'searchable' }); setNote(''); await load() }) }}><label>Nova memória<textarea value={note} maxLength={1800} required onChange={event => setNote(event.target.value)}/></label><button disabled={busy || !note.trim()}>Guardar memória</button></form>}
    {history.map(hit => <details key={hit.id}><summary>Mensagem encontrada</summary><p>{hit.text}</p><button type="button" disabled={busy} onClick={() => void run(async () => { const data = await call<{ text: string }>({ action: 'history', operation: 'read', project, agent, turn: hit.id }); setHistory(previous => previous.map(item => item.id === hit.id ? { ...item, text: data.text } : item)) })}>Ler mensagem</button></details>)}
    {error && <p role="alert">{error}</p>}
  </section>
}
