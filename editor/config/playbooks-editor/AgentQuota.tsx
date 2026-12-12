import { useCallback, useEffect, useState } from 'react'
import { RefreshCw, Sparkles, Terminal } from 'lucide-react'

export type QuotaReading = { name: string; state: string; message: string; observedAt?: string; remainingPercent: number | null; windows: { id: string; label: string; remainingPercent: number | null; resetsAt?: string }[] }
export type AgentQuotaState = { providers: Partial<Record<'codex' | 'claude', QuotaReading>>; busy: boolean; error: string; refresh: () => Promise<void> }
/** The window reads the quota once; a view that receives `shared` uses that reading instead of polling again. */
export function useAgentQuota(remote: boolean, shared?: AgentQuotaState): AgentQuotaState {
  const skip = !!shared
  const [providers, setProviders] = useState<AgentQuotaState['providers']>({}), [busy, setBusy] = useState(false), [error, setError] = useState('')
  const refresh = useCallback(async () => {
    if (remote) { setError('Consulte a cota no computador.'); return }
    setBusy(true)
    try {
      const token = new URLSearchParams(window.location.hash.slice(1)).get('token') ?? ''
      const response = await fetch('/api/agent-usage', { headers: { 'X-Coding-Opus-Token': token } })
      const data = await response.json() as { ok: boolean; providers: AgentQuotaState['providers']; error?: string }
      if (!response.ok || !data.ok) throw new Error(data.error || 'Não foi possível consultar a cota.')
      setProviders(data.providers ?? {}); setError('')
    } catch (reason) { setProviders({}); setError((reason as Error).message) }
    finally { setBusy(false) }
  }, [remote])
  useEffect(() => { if (skip) return; void refresh(); const timer = setInterval(() => { if (!document.hidden) void refresh() }, 300000); return () => clearInterval(timer) }, [refresh, skip])
  return shared ?? { providers, busy, error, refresh }
}
const percent = (value: number) => `${value.toLocaleString('pt-BR', { maximumFractionDigits: 1 })}%`
export function QuotaBadge({ quota, provider, onClick }: { quota: AgentQuotaState; provider: 'codex' | 'claude'; onClick: () => void }) {
  const value = quota.providers[provider]?.remainingPercent
  return <button type="button" className="agent-quota-badge" onClick={onClick} title="Cota da conta no CLI, compartilhada pelos agentes. Ver limites e renovação.">
    {provider === 'claude' ? 'Claude' : 'Codex'} · {value !== null && value !== undefined ? `${percent(value)} restante` : quota.busy ? 'consultando cota…' : 'cota indisponível'}
  </button>
}
export function QuotaDetails({ quota, provider }: { quota: AgentQuotaState; provider: 'codex' | 'claude' }) {
  const value = quota.providers[provider]
  return <section className="agent-quota-details" aria-label="Uso restante da conta">
    <h3>Uso restante</h3><p className="agent-muted">Cota do login {provider === 'claude' ? 'Claude' : 'Codex'} no CLI. Os agentes dessa conta compartilham os limites.</p>
    {value?.windows.map(window => <div className="agent-quota-window" key={window.id}><strong>{window.label}</strong><span>{window.remainingPercent === null ? 'Sem leitura atual' : `${percent(window.remainingPercent)} restante`}</span>
      {window.remainingPercent !== null && <meter min={0} max={100} value={window.remainingPercent} aria-label={`${window.label}: ${percent(window.remainingPercent)} restante`}/>}
      {window.resetsAt && <small>Renova em {new Date(window.resetsAt).toLocaleString('pt-BR', { day: '2-digit', month: 'short', hour: '2-digit', minute: '2-digit' })}</small>}
    </div>)}
    {!value || value.state !== 'ok' ? <p role="status">{quota.busy ? 'Consultando o provedor…' : quota.error || value?.message || 'A cota não está disponível para este login.'}</p> : null}
    {value?.observedAt && <small>Última leitura: {new Date(value.observedAt).toLocaleString('pt-BR')}</small>}
    <p className="agent-muted">A consulta respeita o intervalo do provedor. Esta cota é diferente da janela de contexto da conversa.</p>
    <button type="button" disabled={quota.busy} onClick={() => void quota.refresh()}><RefreshCw size={14}/> Verificar novamente</button>
  </section>
}

export function QuotaRings({ quota, onOpen }: { quota: AgentQuotaState; onOpen: () => void }) {
  return <div className="opus-quota-rings">{(['claude', 'codex'] as const).map((provider) => {
    const name = provider === 'claude' ? 'Claude' : 'Codex'
    const value = quota.providers[provider]?.remainingPercent ?? null
    const label = value === null ? `${name}: ${quota.busy ? 'consultando cota' : 'cota indisponível'}` : `${name}: ${percent(value)} restante`
    const Icon = provider === 'claude' ? Sparkles : Terminal
    return <button type="button" key={provider} aria-label={label} title={label} onClick={onOpen}
      data-level={value === null ? 'none' : value <= 10 ? 'low' : value <= 25 ? 'warn' : 'ok'}>
      <svg viewBox="0 0 32 32" aria-hidden="true"><circle cx="16" cy="16" r="14"/>
        {value !== null && value > 0 && <circle className="opus-quota-value" cx="16" cy="16" r="14" pathLength={100} strokeDasharray={`${Math.min(100, value)} 100`}/>}
      </svg><Icon size={12} aria-hidden="true"/>
    </button>
  })}</div>
}
