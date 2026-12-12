import { Fragment, useEffect, useRef, useState, type ReactNode } from 'react'
import { Check, ChevronRight, Copy, Terminal } from 'lucide-react'
import type { Turn } from './AgentWorkspacePage'

export function CopyText({ text, label }: { text: string; label: string }) {
  const [state, setState] = useState('')
  const timer = useRef<ReturnType<typeof setTimeout> | undefined>(undefined)
  useEffect(() => () => clearTimeout(timer.current), [])
  return <span className="chat-copy"><button type="button" title={label} aria-label={label} onClick={async () => {
    try { await navigator.clipboard.writeText(text); setState('Copiado') }
    catch { setState('Não foi possível copiar. Selecione o texto e use Ctrl+C.') }
    clearTimeout(timer.current); timer.current = setTimeout(() => setState(''), 3000)
  }}>{state === 'Copiado' ? <Check size={14}/> : <Copy size={14}/>}<span>{label === 'Copiar código' ? 'Copiar' : ''}</span></button>
    <span className="chat-copy-feedback" role="status">{state}</span></span>
}

function inline(text: string): ReactNode {
  return text.split(/(`[^`]+`|\*\*[^*]+\*\*|\[[^\]]+\]\((?:<[^>]+>|[^)]+)\))/g).map((part, index) => {
    if (part.startsWith('`') && part.endsWith('`')) return <code key={index}>{part.slice(1, -1)}</code>
    if (part.startsWith('**') && part.endsWith('**')) return <strong key={index}>{part.slice(2, -2)}</strong>
    const link = /^\[([^\]]+)\]\((?:<([^>]+)>|([^)]+))\)$/.exec(part)
    if (link) {
      const url = link[2] || link[3]
      return /^https?:\/\//i.test(url) ? <a key={index} href={url} target="_blank" rel="noreferrer">{link[1]}</a> : <span key={index} title={url}>{link[1]}</span>
    }
    return <Fragment key={index}>{part}</Fragment>
  })
}

export function ChatMarkdown({ text }: { text: string }) {
  const lines = text.replace(/\r\n/g, '\n').split('\n'), blocks: ReactNode[] = []
  const special = /^(?:```|#{1,4}\s|\s*[-*+]\s|\s*\d+[.)]\s|>\s)/
  for (let i = 0; i < lines.length; i++) {
    const line = lines[i], key = i
    if (!line.trim()) continue
    if (line.startsWith('```')) {
      const language = line.slice(3).trim(), code: string[] = []
      while (++i < lines.length && !lines[i].startsWith('```')) code.push(lines[i])
      const value = code.join('\n')
      blocks.push(<div className="chat-code" key={key}><div className="chat-code-toolbar"><span>{language || 'Código'}</span><CopyText text={value} label="Copiar código"/></div><pre><code>{value}</code></pre></div>); continue
    }
    const heading = /^(#{1,4})\s+(.+)$/.exec(line)
    if (heading) { blocks.push(heading[1].length < 3 ? <h3 key={key}>{inline(heading[2])}</h3> : <h4 key={key}>{inline(heading[2])}</h4>); continue }
    if (line.includes('|') && /^\s*\|?\s*:?-{3,}:?\s*\|/.test(lines[i + 1] ?? '')) {
      const cells = (row: string) => row.trim().replace(/^\||\|$/g, '').split('|')
      const headings = cells(line), rows: string[][] = []; i++
      while (i + 1 < lines.length && lines[i + 1].includes('|') && lines[i + 1].trim()) rows.push(cells(lines[++i]))
      blocks.push(<div className="chat-table" key={key}><table><thead><tr>{headings.map((cell, j) => <th key={j}>{inline(cell.trim())}</th>)}</tr></thead><tbody>{rows.map((row, j) => <tr key={j}>{row.map((cell, k) => <td key={k}>{inline(cell.trim())}</td>)}</tr>)}</tbody></table></div>); continue
    }
    const list = /^\s*(?:([-*+])|\d+[.)])\s+(.+)$/.exec(line)
    if (list) {
      const ordered = !list[1], items = [list[2]]
      while (i + 1 < lines.length) { const next = /^\s*(?:([-*+])|\d+[.)])\s+(.+)$/.exec(lines[i + 1]); if (!next || !next[1] !== ordered) break; items.push(next[2]); i++ }
      const content = items.map((item, j) => <li key={j}>{inline(item)}</li>)
      const start = ordered ? Number(/^\s*(\d+)/.exec(line)?.[1] ?? 1) : undefined
      blocks.push(ordered ? <ol key={key} start={start}>{content}</ol> : <ul key={key}>{content}</ul>); continue
    }
    if (/^>\s/.test(line)) { blocks.push(<blockquote key={key}>{inline(line.replace(/^>\s?/, ''))}</blockquote>); continue }
    const paragraph = [line]
    while (i + 1 < lines.length && lines[i + 1].trim() && !special.test(lines[i + 1])) {
      if (lines[i + 1].includes('|') && /^\s*\|?\s*:?-{3,}:?\s*\|/.test(lines[i + 2] ?? '')) break
      paragraph.push(lines[++i])
    }
    blocks.push(<p key={key}>{inline(paragraph.join('\n'))}</p>)
  }
  return <div className="chat-markdown">{blocks}</div>
}

export function ChatMessage({ turn, children }: { turn: Turn; children?: ReactNode }) {
  const response = turn.result || turn.partial || '', working = ['starting', 'running', 'stopping', 'needs_input'].includes(turn.state)
  const state = ({ starting: 'Iniciando…', running: 'Trabalhando…', stopping: 'Interrompendo…', needs_input: 'Aguardando sua resposta' } as Record<string, string>)[turn.state]
  const date = new Date(turn.created)
  return <>
    <div className="agent-user-message"><p><span className="agent-sr-only">Você: </span>{turn.prompt}</p>{turn.attachments?.map(file => <small key={file.id}>Anexo · {file.name}</small>)}</div>
    <div className="agent-agent-message chat-response"><div className="agent-message-body">
      {turn.activity ? <details className="chat-activity"><summary><ChevronRight size={13}/><Terminal size={14}/>{working ? state : 'Atividade do agente'}</summary><pre>{turn.activity}</pre></details>
        : working && <p className="chat-working" role="status">{state}</p>}
      {response && <ChatMarkdown text={response}/>}
      {turn.error && <div className="chat-failure" role="alert"><strong>Não foi possível concluir</strong><p>{turn.error}</p></div>}
      {!response && !turn.error && !working && <p className="agent-muted">{['stopped', 'cancelled'].includes(turn.state) ? 'Execução interrompida.' : 'Execução encerrada.'}</p>}
      {response && !turn.error && ['failed', 'stopped', 'cancelled'].includes(turn.state) && <p className="chat-working">{turn.state === 'failed' ? 'Execução falhou.' : 'Execução interrompida.'}</p>}
      {children}
      <footer className="chat-message-footer">{response && <CopyText text={response} label="Copiar resposta"/>}
        <span>{turn.profile || (turn.provider === 'claude' ? 'Claude' : 'Codex')}{turn.model ? ` · ${turn.model}` : ''}</span>
        {!Number.isNaN(date.getTime()) && <time dateTime={turn.created}>{date.toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit' })}</time>}
      </footer>
    </div></div>
  </>
}
