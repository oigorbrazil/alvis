import {
  ArrowLeft,
  BookOpen,
  ChevronRight,
  FileText,
  Folder,
  FolderOpen,
  MessagesSquare,
  Plus,
  RefreshCw,
  Search
} from 'lucide-react'
import { useEffect, useRef, useState } from 'react'
import { ConversationReading, NoteReading } from './KnowledgeDetails'
import { KnowledgePager } from './KnowledgePager'
import { MemoryResume } from './MemoryResume'
import { NoteForm } from './NoteForm'
import {
  agentLabel,
  formatDate,
  localize as t,
  type LibraryDetail,
  type LibraryEntry,
  type LibraryGroup,
  type LibraryIndex,
  type LibraryKind
} from './knowledge-model'
import { libraryCall } from './skill-server-api'
import { useKnowledgeRevision } from './use-knowledge-revision'
import styles from './Knowledge.module.css'

export function KnowledgePage({
  kind,
  initialSelection = null,
  initialCreate = false,
  onNavigate,
  onLoadSettled
}: {
  kind: LibraryKind
  initialSelection?: string | null
  initialCreate?: boolean
  onNavigate: (kind: LibraryKind, item: string) => void
  onLoadSettled?: () => void
}) {
  const notes = kind === 'notes'
  const title = notes ? 'Second Brain' : t('Memória', 'Memory')
  const Icon = notes ? BookOpen : MessagesSquare
  const [catalog, setCatalog] = useState<(LibraryIndex & { requestKey: string; group: string }) | null>(null)
  const [group, setGroup] = useState('')
  const [provider, setProvider] = useState('')
  const [draft, setDraft] = useState('')
  const [query, setQuery] = useState('')
  const [page, setPage] = useState(0)
  const [revision, setRevision] = useKnowledgeRevision(kind)
  const [selected, setSelected] = useState(initialSelection)
  const [continuing, setContinuing] = useState(false)
  const [detail, setDetail] = useState<LibraryDetail | null>(null)
  const [creating, setCreating] = useState(initialCreate)
  const [busy, setBusy] = useState(true)
  const [error, setError] = useState('')
  const [detailError, setDetailError] = useState('')
  const listHeading = useRef<HTMLHeadingElement>(null)
  const focusListHeading = useRef(false)
  const directory = !notes && !group && !query
  const requestKey = JSON.stringify([group, provider, query, page])

  useEffect(() => {
    const controller = new AbortController()
    void libraryCall<LibraryIndex>(
      { kind, action: 'list', group, query, page, provider, projectsOnly: directory }, controller.signal
    )
      .then((payload) => {
        if (!controller.signal.aborted) {
          setCatalog({ ...payload, requestKey, group })
          setError('')
        }
      })
      .catch((failure: unknown) => {
        if (!controller.signal.aborted) {
          setError(String(failure))
        }
      })
      .finally(() => {
        if (!controller.signal.aborted) {
          setBusy(false)
          onLoadSettled?.()
        }
      })
    return () => controller.abort()
  }, [kind, group, provider, directory, query, page, requestKey, revision, onLoadSettled])

  useEffect(() => {
    if (focusListHeading.current) {
      focusListHeading.current = false
      listHeading.current?.focus()
    }
  }, [group, directory])

  useEffect(() => {
    if (!selected) {
      return
    }
    const controller = new AbortController()
    void libraryCall<LibraryDetail>({ kind, action: 'read', id: selected }, controller.signal)
      .then((payload) => {
        if (!controller.signal.aborted) {
          setDetail(payload)
          setDetailError('')
        }
      })
      .catch((failure: unknown) => {
        if (!controller.signal.aborted) {
          setDetailError(String(failure))
        }
      })
    return () => controller.abort()
  }, [kind, selected, revision])

  const refresh = () => {
    setBusy(true)
    setRevision((current) => current + 1)
  }
  const [switching, setSwitching] = useState(false)
  const [switchNote, setSwitchNote] = useState('')
  const memoryOn = Boolean(catalog?.enabled)
  const switchMemory = async () => {
    setSwitching(true)
    setSwitchNote('')
    try {
      await libraryCall({ kind: 'memory', action: 'switch', enabled: !memoryOn })
      setError('')
      setSwitchNote(
        memoryOn
          ? t(
              'Memória desligada: os novos chats não são mais registrados. O histórico continua aqui.',
              'Memory off: new chats are no longer recorded. The history stays here.'
            )
          : t(
              'Memória ligada: os novos chats do Claude Code e do Codex passam a ser registrados. No Codex, aprove os novos hooks em /hooks.',
              'Memory on: new Claude Code and Codex chats are recorded from now on. In Codex, approve the new hooks in /hooks.'
            )
      )
      refresh()
    } catch (failure) {
      setError(String(failure))
    } finally {
      setSwitching(false)
    }
  }
  const clearDetail = () => {
    setSelected(null)
    setDetail(null)
    setDetailError('')
    setCreating(false)
    setContinuing(false)
  }
  const openDetail = (id: string, continueNow = false) => {
    if (selected !== id || creating) {
      clearDetail()
      setSelected(id)
    }
    setContinuing(continueNow)
    if (continueNow && selected === id) setRevision((current) => current + 1)
  }
  const selectGroup = (id: string) => {
    if (id !== group || page || (!notes && query)) {
      if (!notes) {
        focusListHeading.current = true
        setProvider('')
        setDraft('')
        setQuery('')
      }
      setBusy(true)
      setGroup(id)
      setPage(0)
      clearDetail()
    }
  }
  const selectProvider = (id: string) => {
    if (id === provider) return
    setProvider(id)
    setPage(0)
    setBusy(true)
    clearDetail()
  }
  const search = (value: string) => {
    const next = value.trim()
    if (next !== query || page) {
      setBusy(true)
      setQuery(next)
      setPage(0)
      clearDetail()
    }
  }
  const reveal = () => {
    void libraryCall({ kind, action: 'reveal' }).catch((failure: unknown) =>
      setError(String(failure))
    )
  }

  const available = Boolean(catalog?.exists && catalog.enabled)
  const pages = catalog ? Math.ceil(catalog.total / catalog.pageSize) : 0
  const groups = catalog?.groups ?? []
  const activeProjects = directory ? groups.filter((project) => project.active) : []
  const otherProjects = activeProjects.length ? groups.filter((project) => !project.active) : []
  const showNoteForm = creating && available && groups.length > 0
  const currentGroup = groups.find((section) => section.id === group)
  const allNotesLabel = t('Todas as notas', 'All notes')
  const projectsLabel = t('Projetos', 'Projects')
  const noProjectLabel = t('Sem projeto', 'No project')
  const conversationLabel = group === '@general'
    ? noProjectLabel
    : currentGroup?.label ?? (group ? t('Conversas', 'Conversations') : t('Resultados da busca', 'Search results'))
  const hasDetail = Boolean(selected || showNoteForm)
  const results = catalog?.requestKey === requestKey ? catalog : null
  const providers = !notes && group && catalog?.group === group ? catalog.providers ?? [] : []
  const resume = !notes && available && group && !query && page === 0
    ? results?.entries[0]
    : undefined

  const entryButton = (entry: LibraryEntry) => (
    <button
      type="button"
      aria-current={selected === entry.id ? 'true' : undefined}
      onClick={() => openDetail(entry.id)}
    >
      {notes ? <FileText size={16} /> : <MessagesSquare size={16} />}
      <span>
        <strong title={notes ? undefined : entry.title}>{entry.title}</strong>
        <small>
          {[
            entry.agent ? agentLabel(entry.agent) : entry.type,
            notes ? groups.find((section) => section.id === entry.group)?.label : entry.group,
            formatDate(entry.updated)
          ].filter(Boolean).join(' · ')}
        </small>
      </span>
    </button>
  )

  const projectList = (projects: LibraryGroup[]) => (
    <ul className={`${styles.list} ${styles.projectList}`}>
      {projects.map((project) => (
        <li key={project.id}>
          <button type="button" title={project.path || undefined} onClick={() => selectGroup(project.id)}>
            <Folder size={16} aria-hidden="true" />
            <span>
              <strong>{project.id === '@general' ? noProjectLabel : project.label}</strong>
              <small>
                {project.count === 1 ? t('1 conversa', '1 conversation') : t(`${project.count} conversas`, `${project.count} conversations`)}
                {project.updated ? ` · ${formatDate(project.updated)}` : ''}
              </small>
            </span>
            <ChevronRight size={15} aria-hidden="true" />
          </button>
        </li>
      ))}
    </ul>
  )

  return (
    <main className={styles.library} data-detail={hasDetail} data-memory={!notes} data-directory={directory}>
      <header className={styles.header}>
        <div className={styles.identity}>
          <Icon size={19} aria-hidden="true" />
          <div>
            <h1>{title}</h1>
            {catalog ? (
              <div className={styles.path} title={catalog.path}>
                {catalog.path}
              </div>
            ) : null}
          </div>
        </div>
        <div className={styles.actions}>
          {!notes && catalog?.exists ? (
            <label
              className={styles.memorySwitch}
              title={t(
                'Registra os pedidos e respostas dos chats no Second Brain',
                'Records chat requests and answers in the Second Brain'
              )}
            >
              <span className={styles.automationSwitch}>
                <input
                  type="checkbox"
                  role="switch"
                  checked={memoryOn}
                  disabled={switching || busy}
                  onChange={() => void switchMemory()}
                />
                <span aria-hidden="true" />
              </span>
              {memoryOn ? t('Memória ligada', 'Memory on') : t('Memória desligada', 'Memory off')}
            </label>
          ) : null}
          {available ? (
            <button className={styles.button} type="button" onClick={reveal}>
              <FolderOpen size={15} /> {t('Abrir pasta', 'Open folder')}
            </button>
          ) : null}
          <button className={styles.button} type="button" onClick={refresh} disabled={busy}>
            <RefreshCw size={15} /> {t('Atualizar', 'Refresh')}
          </button>
          {notes && available && groups.length > 0 ? (
            <button
              className={styles.primary}
              type="button"
              onClick={() => {
                clearDetail()
                setCreating(true)
              }}
            >
              <Plus size={15} /> {t('Nova nota', 'New note')}
            </button>
          ) : null}
        </div>
      </header>
      {error ? (
        <p className={styles.alert} role="alert">
          {error}
        </p>
      ) : null}
      {switchNote ? (
        <p className={styles.alert} role="status">
          {switchNote}
        </p>
      ) : null}
      {catalog && !available && !switchNote ? (
        <p className={styles.alert} role="status">
          {!catalog.exists
            ? t('Pasta Second Brain ausente.', 'Second Brain folder is missing.')
            : t(
                'A memória de chats está desligada. Ligue no interruptor acima para registrar as conversas.',
                'Chat memory is off. Turn it on with the switch above to record conversations.'
              )}
        </p>
      ) : null}
      {notes ? <div
        className={styles.sections}
        aria-label={t('Seções', 'Sections')}
      >
        <h2>{t('Seções', 'Sections')}</h2>
        <button type="button" aria-pressed={group === ''} onClick={() => selectGroup('')}>
          <Icon size={15} />
          <span>{allNotesLabel}</span>
          <small>{catalog?.count ?? 0}</small>
        </button>
        {groups.map((section) => (
          <button
            key={section.id}
            type="button"
            title={section.path ?? section.id}
            aria-pressed={group === section.id}
            onClick={() => selectGroup(section.id)}
          >
            <Folder size={15} />
            <span>{section.label}</span>
            <small>{section.count}</small>
          </button>
        ))}
      </div> : null}
      <section
        className={styles.entries}
        aria-label={notes ? t('Notas', 'Notes') : directory ? projectsLabel : t('Conversas', 'Conversations')}
        aria-busy={busy}
      >
        <div className={styles.listHead}>
          {!notes && !directory ? (
            <button className={styles.projectsBack} type="button" onClick={() => selectGroup('')}>
              <ArrowLeft size={14} aria-hidden="true" /> {projectsLabel}
            </button>
          ) : null}
          <h2 ref={listHeading} tabIndex={notes ? undefined : -1}>
            {notes ? currentGroup?.label ?? allNotesLabel : directory ? projectsLabel : conversationLabel}
          </h2>
          <form
            className={styles.search}
            onSubmit={(event) => {
              event.preventDefault()
              search(draft)
            }}
          >
            <input
              type="search"
              value={draft}
              maxLength={300}
              disabled={!available}
              placeholder={
                notes
                  ? t('Buscar título, tag ou alias', 'Search title, tag or alias')
                  : group
                    ? t('Buscar neste projeto', 'Search this project')
                    : t('Buscar chats em todos os projetos', 'Search chats across projects')
              }
              aria-label={
                notes
                  ? t('Buscar notas', 'Search notes')
                  : t('Buscar conversas', 'Search conversations')
              }
              onChange={(event) => {
                setDraft(event.target.value)
                if (!event.target.value) {
                  search('')
                }
              }}
            />
            <button
              type="submit"
              className={styles.iconButton}
              disabled={!available}
              aria-label={t('Buscar', 'Search')}
            >
              <Search size={15} />
            </button>
          </form>
          {providers.length ? (
            <div className={styles.providerFilters} role="group" aria-label={t('Provedores', 'Providers')}>
              {['', ...providers].map((id) => (
                <button
                  className={styles.button}
                  type="button"
                  key={id}
                  aria-pressed={provider === id}
                  onClick={() => selectProvider(id)}
                >
                  {id ? agentLabel(id) : t('Todos', 'All')}
                </button>
              ))}
            </div>
          ) : null}
        </div>
        {directory && available ? (
          <>
            {projectList(activeProjects.length ? activeProjects : groups)}
            {otherProjects.length ? (
              <details className={styles.otherProjects}>
                <summary>
                  <ChevronRight size={14} aria-hidden="true" />
                  {t('Outros projetos', 'Other projects')}
                  <span className={styles.muted}>{otherProjects.length}</span>
                </summary>
                {projectList(otherProjects)}
              </details>
            ) : null}
          </>
        ) : null}
        {resume ? (
          <MemoryResume key={resume.id} entry={resume} revision={revision} onOpen={openDetail} />
        ) : null}
        {busy && !results ? (
          <p className={styles.listStatus} role="status">
            {t('Carregando…', 'Loading…')}
          </p>
        ) : null}
        {available && !busy && (directory ? groups.length === 0 : results?.entries.length === 0) ? (
          <p className={styles.listStatus}>
            {query
              ? t('Nenhum resultado para esta busca.', 'Nothing matches this search.')
              : notes
                ? t('Nenhuma nota nesta seção.', 'No notes in this section.')
                : t('Nenhuma conversa capturada.', 'No conversations captured.')}
          </p>
        ) : null}
        <ul className={styles.list}>
          {results?.entries.map((entry) => (
            <li key={entry.threadId ?? entry.id}>
              {entryButton(entry)}
              {entry.related?.length ? (
                <details className={styles.memoryThread}>
                  <summary>
                    <ChevronRight size={14} aria-hidden="true" />
                    {t(`${entry.related.length + 1} sessões vinculadas`, `${entry.related.length + 1} linked chats`)}
                  </summary>
                  <ul className={styles.relatedChats}>
                    {entry.related.map((related) => <li key={related.id}>{entryButton(related)}</li>)}
                  </ul>
                </details>
              ) : null}
              {entry.links?.length ? (
                <div className={styles.providerLinks}>
                  {entry.links.map((link) => (
                    <button key={`${link.direction}:${link.id}`} type="button" title={link.title} onClick={() => openDetail(link.id)}>
                      {link.direction === 'next'
                        ? t(`Continuado no ${agentLabel(link.agent)}`, `Continued in ${agentLabel(link.agent)}`)
                        : t(`Veio do ${agentLabel(link.agent)}`, `From ${agentLabel(link.agent)}`)}
                      <ChevronRight size={13} aria-hidden="true" />
                    </button>
                  ))}
                </div>
              ) : null}
            </li>
          ))}
        </ul>
        {!directory ? <KnowledgePager
          page={page}
          pages={pages}
          busy={busy}
          onPage={(next) => {
            setBusy(true)
            setPage(next)
          }}
        /> : null}
      </section>
      <article className={styles.detail}>
        {hasDetail ? (
          <button className={styles.back} type="button" onClick={clearDetail}>
            <ArrowLeft size={15} />{' '}
            {notes
              ? t('Voltar às notas', 'Back to notes')
              : t('Voltar às conversas', 'Back to conversations')}
          </button>
        ) : null}
        {showNoteForm ? (
          <NoteForm
            groups={groups}
            initialGroup={group}
            onCancel={clearDetail}
            onSaved={(note, section) => {
              setCreating(false)
              setGroup(section)
              setQuery('')
              setDraft('')
              setPage(0)
              setSelected(note.id)
              setDetail(null)
              refresh()
            }}
          />
        ) : null}
        {detailError ? (
          <p className={styles.error} role="alert">
            {detailError}
          </p>
        ) : null}
        {detail ? (
          'messages' in detail ? (
            <ConversationReading
              key={detail.id}
              conversation={detail}
              continuing={continuing}
              onContinueChange={(open) => {
                setContinuing(open)
                if (open) setRevision((current) => current + 1)
              }}
              onOpen={openDetail}
              onSaved={(next) => {
                setDetail((current) => (current?.id === next.id ? next : current))
                refresh()
              }}
              onOpenNote={(id) => onNavigate('notes', id)}
              onDeleted={() => {
                clearDetail()
                setPage(0)
                refresh()
              }}
            />
          ) : (
            <NoteReading note={detail} onOpenSource={(id) => onNavigate('memory', id)} />
          )
        ) : null}
        {selected && !detail && !detailError ? (
          <p className={styles.muted} role="status">
            {t('Carregando…', 'Loading…')}
          </p>
        ) : null}
        {!hasDetail && available ? (
          <div className={styles.placeholder}>
            <Icon size={23} />
            <p>
              {notes
                ? t('Selecione uma nota para ler.', 'Select a note to read it.')
                : t('Selecione uma conversa para ler.', 'Select a conversation to read it.')}
            </p>
          </div>
        ) : null}
      </article>
    </main>
  )
}
