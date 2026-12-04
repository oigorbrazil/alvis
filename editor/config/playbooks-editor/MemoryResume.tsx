import { ArrowUpRight, Clock3 } from 'lucide-react'
import { useEffect, useState } from 'react'
import { agentLabel, formatDate, localize as t, type ConversationDetail, type LibraryEntry } from './knowledge-model'
import { libraryCall } from './skill-server-api'
import styles from './Knowledge.module.css'

function excerpt(text: string): string {
  const line = text.replace(/\s+/g, ' ').trim()
  return line.length > 144 ? `${line.slice(0, 143).trimEnd()}…` : line
}

export function MemoryResume({ entry, revision, onOpen }: {
  entry: LibraryEntry
  revision: number
  onOpen: (id: string, continueNow: boolean) => void
}) {
  const [conversation, setConversation] = useState<ConversationDetail | null>(null)
  const [error, setError] = useState(false)
  useEffect(() => {
    const controller = new AbortController()
    void libraryCall<ConversationDetail>({ kind: 'memory', action: 'read', id: entry.id }, controller.signal)
      .then((value) => {
        if (!controller.signal.aborted) {
          setConversation(value)
          setError(false)
        }
      })
      .catch(() => {
        if (!controller.signal.aborted) setError(true)
      })
    return () => controller.abort()
  }, [entry.id, revision])

  const objective = conversation?.checkpoint?.details.objective?.trim()
  const progress = conversation?.summary.trim()
  const messages = conversation?.messages ?? []
  const lastUser = messages.findLast((message) => message.role === 'user' && message.content.trim())
  const lastReply = messages.findLast((message) => message.role === 'assistant' && message.content.trim())
  const missing = t('Ainda não registrado.', 'Not recorded yet.')

  return (
    <section className={styles.memoryResume} aria-label={t('Retomar trabalho', 'Resume work')}>
      <h3>{t('Retomar trabalho', 'Resume work')}</h3>
      <strong className={styles.resumeTitle}>{entry.title}</strong>
      <small className={styles.detailMeta}>
        {entry.agent ? `${agentLabel(entry.agent)} · ` : ''}{formatDate(entry.updated)}
      </small>
      {error ? (
        <p className={styles.muted} role="status">{t('Resumo indisponível.', 'Summary unavailable.')}</p>
      ) : conversation ? (
        <dl>
          <dt>{objective || !lastUser ? t('Objetivo', 'Goal') : t('Último pedido', 'Last request')}</dt>
          <dd>{excerpt(objective || lastUser?.content || missing)}</dd>
          <dt>{progress || !lastReply ? t('Onde parou', 'Where you left off') : t('Última resposta', 'Last response')}</dt>
          <dd>{excerpt(progress || lastReply?.content || missing)}</dd>
          <dt>{t('Próximo passo', 'Next step')}</dt>
          <dd>{excerpt(conversation.next_step.trim() || missing)}</dd>
        </dl>
      ) : (
        <p className={styles.muted} role="status">{t('Carregando resumo…', 'Loading summary…')}</p>
      )}
      {!error && conversation?.checkpointStale ? (
        <p className={styles.resumeNotice}>
          <Clock3 size={14} aria-hidden="true" /> {t('Há mensagens mais recentes.', 'There are newer messages.')}
        </p>
      ) : null}
      <div className={styles.actions}>
        <button className={styles.primary} type="button" onClick={() => onOpen(entry.id, true)}>
          <ArrowUpRight size={15} aria-hidden="true" /> {t('Continuar em', 'Continue in')}
        </button>
        <button className={styles.button} type="button" onClick={() => onOpen(entry.id, false)}>
          {t('Abrir conversa', 'Open conversation')}
        </button>
      </div>
    </section>
  )
}
