import { useCallback, useEffect, useState } from 'react'
import { ExternalLink } from 'lucide-react'
import { changeRtk, readRtk, type Context7Client, type RtkStatus } from './skill-server-api'
import { localize as t } from './knowledge-model'
import styles from './Knowledge.module.css'

const clients = [
  { id: 'codex', name: 'Codex' },
  { id: 'claude', name: 'Claude Code' }
] as const

function binaryLabel(state: RtkStatus['state']) {
  switch (state) {
    case 'missing':
      return t('RTK não está instalado.', 'RTK is not installed.')
    case 'other-rtk':
      return t(
        'O comando rtk encontrado é de outro projeto com o mesmo nome.',
        'The rtk command found belongs to another project with the same name.'
      )
    case 'check-error':
      return t('Não foi possível verificar o RTK.', 'Could not check RTK.')
    case 'installed':
      return ''
  }
}

const tokens = (bytes: number) => Math.round(bytes).toLocaleString()

export function RtkPanel({ refresh }: { refresh: number }) {
  const [status, setStatus] = useState<RtkStatus | null>(null)
  const [pending, setPending] = useState<Context7Client | 'load' | null>('load')
  const [error, setError] = useState('')
  const load = useCallback(
    async (change?: { client: Context7Client; action: 'enable' | 'disable' }, signal?: AbortSignal) => {
      setPending(change?.client ?? 'load')
      setError('')
      try {
        const result = change ? await changeRtk(change.client, change.action) : await readRtk(signal)
        if (!result.ok) throw new Error(result.error)
        if (!signal?.aborted) setStatus(result)
      } catch {
        if (!signal?.aborted) {
          setError(
            change
              ? t(
                  'O RTK não concluiu a alteração. Atualize o status ou rode o comando no terminal.',
                  'RTK did not finish the change. Refresh the status or run the command in a terminal.'
                )
              : t('Não foi possível verificar o RTK.', 'Could not check RTK.')
          )
        }
      } finally {
        if (!signal?.aborted) setPending(null)
      }
    },
    []
  )

  useEffect(() => {
    const request = new AbortController()
    void load(undefined, request.signal)
    return () => request.abort()
  }, [load, refresh])

  return (
    <section className={styles.integrationSection} aria-labelledby="rtk-title">
      <h2 id="rtk-title">RTK</h2>
      <p className={styles.muted}>
        {t(
          'Resume a saída de Git, testes, builds e buscas antes de a IA ler. Falhas e saídas completas continuam disponíveis com rtk bypass.',
          'Condenses Git, test, build and search output before the AI reads it. Failures and full output stay available with rtk bypass.'
        )}
      </p>
      {error ? <p role="alert">{error}</p> : null}
      {status && status.state !== 'installed' ? (
        <div className={styles.integrationClient}>
          <div>
            <p className={styles.muted}>{binaryLabel(status.state)}</p>
            <p className={styles.muted}>
              {t('Para instalar, rode no terminal:', 'To install, run in a terminal:')}{' '}
              <code>{status.install}</code>
            </p>
          </div>
        </div>
      ) : null}
      {status?.state === 'installed' ? (
        <>
          {status.version ? <p className={styles.muted}>{status.version}</p> : null}
          <ul className={styles.integrationClients}>
            {clients.map(({ id, name }) => {
              const configured = status.clients[id] === 'configured'
              return (
                <li key={id} className={styles.integrationClient}>
                  <div>
                    <h3>{name}</h3>
                    <p
                      aria-live="polite"
                      className={configured ? styles.integrationConfigured : styles.muted}
                    >
                      {pending === id
                        ? t('Aplicando…', 'Applying…')
                        : configured
                          ? t('Ativo', 'Active')
                          : t('Desativado', 'Off')}
                    </p>
                  </div>
                  <button
                    type="button"
                    className={styles.button}
                    disabled={pending !== null}
                    aria-label={(configured ? t('Desativar no ', 'Turn off in ') : t('Ativar no ', 'Turn on in ')) + name}
                    onClick={() => void load({ client: id, action: configured ? 'disable' : 'enable' })}
                  >
                    {configured ? t('Desativar', 'Turn off') : t('Ativar', 'Turn on')}
                  </button>
                </li>
              )
            })}
          </ul>
          <p className={styles.muted}>
            {status.savings && status.savings.total_commands > 0
              ? t(
                  `Economia medida: ${tokens(status.savings.total_saved)} tokens estimados em ${status.savings.total_commands} comandos (média de ${status.savings.avg_savings_pct.toFixed(0)}%).`,
                  `Measured savings: about ${tokens(status.savings.total_saved)} tokens over ${status.savings.total_commands} commands (${status.savings.avg_savings_pct.toFixed(0)}% on average).`
                )
              : t(
                  'Sem economia medida ainda. Depois de ativar, abra uma nova sessão e use o cliente normalmente.',
                  'No savings measured yet. After turning it on, open a new session and use the client as usual.'
                )}
          </p>
          <p className={styles.muted}>
            {t(
              'A ativação vale para todas as sessões do cliente. O Codex pode pedir para confiar no hook novo em /hooks.',
              'Turning it on applies to every session of the client. Codex may ask you to trust the new hook in /hooks.'
            )}
          </p>
        </>
      ) : null}
      <a href="https://github.com/rtk-ai/rtk#installation" target="_blank" rel="noreferrer">
        {t('Guia do RTK', 'RTK guide')} <ExternalLink size={13} aria-hidden="true" />
      </a>
    </section>
  )
}
