import { useEffect, useState, type ReactNode } from 'react'
import { X, Download, Save } from 'lucide-react'
import type { AgentCall } from './AgentWorkspacePage'
import { AgentKnowledgePanel } from './AgentRuntimePanels'
import './settings-workspace.css'

export type AgentPreferences = { id: string; name: string; provider: 'codex' | 'claude'; model: string | null; instructions?: string; revision?: number }
export type AgentSettingsSection = 'agent' | 'knowledge' | 'context' | 'access' | 'usage'
export function AgentSettingsPanel({ agent, project, chat, call, access, usage, initialSection = 'agent', onSaved, onClose, remote, onDirtyChange, onBusyChange }: {
  agent: AgentPreferences; project: string; chat: string; call: AgentCall; access: ReactNode
  onSaved: () => Promise<void>; onClose: () => void; remote: boolean; onDirtyChange?: (dirty: boolean) => void
  onBusyChange?: (busy: boolean) => void
  initialSection?: AgentSettingsSection; usage?: ReactNode
}) {
  const [tab, setTab] = useState<AgentSettingsSection>(initialSection)
  const [original, setOriginal] = useState(agent)
  const [name, setName] = useState(agent.name)
  const [model, setModel] = useState(agent.model ?? '')
  const [instructions, setInstructions] = useState(agent.instructions ?? '')
  const [context, setContext] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const dirty = name !== original.name || model !== (original.model ?? '') || instructions !== (original.instructions ?? '')
  useEffect(() => { onDirtyChange?.(dirty); return () => onDirtyChange?.(false) }, [dirty, onDirtyChange])
  useEffect(() => { onBusyChange?.(busy); return () => onBusyChange?.(false) }, [busy, onBusyChange])
  useEffect(() => {
    if (!dirty) return
    const guard = (event: BeforeUnloadEvent) => { event.preventDefault(); event.returnValue = '' }
    window.addEventListener('beforeunload', guard)
    return () => window.removeEventListener('beforeunload', guard)
  }, [dirty])
  async function select(next: typeof tab) {
    setTab(next); setError('')
    if (next === 'context') {
      setContext(null); setBusy(true)
      try { const data = await call<{ markdown: string }>({ action: 'agent-context', project, agent: agent.id }); setContext(data.markdown) }
      catch (reason) { setError((reason as Error).message) }
      finally { setBusy(false) }
    }
  }
  useEffect(() => { void select(initialSection) }, [initialSection])
  const close = () => { if (!dirty || window.confirm('Sair sem salvar as alterações deste agente?')) onClose() }
  const download = () => {
    if (context === null) return
    const url = URL.createObjectURL(new Blob([context], { type: 'text/markdown;charset=utf-8' }))
    const link = document.createElement('a'); link.href = url; link.download = 'context.md'; link.click(); URL.revokeObjectURL(url)
  }
  return <section className="opus-agent-settings" aria-labelledby="agent-preferences-title">
    <header><div><h2 id="agent-preferences-title">Configurações do agente</h2><p className="agent-muted">{agent.name}</p></div><button type="button" aria-label="Fechar configurações do agente" title="Fechar configurações do agente" disabled={busy} onClick={close}><X size={16}/></button></header>
    <nav aria-label="Seções do agente">{([
      ['agent', 'Agente'], ['knowledge', 'Conhecimento'], ['context', 'Contexto .md'], ['access', 'Pastas e permissões'], ['usage', 'Uso restante']
    ] as const).map(([id, title]) => <button type="button" key={id} aria-current={tab === id ? 'page' : undefined} disabled={busy} onClick={() => void select(id)}>{title}</button>)}</nav>
    {tab === 'agent' && <form className="agent-form" onSubmit={event => {
      event.preventDefault(); setError(''); setBusy(true)
      void call<{ profile: AgentPreferences }>({ action: 'edit-agent', project, agent: agent.id, revision: original.revision, name, model, instructions })
        .then(async data => {
          setOriginal(data.profile); setName(data.profile.name); setModel(data.profile.model ?? ''); setInstructions(data.profile.instructions ?? '')
          await onSaved()
        }).catch(reason => setError((reason as Error).message)).finally(() => setBusy(false))
    }}>
      <label>Nome do agente<input value={name} required maxLength={80} disabled={remote || busy} onChange={event => setName(event.target.value)}/></label>
      <p className="agent-muted">Provedor · {agent.provider === 'claude' ? 'Claude' : 'Codex'}</p>
      <label>Modelo padrão<input value={model} maxLength={120} placeholder="Padrão do provedor" disabled={remote || busy} onChange={event => setModel(event.target.value)}/></label>
      <p className="agent-muted">O modelo de um pedido também pode ser escolhido no chat.</p>
      <label>Instruções do agente<textarea value={instructions} rows={6} maxLength={7000} disabled={remote || busy} onChange={event => setInstructions(event.target.value)}/></label>
      <p className="agent-muted">Estas instruções acompanham os próximos pedidos deste agente, em todos os seus chats.</p>
      {!remote && <div className="agent-actions"><button className="agent-primary" disabled={busy || !dirty}><Save size={16}/>{busy ? 'Salvando…' : 'Salvar alterações'}</button><button type="button" disabled={busy || !dirty} onClick={() => { setName(original.name); setModel(original.model ?? ''); setInstructions(original.instructions ?? '') }}>Descartar alterações</button></div>}
    </form>}
    {tab === 'knowledge' && <AgentKnowledgePanel call={call} project={project} agent={agent.id} chat={chat} remote={remote}/>}
    {tab === 'context' && <><p className="agent-muted">Resumo atualizado automaticamente. O histórico completo permanece nos chats deste agente.</p><button type="button" disabled={context === null} onClick={download}><Download size={16}/> Baixar .md</button>{context === null ? !error && <p role="status">Carregando contexto…</p> : <pre>{context}</pre>}</>}
    {tab === 'access' && access}
    {tab === 'usage' && usage}
    {error && <p role="alert" className="opus-settings-error">{error}</p>}
  </section>
}
