import { useEffect, useState } from 'react'
import { RefreshCw, UserRound } from 'lucide-react'
import {
  ACCOUNT_PROVIDERS,
  AccountsPanel
} from '../../src/renderer/src/components/settings/coding-opus/playbooks/AccountsPanel'
import { localize as t } from './knowledge-model'
import styles from './Knowledge.module.css'

export function AccountsPage({ onLoadSettled }: { onLoadSettled: () => void }) {
  const [state, setState] = useState<'idle' | 'loading' | 'error'>('idle')
  const [generation, setGeneration] = useState(0)
  useEffect(onLoadSettled, [onLoadSettled])

  async function refreshUsage() {
    setState('loading')
    try {
      const result = await window.api?.codingOpus?.readUsage()
      if (!result?.ok) {
        setState('error')
        return
      }
      setGeneration((value) => value + 1)
      setState('idle')
    } catch {
      setState('error')
    }
  }

  return (
    <section className={styles.accountsPage} aria-labelledby="accounts-title">
      <header className={styles.header}>
        <div className={styles.identity}>
          <UserRound size={19} aria-hidden="true" />
          <div>
            <h1 id="accounts-title">{t('Contas', 'Accounts')}</h1>
            <p>{t('Contas locais do Opus e leitura de cota', 'Local Opus accounts and usage')}</p>
          </div>
        </div>
        <button type="button" className={styles.button} disabled={state === 'loading'} onClick={refreshUsage}>
          <RefreshCw size={14} aria-hidden="true" />
          {state === 'loading' ? t('Atualizando…', 'Refreshing…') : t('Atualizar uso', 'Refresh usage')}
        </button>
      </header>
      {state === 'error' ? (
        <p role="alert" className={styles.alert}>
          {t('Não foi possível atualizar o uso.', 'Could not refresh usage.')}
        </p>
      ) : null}
      <div className={styles.accountPanels}>
        {ACCOUNT_PROVIDERS.map((provider) => (
          <article key={provider + generation}>
            <AccountsPanel provider={provider} />
          </article>
        ))}
      </div>
    </section>
  )
}
