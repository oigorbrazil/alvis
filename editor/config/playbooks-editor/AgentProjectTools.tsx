import { useState } from 'react'
import { ArrowRightLeft, Check, ChevronDown, FolderOpen, Pencil, Pin, Plus } from 'lucide-react'
import { agentPost, type AgentCall, type AgentFolder, type AgentChat, type Checkpoint, type WorkspaceProfile } from './AgentWorkspacePage'
import { OpusMenu } from './OpusMenu'

export function WorkspaceSwitcher({ profiles, current, onSwitch, onSave }: {
  profiles: WorkspaceProfile[]; current: WorkspaceProfile; onSwitch: (id: string) => void
  onSave?: (name: string, rename: boolean) => Promise<void>
}) {
  const [form, setForm] = useState<'new' | 'rename' | ''>('')
  const [error, setError] = useState('')
  const [saving, setSaving] = useState(false)

  return <div className="agent-profile-picker">
    {profiles.length < 2 && !onSave ? <strong className="agent-profile-name">{current.name}</strong> :
    <OpusMenu label={`Perfil ${current.name}. Gerenciar perfis`} trigger={<><strong>{current.name}</strong><ChevronDown size={14} aria-hidden="true"/></>}>
      <nav aria-label="Trocar perfil">
        {profiles.map((profile) => <button type="button" key={profile.id} aria-label={profile.name}
          aria-current={profile.id === current.id ? 'true' : undefined}
          onClick={() => { setForm(''); onSwitch(profile.id) }}>
          <span>{profile.name}</span>{profile.id === current.id && <Check size={15} aria-hidden="true"/>}
        </button>)}
      </nav>
      {onSave && <><div className="opus-menu-separator"/>
        <button type="button" onClick={() => { setError(''); setForm('new') }}><Plus size={15}/> Novo perfil</button>
        <button type="button" onClick={() => { setError(''); setForm('rename') }}><Pencil size={15}/> Renomear perfil</button>
      </>}
    </OpusMenu>}
    {form && onSave && <form key={form} className="agent-form agent-profile-form" onSubmit={(event) => {
      event.preventDefault()
      const name = String(new FormData(event.currentTarget).get('name') ?? '').trim()
      if (!name) return
      setSaving(true)
      setError('')
      void onSave(name, form === 'rename').then(() => setForm(''))
        .catch((reason: Error) => setError(reason.message)).finally(() => setSaving(false))
    }}>
      <label>{form === 'new' ? 'Nome do novo perfil' : 'Nome do perfil'}
        <input autoFocus name="name" maxLength={64} required defaultValue={form === 'rename' ? current.name : ''}/>
      </label>
      <div className="agent-actions">
        <button className="agent-primary" type="submit" disabled={saving}>{form === 'new' ? 'Criar perfil' : 'Salvar nome'}</button>
        <button type="button" disabled={saving} onClick={() => setForm('')}>Cancelar</button>
      </div>
      {error && <p className="agent-error" role="alert">{error}</p>}
    </form>}
  </div>
}

export function MoveProject({ current, profiles, pending, onMove }: {
  current: string; profiles: WorkspaceProfile[]; pending: boolean; onMove: (id: string) => void
}) {
  const [target, setTarget] = useState('')
  return <form className="agent-form agent-move-project" onSubmit={(event) => {
    event.preventDefault()
    if (target) onMove(target)
  }}>
    <label>Mover projeto para outro perfil
      <select value={target} onChange={(event) => setTarget(event.target.value)}>
        <option value="">Selecione o perfil</option>
        {profiles.filter(({ id }) => id !== current).map(({ id, name }) => <option key={id} value={id}>{name}</option>)}
      </select>
    </label>
    <button type="submit" disabled={pending || !target}><ArrowRightLeft size={15}/> Mover projeto</button>
    <p className="agent-muted">Os bots e as conversas acompanham o projeto.</p>
  </form>
}

const checkpointLabels: Record<string, string> = {
  objective: 'Objetivo', decisions: 'Decisões', files: 'Arquivos', checks: 'Verificações', pending: 'Pendências'
}

