import { useCallback, useEffect, useState } from 'react'
import { ExternalLink, Plug, RefreshCw } from 'lucide-react'
import {
  configureContext7,
  readContext7,
  type Context7Client,
  type Context7Status
} from './skill-server-api'
import { SkillsPanel } from './SkillsPanel'
import { RtkPanel } from './RtkPanel'
import { localize as t } from './knowledge-model'
import styles from './Knowledge.module.css'

const clients = [
  { id: 'codex', name: 'Codex' },
  { id: 'claude', name: 'Claude Code' }
] as const

function statusLabel(status: Context7Status) {
  switch (status) {
    case 'ready':
      return t('Disponível para configurar', 'Ready to set up')
    case 'configured':
      return t('Configurado', 'Configured')
    case 'existing-config':
      return t('Já existe um servidor chamado context7', 'A server named context7 already exists')
    case 'existing-disabled':
      return t('Desativado no cliente', 'Disabled in the client')
    case 'missing-client':
      return t('CLI não encontrado', 'CLI unavailable')
    case 'missing-runtime':
      return t('Requer Node.js e npm', 'Requires Node.js and npm')
    case 'check-error':
      return t('Não foi possível ler a configuração', 'Could not read settings')
  }
}

export function IntegrationsPage({ onLoadSettled }: { onLoadSettled: () => void }) {
  const [status, setStatus] = useState<Record<Context7Client, Context7Status> | null>(null)
  const [pending, setPending] = useState<Context7Client | 'refresh' | null>('refresh')
  const [error, setError] = useState('')
  const [refresh, setRefresh] = useState(0)
  const load = useCallback(
    async (client?: Context7Client, signal?: AbortSignal) => {
      setPending(client ?? 'refresh')
      setError('')
      try {
        const result = client ? await configureContext7(client) : await readContext7(signal)
        if (!result.ok) throw new Error(result.error)
        if (!signal?.aborted) setStatus(result.clients)
      } catch {
        if (!signal?.aborted) {
          setError(
            client
              ? t(
                  'Não foi possível configurar o Context7. Atualize o status ou consulte o guia.',
                  'Could not set up Context7. Refresh the status or check the guide.'
                )
              : t(
                  'Não foi possível verificar o Context7. Tente atualizar o status.',
                  'Could not check Context7. Try refreshing the status.'
                )
          )
        }
      } finally {
        if (!signal?.aborted) {
          setPending(null)
          onLoadSettled()
        }
      }
    },
    [onLoadSettled]
  )

  useEffect(() => {
    const request = new AbortController()
    void load(undefined, request.signal)
    return () => request.abort()
  }, [load])

  return (
    <section className={styles.integrationPage} aria-labelledby="integrations-title">
      <header className={styles.header}>
        <div className={styles.identity}>
          <Plug size={19} aria-hidden="true" />
          <h1 id="integrations-title">{t('Integrações', 'Integrations')}</h1>
        </div>
        <button
          type="button"
          className={styles.button}
          disabled={pending !== null}
          onClick={() => {
            setRefresh((value) => value + 1)
            void load()
          }}
        >
          <RefreshCw size={14} aria-hidden="true" />
          {pending === 'refresh' ? t('Verificando…', 'Checking…') : t('Atualizar status', 'Refresh status')}
        </button>
      </header>
      <div className={styles.integrationContent}>
        <SkillsPanel />
        <h2>Context7</h2>
        <p className={styles.muted}>
          {t(
            'Consulte a documentação da versão das bibliotecas que o projeto usa.',
            'Look up documentation for the library versions your project uses.'
          )}
        </p>
        {error ? <p role="alert">{error}</p> : null}
        {status ? (
          <ul className={styles.integrationClients}>
            {clients.map(({ id, name }) => (
              <li key={id} className={styles.integrationClient}>
                <div>
                  <h3>{name}</h3>
                  <p
                    aria-live="polite"
                    className={status[id] === 'configured' ? styles.integrationConfigured : styles.muted}
                  >
                    {pending === id ? t('Configurando…', 'Setting up…') : statusLabel(status[id])}
                  </p>
                </div>
                {status[id] === 'ready' ? (
                  <button
                    type="button"
                    className={styles.button}
                    disabled={pending !== null}
                    aria-label={t('Configurar no ', 'Set up in ') + name}
                    onClick={() => void load(id)}
                  >
                    {t('Configurar', 'Set up')}
                  </button>
                ) : null}
              </li>
            ))}
          </ul>
        ) : null}
        {status && Object.values(status).includes('configured') ? (
          <p className={styles.muted}>
            {t(
              'Depois de configurar, abra uma nova sessão no cliente para usar o Context7.',
              'After setup, open a new session in the client to use Context7.'
            )}
          </p>
        ) : null}
        <a href="https://github.com/upstash/context7#installation" target="_blank" rel="noreferrer">
          {t('Guia do Context7', 'Context7 guide')} <ExternalLink size={13} aria-hidden="true" />
        </a>
        <RtkPanel refresh={refresh} />
      </div>
    </section>
  )
}
