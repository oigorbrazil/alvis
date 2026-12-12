import { ArrowLeft, BookOpen, FileText, Folder, FolderOpen, Plus, RefreshCw, Search } from 'lucide-react'
import { useEffect, useState } from 'react'
import { ChatMarkdown } from './ChatMessage'
import { KnowledgePager } from './KnowledgePager'
import { NoteForm } from './NoteForm'
import { formatDate, localize as t, type LibraryIndex, type NoteDetail } from './knowledge-model'
import { libraryCall } from './skill-server-api'
import styles from './Knowledge.module.css'

export function KnowledgePage({
  initialSelection = null,
  onLoadSettled
}: {
  initialSelection?: string | null
  onLoadSettled?: () => void
}) {
  const [catalog, setCatalog] = useState<(LibraryIndex & { requestKey: string }) | null>(null)
  const [group, setGroup] = useState('')
  const [draft, setDraft] = useState('')
  const [query, setQuery] = useState('')
  const [page, setPage] = useState(0)
  const [revision, setRevision] = useState(0)
  const [selected, setSelected] = useState(initialSelection)
  const [detail, setDetail] = useState<NoteDetail | null>(null)
  const [creating, setCreating] = useState(false)
  const [busy, setBusy] = useState(true)
  const [error, setError] = useState('')
  const [detailError, setDetailError] = useState('')
  const requestKey = JSON.stringify([group, query, page])

  useEffect(() => {
    const controller = new AbortController()
    void libraryCall<LibraryIndex>(
      { kind: 'notes', action: 'list', group, query, page }, controller.signal
    )
      .then((payload) => {
        if (!controller.signal.aborted) {
          setCatalog({ ...payload, requestKey })
          setError('')
        }
      })
      .catch((failure: unknown) => {
        if (!controller.signal.aborted) setError(String(failure))
      })
      .finally(() => {
        if (!controller.signal.aborted) {
          setBusy(false)
          onLoadSettled?.()
        }
      })
    return () => controller.abort()
  }, [group, query, page, requestKey, revision, onLoadSettled])

  useEffect(() => {
    if (!selected) return
    const controller = new AbortController()
    void libraryCall<NoteDetail>({ kind: 'notes', action: 'read', id: selected }, controller.signal)
      .then((payload) => {
        if (!controller.signal.aborted) {
          setDetail(payload)
          setDetailError('')
        }
      })
      .catch((failure: unknown) => {
        if (!controller.signal.aborted) setDetailError(String(failure))
      })
    return () => controller.abort()
  }, [selected, revision])

  function refresh() {
    setBusy(true)
    setRevision((current) => current + 1)
  }

  function clearDetail() {
    setSelected(null)
    setDetail(null)
    setDetailError('')
    setCreating(false)
  }

  function selectGroup(id: string) {
    if (id === group && page === 0) return
    setBusy(true)
    setGroup(id)
    setPage(0)
    clearDetail()
  }

  function search(value: string) {
    const next = value.trim()
    if (next === query && page === 0) return
    setBusy(true)
    setQuery(next)
    setPage(0)
    clearDetail()
  }

  function reveal() {
    void libraryCall({ kind: 'notes', action: 'reveal' }).catch((failure: unknown) => setError(String(failure)))
  }

  const available = Boolean(catalog?.exists && catalog.enabled)
  const pages = catalog ? Math.ceil(catalog.total / catalog.pageSize) : 0
  const groups = catalog?.groups ?? []
  const showNoteForm = creating && available && groups.length > 0
  const hasDetail = Boolean(selected || showNoteForm)
  const allNotesLabel = t('Todas as notas', 'All notes')
  const results = catalog?.requestKey === requestKey ? catalog : null

  return (
    <main className={`${styles.library} ${styles.notesWorkspace}`} data-detail={hasDetail}>
      <header className={styles.header}>
        <div className={styles.identity}>
          <BookOpen size={19} aria-hidden="true" />
          <div>
            <h1>Second Brain</h1>
            {catalog && <div className={styles.path} title={catalog.path}>{catalog.path}</div>}
          </div>
        </div>
        <div className={styles.actions}>
          {available && <button className={styles.button} type="button" onClick={reveal}
            aria-label={t('Abrir pasta', 'Open folder')} title={t('Abrir pasta', 'Open folder')}>
            <FolderOpen size={17} aria-hidden="true" />
          </button>}
          <button className={styles.button} type="button" onClick={refresh} disabled={busy}
            aria-label={t('Atualizar', 'Refresh')} title={t('Atualizar', 'Refresh')}>
            <RefreshCw size={16} aria-hidden="true" />
          </button>
          {available && groups.length > 0 && <button className={styles.primary} type="button"
            aria-label={t('Nova nota', 'New note')} title={t('Nova nota', 'New note')} onClick={() => {
            clearDetail()
            setCreating(true)
          }}>
            <Plus size={18} aria-hidden="true" />
          </button>}
        </div>
      </header>
      {error && <p className={styles.alert} role="alert">{error}</p>}
      {catalog && !available && <p className={styles.alert} role="status">
        {t('Pasta Second Brain ausente.', 'Second Brain folder is missing.')}
      </p>}
      <div className={styles.sections} aria-label={t('Seções', 'Sections')}>
        <h2>{t('Seções', 'Sections')}</h2>
        <button type="button" aria-pressed={group === ''} onClick={() => selectGroup('')}>
          <BookOpen size={15} />
          <span>{allNotesLabel}</span>
          <small>{catalog?.count ?? 0}</small>
        </button>
        {groups.map((section) => (
          <button key={section.id} type="button" title={section.path ?? section.id}
            aria-pressed={group === section.id} onClick={() => selectGroup(section.id)}>
            <Folder size={15} />
            <span>{section.label}</span>
            <small>{section.count}</small>
          </button>
        ))}
      </div>
      <section className={styles.entries} aria-label={t('Notas', 'Notes')} aria-busy={busy}>
        <div className={styles.listHead}>
          <h2>{groups.find((section) => section.id === group)?.label ?? allNotesLabel}</h2>
          <form className={styles.search} onSubmit={(event) => {
            event.preventDefault()
            search(draft)
          }}>
            <input type="search" value={draft} maxLength={300} disabled={!available}
              placeholder={t('Buscar título, tag ou alias', 'Search title, tag or alias')}
              aria-label={t('Buscar notas', 'Search notes')} onChange={(event) => {
                setDraft(event.target.value)
                if (!event.target.value) search('')
              }} />
            <button type="submit" className={styles.iconButton} disabled={!available} aria-label={t('Buscar', 'Search')}>
              <Search size={15} />
            </button>
          </form>
        </div>
        {busy && !results && <p className={styles.listStatus} role="status">{t('Carregando…', 'Loading…')}</p>}
        {available && !busy && results?.entries.length === 0 && <p className={styles.listStatus}>
          {query ? t('Nenhum resultado para esta busca.', 'Nothing matches this search.')
            : t('Nenhuma nota nesta seção.', 'No notes in this section.')}
        </p>}
        <ul className={styles.list}>
          {results?.entries.map((entry) => (
            <li key={entry.id}>
              <button type="button" aria-current={selected === entry.id ? 'true' : undefined} onClick={() => {
                if (selected === entry.id && !creating) return
                clearDetail()
                setSelected(entry.id)
              }}>
                <FileText size={16} />
                <span>
                  <strong>{entry.title}</strong>
                  <small>{[entry.type, groups.find((section) => section.id === entry.group)?.label, formatDate(entry.updated)]
                    .filter(Boolean).join(' · ')}</small>
                </span>
              </button>
            </li>
          ))}
        </ul>
        <KnowledgePager page={page} pages={pages} busy={busy} onPage={(next) => {
          setBusy(true)
          setPage(next)
        }} />
      </section>
      <article className={styles.detail}>
        {hasDetail && <button className={styles.back} type="button" onClick={clearDetail}>
          <ArrowLeft size={15} /> {t('Voltar às notas', 'Back to notes')}
        </button>}
        {showNoteForm && <NoteForm groups={groups} initialGroup={group} onCancel={clearDetail} onSaved={(note, section) => {
          setCreating(false)
          setGroup(section)
          setQuery('')
          setDraft('')
          setPage(0)
          setSelected(note.id)
          setDetail(null)
          refresh()
        }} />}
        {detailError && <p className={styles.error} role="alert">{detailError}</p>}
        {detail && <>
          <div className={styles.detailMeta}>{detail.id}</div>
          <h2>{detail.title}</h2>
          <ChatMarkdown text={detail.text} />
        </>}
        {selected && !detail && !detailError && <p className={styles.muted} role="status">{t('Carregando…', 'Loading…')}</p>}
        {!hasDetail && available && <div className={styles.placeholder}>
          <BookOpen size={23} />
          <p>{t('Selecione uma nota para ler.', 'Select a note to read it.')}</p>
        </div>}
      </article>
    </main>
  )
}
