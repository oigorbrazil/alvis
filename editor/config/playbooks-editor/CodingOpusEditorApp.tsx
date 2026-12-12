import { useCallback, useEffect, useState } from 'react'
import { BookOpen, MessageCircle, Settings, Zap } from 'lucide-react'
import { AgentWorkspacePage, agentPost, localWorkspace } from './AgentWorkspacePage'
import { AppSettingsPage, appSettingsSections, applyAppTheme, type SettingsSection } from './AppSettingsPage'
import { KnowledgePage } from './KnowledgePage'
import { AutomationsPage } from './AutomationsPage'
import { QuotaRings, useAgentQuota } from './AgentQuota'
import { StartupSplash } from './StartupSplash'
import { localize as t } from './knowledge-model'
import './opus-shell.css'

type AppView = 'projects' | 'notes' | 'automations' | 'settings'
const primaryViews = [
  { view: 'projects', name: t('Agentes', 'Agents'), icon: MessageCircle },
  { view: 'notes', name: 'Second Brain', icon: BookOpen },
  { view: 'automations', name: t('Automações', 'Automations'), icon: Zap }
] as const
const requested = () => new URLSearchParams(window.location.hash.slice(1))
const initialView = (): AppView => {
  const view = requested().get('view')
  if (['accounts', 'integrations', 'devices', 'settings'].includes(view ?? '')) return 'settings'
  return view === 'notes' || view === 'automations' ? view : 'projects'
}
export function CodingOpusEditorApp(): React.JSX.Element {
  const [view, setView] = useState<AppView>(initialView)
  const [visited, setVisited] = useState(() => new Set<AppView>([initialView()]))
  const [returnView, setReturnView] = useState<AppView>('projects')
  const [settingsSection, setSettingsSection] = useState<SettingsSection>(() => {
    const section = requested().get('section')
    if (appSettingsSections.some(item => item.id === section)) return section as SettingsSection
    const legacy = requested().get('view')
    return legacy === 'accounts' || legacy === 'integrations' || legacy === 'devices' ? legacy : 'general'
  })
  const [librarySelection] = useState(() => requested().get('view') === 'notes' ? requested().get('item') : null)
  const [startupReady, setStartupReady] = useState(false)
  const [showStartup, setShowStartup] = useState(true)
  const onLoadSettled = useCallback(() => setStartupReady(true), [])
  const onStartupComplete = useCallback(() => setShowStartup(false), [])
  useEffect(() => {
    void agentPost<{ theme: 'light' | 'dark' | 'system' }>('/api/app-preferences', {}, true)
      .then(data => applyAppTheme(data.theme)).catch(() => {})
  }, [])
  const quota = useAgentQuota(false)
  const [home, setHome] = useState(0)
  const navigate = (next: AppView) => {
    // The agents button leads to the start screen when the conversations are already open.
    if (next === 'projects' && view === 'projects') setHome((count) => count + 1)
    if (next === 'settings' && view !== 'settings') setReturnView(view)
    const params = requested(); params.set('view', next); params.delete('item')
    window.history.replaceState(null, '', `#${params}`)
    setVisited(previous => new Set([...previous, next])); setView(next)
  }
  const navigationButtons = () => primaryViews.map(({ view: target, name, icon: Icon }) => (
    <button key={target} type="button" aria-label={name} title={name}
      aria-current={view === target ? 'page' : undefined} onClick={() => navigate(target)}>
      <Icon size={18} aria-hidden="true"/><span>{name}</span>
    </button>
  ))
  const settingsButton = <button type="button" aria-label={t('Configurações', 'Settings')} title={t('Configurações', 'Settings')}
    aria-current={view === 'settings' ? 'page' : undefined} onClick={() => { if (view !== 'settings') setSettingsSection('general'); navigate('settings') }}><Settings size={18} aria-hidden="true"/><span>{t('Configurações', 'Settings')}</span></button>
  return <div className="ca1-playbook-tokens editor-shell">
    <div className="editor-content opus-shell" inert={showStartup} data-coding-opus-ready={showStartup ? undefined : ''}>
      <nav className="opus-rail" aria-label={t('Áreas do Opus Agent', 'Opus Agent areas')}>
        <button type="button" className="opus-mark" aria-label={t('Opus Agent · Início', 'Opus Agent · Home')} title="Opus Agent" onClick={() => navigate('projects')}>
          <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M3,5 L10,12 L3,19 M12,19 L20,19 M14,8 L19,5 M14,8 L19,11 M13.2,8 A.9,.9 0 1 0 15,8 A.9,.9 0 1 0 13.2,8 M18.6,4.6 A.9,.9 0 1 0 20.4,4.6 A.9,.9 0 1 0 18.6,4.6 M18.6,11.4 A.9,.9 0 1 0 20.4,11.4 A.9,.9 0 1 0 18.6,11.4"/></svg>
        </button>
        <div className="opus-rail-areas">{navigationButtons()}</div>
        <QuotaRings quota={quota} onOpen={() => { setSettingsSection('accounts'); navigate('settings') }}/>
        {settingsButton}
      </nav>
      <div className="opus-surface">
        {visited.has('projects') && <div className="opus-route" data-view="projects" hidden={view !== 'projects'}><AgentWorkspacePage call={localWorkspace} quota={quota} home={home} onLoadSettled={onLoadSettled}/></div>}
        {visited.has('notes') && <div className="opus-route" data-view="notes" hidden={view !== 'notes'}><KnowledgePage initialSelection={librarySelection} onLoadSettled={onLoadSettled}/></div>}
        {visited.has('automations') && <div className="opus-route" data-view="automations" hidden={view !== 'automations'}><AutomationsPage onLoadSettled={onLoadSettled}/></div>}
        {view === 'settings' && <div className="opus-route" data-view="settings"><AppSettingsPage key={settingsSection} initialSection={settingsSection} onClose={() => navigate(returnView)} onLoadSettled={onLoadSettled}/></div>}
      </div>
    </div>
    {showStartup && <StartupSplash ready={startupReady} onComplete={onStartupComplete}/>}
  </div>
}
