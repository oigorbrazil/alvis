import { useEffect, useState } from 'react'
import { localize as t } from './knowledge-model'
import { manageComponent, readComponents, type ComponentInstall, type OpusComponent } from './skill-server-api'
import styles from './Knowledge.module.css'

const titles = { 'alvis-memory': 'Alvis Memory', 'orchestration-opus': 'Orchestration Opus' }

function label(state: ComponentInstall) {
  switch (state) {
    case 'managed':
      return t('instalada', 'installed')
    case 'local':
      return t('cópia local', 'local copy')
    case 'existing':
      return t('pasta já ocupada', 'folder already in use')
    case 'missing':
      return t('disponível para instalar', 'available to install')
  }
}

export function SkillsPanel() {
  const [components, setComponents] = useState<OpusComponent[] | null>(null)
  const [busy, setBusy] = useState<OpusComponent['name'] | null>(null)
  const [error, setError] = useState('')
  const [changed, setChanged] = useState(false)

  useEffect(() => {
    const request = new AbortController()
    void readComponents(request.signal)
      .then((result) => {
        if (!result.ok) throw new Error(result.error)
        setComponents(result.components)
      })
      .catch(() => {
        if (!request.signal.aborted) setError(t('Não foi possível consultar as skills.', 'Could not load skills.'))
      })
    return () => request.abort()
  }, [])

  async function manage(name: OpusComponent['name'], action: 'install' | 'update') {
    setBusy(name)
    setError('')
    try {
      const result = await manageComponent(name, action)
      if (!result.ok) throw new Error(result.error)
      setComponents(result.components)
      setChanged(true)
    } catch (error) {
      setError(error instanceof Error ? error.message : t('A operação falhou.', 'Action failed.'))
    } finally {
      setBusy(null)
    }
  }

  return (
    <section className={styles.skillsPanel} aria-labelledby="skills-title">
      <h2 id="skills-title">Skills</h2>
      {error ? <p role="alert">{error}</p> : null}
      {components ? (
        <ul className={styles.integrationClients}>
          {components.map(({ name, codex, claude }) => (
            <li className={styles.integrationClient} key={name}>
              <div>
                <h3>{titles[name]}</h3>
                <p className={styles.muted}>Codex · {label(codex)}</p>
                <p className={styles.muted}>Claude Code · {label(claude)}</p>
              </div>
              <div className={styles.actions}>
                {codex === 'missing' || claude === 'missing' ? (
                  <button type="button" className={styles.button} disabled={busy !== null}
                    onClick={() => void manage(name, 'install')}>
                    {t('Instalar', 'Install')}
                  </button>
                ) : null}
                {codex === 'managed' || claude === 'managed' ? (
                  <button type="button" className={styles.button} disabled={busy !== null}
                    onClick={() => void manage(name, 'update')}>
                    {t('Atualizar', 'Update')}
                  </button>
                ) : null}
              </div>
            </li>
          ))}
        </ul>
      ) : null}
      <p role="status" className={styles.muted}>
        {busy
          ? t('Baixando a skill do GitHub…', 'Downloading the skill from GitHub…')
          : changed
            ? t('Concluído. Reabra o editor e inicie uma nova sessão no cliente para carregar a instalação.',
                'Done. Reopen the editor and start a new session in the client to load the new installation.')
            : null}
      </p>
    </section>
  )
}