export function CheckpointEditor({ initial, onSave }: { initial: Checkpoint; onSave: (value: Checkpoint) => void }) {
  const [draft, setDraft] = useState(initial)
  return <form className="agent-form agent-checkpoint" onSubmit={(event) => {
    event.preventDefault()
    onSave(Object.fromEntries(Object.keys(checkpointLabels)
      .filter((key) => (draft[key] ?? '') !== (initial[key] ?? ''))
      .map((key) => [key, draft[key] ?? ''])))
  }}>
    <h2>Checkpoint da conversa</h2>
    <div className="agent-field-grid">
      {Object.entries(checkpointLabels).map(([key, label]) =>
        <label key={key}>{label}<textarea rows={2} maxLength={3000} value={draft[key] ?? ''}
          onChange={(event) => setDraft({ ...draft, [key]: event.target.value })}/></label>)}
    </div>
    <button type="submit" className="agent-primary">Salvar checkpoint</button>
  </form>
}

export function FolderSettings({ folders, primary, project, call, refresh, execute }: {
  folders: AgentFolder[]; primary: string; project: string; call: AgentCall
  refresh: () => Promise<unknown>; execute: (action: () => Promise<void>) => void
}) {
  const [folderPath, setPath] = useState('')
  function change(body: Record<string, unknown>) {
    execute(async () => { await call({ project, ...body }); await refresh() })
  }
  return <section className="agent-form agent-folders">
    <h2>Pastas do projeto</h2>
    <ul>
      {folders.map((folder) => <li key={folder.id}>
        <div className="agent-folder-heading">
          <strong>{folder.label}</strong>
          {folder.id === primary ? <small>Principal</small> :
            <button type="button" className="agent-icon" aria-label={`Definir ${folder.label} como principal`}
              title="Definir como principal" onClick={() => change({ action: 'primary-folder', folder: folder.id })}><Pin size={14}/></button>}
        </div>
        <small title={folder.path}>{folder.path}</small>
        <label className="agent-check"><input type="checkbox" checked={!!folder.remote}
          onChange={(event) => change({ action: 'folder-sharing', folder: folder.id, remote: event.target.checked, write: false })}/>
          Acesso pelo celular</label>
        <label className="agent-check"><input type="checkbox" checked={!!folder.remote_write} disabled={!folder.remote}
          onChange={(event) => change({ action: 'folder-sharing', folder: folder.id, remote: true, write: event.target.checked })}/>
          Permitir edição</label>
      </li>)}
    </ul>
    <form className="agent-form" onSubmit={(event) => {
      event.preventDefault()
      const label = new FormData(event.currentTarget).get('label')
      execute(async () => {
        await call({ action: 'add-folder', project, path: folderPath, label })
        setPath('')
        await refresh()
      })
    }}>
      <label>Nome da pasta<input name="label" maxLength={80} placeholder="Ex. Backend"/></label>
      <label>Caminho<input value={folderPath} onChange={(event) => setPath(event.target.value)} required/></label>
      <div className="agent-actions">
        <button type="button" onClick={() => execute(async () => {
          const response = await agentPost<{ path: string | null }>('/api/pick-folder', {}, true)
          if (response.path) setPath(response.path)
        })}><FolderOpen size={15}/> Escolher</button>
        <button type="submit"><Plus size={15}/> Adicionar pasta</button>
      </div>
    </form>
  </section>
}

export function TaskBoard({ chats, onSelect }: { chats: AgentChat[]; onSelect: (id: string) => void }) {
  return <div className="agent-board">
    {Object.entries({ running: 'Em andamento', waiting: 'Aguardando você', completed: 'Concluídas' })
      .map(([state, title]) => <section key={state} data-state={state}>
        <h2>{title}</h2>
        {chats.filter((item) => item.state === state).map((chat) => <button className="agent-row"
          key={chat.id} onClick={() => onSelect(chat.id)}>
          <span>{chat.title}</span><small>{chat.folder_label}</small>
        </button>)}
        {!chats.some((chat) => chat.state === state) && <p className="agent-muted">Sem tarefas</p>}
      </section>)}
  </div>
}

