import { useCallback, useState } from 'react'
import { BookOpen, MessagesSquare, Plug, UserRound, Zap } from 'lucide-react'
import { AccountsPage } from './AccountsPage'
import { IntegrationsPage } from './IntegrationsPage'
import { KnowledgePage } from './KnowledgePage'
import { AutomationsPage } from './AutomationsPage'
import { StartupSplash } from './StartupSplash'
import { localize as t } from './knowledge-model'
import { useUpdateCheck } from './UpdateCheck'
import styles from './Knowledge.module.css'

const APP_VIEWS = [
  { view: 'notes', name: 'Second Brain', icon: BookOpen },
  { view: 'memory', name: t('Memória', 'Memory'), icon: MessagesSquare },
  { view: 'automations', name: t('Automações', 'Automations'), icon: Zap },
  { view: 'accounts', name: t('Contas', 'Accounts'), icon: UserRound },
  { view: 'integrations', name: t('Integrações', 'Integrations'), icon: Plug }
] as const

export function CodingOpusEditorApp(): React.JSX.Element {
  const [view, setView] = useState(() => {
    const requested = new URLSearchParams(window.location.hash.slice(1)).get('view')
    return APP_VIEWS.find((item) => item.view === requested)?.view ?? 'memory'
  })
  const [librarySelection, setLibrarySelection] = useState(() =>
    new URLSearchParams(window.location.hash.slice(1)).get('item')
  )
  const [startupReady, setStartupReady] = useState(false)
  const [showStartup, setShowStartup] = useState(true)
  const onLoadSettled = useCallback(() => setStartupReady(true), [])
  const onStartupComplete = useCallback(() => setShowStartup(false), [])
  const updates = useUpdateCheck()

  const navigate = (next: typeof view, item: string | null = null) => {
    const params = new URLSearchParams(window.location.hash.slice(1))
    params.set('view', next)
    if (item) {
      params.set('item', item)
    } else {
      params.delete('item')
    }
    window.history.replaceState(null, '', `#${params}`)
    setLibrarySelection(item)
    setView(next)
  }

  return (
    <div className="ca1-playbook-tokens editor-shell">
      <div className="editor-content" inert={showStartup} data-coding-opus-ready={showStartup ? undefined : ""}>
        <nav
          className={styles.navigation}
          aria-label={t('Áreas da Coding Opus', 'Coding Opus areas')}
        >
          {APP_VIEWS.map(({ view: target, name, icon: Icon }) => (
            <button
              key={target}
              type="button"
              aria-current={view === target ? 'page' : undefined}
              onClick={() => navigate(target)}
            >
              <Icon size={15} /> {name}
            </button>
          ))}
          {updates.button}
        </nav>
        {updates.notice}
        {view === 'accounts' ? <AccountsPage onLoadSettled={onLoadSettled} /> : null}
        {view === 'integrations' ? <IntegrationsPage onLoadSettled={onLoadSettled} /> : null}
        {view === 'automations' ? <AutomationsPage onLoadSettled={onLoadSettled} /> : null}
        {view === 'notes' || view === 'memory' ? (
          <KnowledgePage
            key={view}
            kind={view}
            initialSelection={librarySelection}
            onNavigate={navigate}
            onLoadSettled={onLoadSettled}
          />
        ) : null}
      </div>
      {showStartup ? <StartupSplash ready={startupReady} onComplete={onStartupComplete} /> : null}
    </div>
  )
}
