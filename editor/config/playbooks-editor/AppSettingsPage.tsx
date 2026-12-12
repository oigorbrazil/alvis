import { useEffect, useState } from 'react'
import { ArrowLeft, Bell, CloudDownload, Laptop, Palette, Plug, Search, Settings2, UserRound } from 'lucide-react'
import { agentPost } from './AgentWorkspacePage'
import { AccountsPage } from './AccountsPage'
import { IntegrationsPage } from './IntegrationsPage'
import { AgentDevicesPage } from './AgentDevicesPage'
import { useUpdateCheck } from './UpdateCheck'
import './settings-workspace.css'

export const appSettingsSections = [
  { id: 'general', title: 'Geral', icon: Settings2, keywords: 'sobre versão aplicativo perfis projetos' },
  { id: 'appearance', title: 'Aparência', icon: Palette, keywords: 'tema claro escuro sistema cores' },
  { id: 'notifications', title: 'Notificações', icon: Bell, keywords: 'avisos alertas segundo plano' },
  { id: 'accounts', title: 'Contas e modelos', icon: UserRound, keywords: 'codex claude login cota tokens provedores' },
  { id: 'integrations', title: 'Skills e integrações', icon: Plug, keywords: 'memory orchestration context7 rtk cli ferramentas' },
  { id: 'devices', title: 'Dispositivos', icon: Laptop, keywords: 'celular vincular computador conectar remoto' },
  { id: 'updates', title: 'Atualizações', icon: CloudDownload, keywords: 'atualizar github versão' }
] as const
export type SettingsSection = typeof appSettingsSections[number]['id']
type Preferences = { theme: 'light' | 'dark' | 'system'; notifications: boolean; nativeNotifications: boolean; version: string }
export const applyAppTheme = (theme: Preferences['theme']) => {
  document.documentElement.style.colorScheme = theme === 'system' ? 'light dark' : theme
  if (theme === 'system') delete document.documentElement.dataset.opusTheme
  else document.documentElement.dataset.opusTheme = theme
}
const matches = (text: string, query: string) => text.normalize('NFD').replace(/\p{M}/gu, '').toLocaleLowerCase().includes(query.normalize('NFD').replace(/\p{M}/gu, '').toLocaleLowerCase())

export function AppSettingsPage({ initialSection = 'general', onClose, onLoadSettled }: {
  initialSection?: SettingsSection; onClose: () => void; onLoadSettled: () => void
}) {
  const [section, setSection] = useState<SettingsSection>(initialSection)
  const [query, setQuery] = useState('')
  const [preferences, setPreferences] = useState<Preferences | null>(null)
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const updates = useUpdateCheck()
  useEffect(() => {
    let live = true
    void agentPost<Preferences>('/api/app-preferences', {}, true).then(data => {
      if (live) { setPreferences(data); applyAppTheme(data.theme) }
    }).catch(reason => { if (live) setError((reason as Error).message) }).finally(onLoadSettled)
    return () => { live = false }
  }, [onLoadSettled])
  async function save(patch: Partial<Pick<Preferences, 'theme' | 'notifications'>>) {
    setBusy(true); setError('')
    try { const data = await agentPost<Preferences>('/api/app-preferences', patch); setPreferences(data); applyAppTheme(data.theme) }
    catch (reason) { setError((reason as Error).message) }
    finally { setBusy(false) }
  }
  const selected = appSettingsSections.find(item => item.id === section)!
  return <main className="opus-settings-page" lang="pt-BR">
      <aside className="opus-settings-sidebar">
        <header className="opus-settings-heading"><button type="button" aria-label="Voltar" title="Voltar" onClick={onClose}><ArrowLeft size={17} aria-hidden="true"/></button><h1>Configurações</h1></header>
        <label className="opus-settings-search"><Search size={16}/><input type="search" placeholder="Buscar configurações…" aria-label="Buscar configurações" value={query} onChange={event => setQuery(event.target.value)}/></label>
        <nav aria-label="Seções das configurações">{appSettingsSections.filter(item => matches(`${item.title} ${item.keywords}`, query)).map(({ id, title, icon: Icon }) =>
          <button type="button" key={id} aria-current={id === section ? 'page' : undefined} onClick={() => setSection(id)}><Icon size={17}/>{title}</button>)}
          {!appSettingsSections.some(item => matches(`${item.title} ${item.keywords}`, query)) && <p role="status">Nenhuma opção encontrada. Tente outro termo.</p>}
        </nav>
      </aside>
      <div className="opus-settings-content" key={section}>
        {error && <p role="alert" className="opus-settings-error">{error}</p>}
        {section === 'accounts' ? <AccountsPage onLoadSettled={onLoadSettled}/> : section === 'integrations' ? <IntegrationsPage onLoadSettled={onLoadSettled}/> : section === 'devices' ? <AgentDevicesPage onLoadSettled={onLoadSettled}/> : <>
          <header><h2>{selected.title}</h2></header>
          {section === 'general' && <section><h3>Opus Agent{preferences?.version ? ` · versão ${preferences.version}` : ''}</h3><p>Cada perfil organiza seus projetos e agentes. Os chats e o contexto compartilhado pertencem ao agente; suas notas ficam no Second Brain.</p><p>Abra o painel no cabeçalho de um agente para alterar seu modelo, instruções e conhecimento.</p></section>}
          {section === 'appearance' && <fieldset disabled={busy || !preferences}><legend>Tema do aplicativo</legend>{([
            ['light', 'Claro', 'Superfícies claras em tons quentes.'], ['dark', 'Escuro', 'Superfícies escuras para ambientes com menos luz.'], ['system', 'Acompanhar o sistema', 'Usa a preferência de aparência deste computador.']
          ] as const).map(([theme, label, description]) => <label className="opus-settings-choice" key={theme}><input type="radio" name="app-theme" value={theme} checked={preferences?.theme === theme} onChange={() => void save({ theme })}/><span><strong>{label}</strong><small>{description}</small></span></label>)}</fieldset>}
          {section === 'notifications' && <section><label className="opus-settings-choice"><input type="checkbox" disabled={busy || !preferences?.nativeNotifications} checked={preferences?.notifications ?? false} onChange={event => void save({ notifications: event.target.checked })}/><span><strong>Notificações de agentes no Windows</strong><small>Avisos de conclusão, falha e perguntas quando o aplicativo nativo estiver em segundo plano.</small></span></label><p>O Windows também controla a exibição dos avisos. O conteúdo das mensagens não aparece na notificação.</p></section>}
          {section === 'updates' && <section><p>{preferences?.version ? `Versão instalada: ${preferences.version}. ` : ''}Consulte as atualizações publicadas do Opus Agent.</p>{updates.button}{updates.notice}</section>}
          {!preferences && !error && section !== 'updates' && <p role="status">Carregando preferências…</p>}
        </>}
      </div>
  </main>
}
