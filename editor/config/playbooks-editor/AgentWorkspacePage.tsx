import { AgentKnowledgePanel, ContextIndicator, QuestionCards, QueuePanel, type DeliveryQueue, type Question, type ContextUsage } from './AgentRuntimePanels'
import './agent-runtime.css'
import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState, type FormEvent, type KeyboardEvent, type ReactNode } from 'react'
import { ArrowLeft, ArrowUp, BookOpenText, Check, ChevronDown, ClipboardList, Download, Ellipsis, FileDiff, Folder, FolderOpen, ListTodo, PanelLeft, PanelRight, Plus, Search, Settings2, ShieldCheck, ShieldAlert, Square, SquarePen, X } from 'lucide-react'
import { assignFaces, faceOf, type AgentFace } from './agent-face'
import { CheckpointEditor, FolderSettings, MoveProject, TaskBoard, WorkspaceSwitcher } from './AgentProjectTools'
import { OpusMenu } from './OpusMenu'
import { AgentSettingsPanel, type AgentSettingsSection } from './AgentSettingsPanel'
import { AgentActionsMenu } from './AgentActionsMenu'
import { useAgentQuota, QuotaBadge, QuotaDetails, type AgentQuotaState } from './AgentQuota'
import { ChatMessage } from './ChatMessage'
import './agent.css'
import './agent-workbench.css'
import './chat-message.css'
import './agent-organization.css'

type Payload = Record<string, unknown>
export type AgentCall = <T>(body: Payload) => Promise<T>

export async function agentPost<T>(path: string, body: Payload, local = false): Promise<T> {
  const headers: Record<string, string> = { 'Content-Type': 'application/json' }
  if (local) headers['X-Coding-Opus-Token'] = new URLSearchParams(window.location.hash.slice(1)).get('token') ?? ''
  const response = await fetch(path, { method: 'POST', headers, body: JSON.stringify(body) })
  const data = await response.json() as T & { ok: boolean; error?: string }
  if (!response.ok || !data.ok) throw new Error(data.error || 'Não foi possível concluir a ação.')
  return data
}

export const localWorkspace: AgentCall = (body) => agentPost('/api/agent-workspace', body, true)

type Project = { id: string; name: string; path?: string; available: boolean; remote: boolean; primary_folder: string; personal?: boolean }
export type AgentFolder = { id: string; label: string; path?: string; available: boolean; remote: boolean; remote_write: boolean }
type Provider = 'codex' | 'claude'

const Faces = createContext<Map<string, AgentFace>>(new Map())
function AgentAvatar({ agent, size = 40 }: { agent: string; size?: number }) {
  const face = useContext(Faces).get(agent) ?? faceOf(agent)
  return <span className="agent-avatar" style={{ width: size, height: size, flexBasis: size, borderRadius: size * .3, background: face.tone }} aria-hidden="true">
    <svg viewBox="0 0 24 24"><path d={face.mark}/></svg>
  </span>
}
function submitOnEnter(event: KeyboardEvent<HTMLTextAreaElement>) {
  if (event.key !== 'Enter' || event.shiftKey || event.nativeEvent.isComposing) return
  event.preventDefault()
  if (!event.repeat) event.currentTarget.form?.requestSubmit()
}
const shortTime = (value: string) => {
  const date = new Date(value), days = Math.round((new Date().setHours(0, 0, 0, 0) - new Date(value).setHours(0, 0, 0, 0)) / 864e5)
  if (Number.isNaN(date.getTime())) return ''
  return days <= 0 ? date.toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit' }) : days === 1 ? 'ontem'
    : date.toLocaleDateString('pt-BR', { day: '2-digit', month: '2-digit' })
}

type Profile = { id: string; name: string; model: string | null; provider: Provider; instructions?: string; revision?: number }
type BotEntry = Pick<Profile, 'id' | 'name' | 'provider'> & {
  project_id: string; project_name: string; latest_chat?: string | null; latest_title?: string | null
  latest_preview?: string; latest_updated?: string | null; latest_active?: boolean
}
export type WorkspaceProfile = { id: string; name: string }
export type AgentChat = {
  id: string; title: string; folder_id: string; folder_label: string; state: string;
  is_primary?: boolean; is_agent_primary?: boolean; agent_id?: string | null
}
type ProjectView = { project: Project; profiles: Profile[]; chats: AgentChat[]; folders: AgentFolder[] }
export type Checkpoint = Record<string, string>
export type Turn = {
  id: string; prompt: string; profile_id: string; profile: string; provider: Provider; model?: string;
  questions?: Question[]; contextUsage?: ContextUsage; attachments?: {id: string; name: string}[]; state: string; created: string; result?: string; error?: string; reset: boolean; recovered?: boolean; partial?: string; activity?: string
}
type Review = { diff: string; status: string; truncated: boolean }
type SharedContext = { markdown: string; path?: string }
type ChatPage = { queue?: DeliveryQueue; turns: Turn[]; hasOlder: boolean; cursor: number; reset: boolean; checkpoint: Checkpoint; taskCompleted: boolean }
const activeStates = new Set(['starting', 'running', 'stopping', 'needs_input'])
const providerName = { codex: 'Codex', claude: 'Claude' }
const contextWidthKey = 'opus-agent:context-width'
const minimumContextWidth = 216
const maximumContextWidth = 488

function clampContextWidth(width: number) {
  return Math.max(minimumContextWidth, Math.min(maximumContextWidth, Math.round(width)))
}

export function AgentWorkspacePage({ call, remote = false, scope = 'local', onLoadSettled, quota, home }: {
  call: AgentCall; remote?: boolean; scope?: string; onLoadSettled?: () => void; quota?: AgentQuotaState; home?: number
}) {
  const [catalog, setCatalog] = useState<WorkspaceProfile[] | null>(null)
  const [catalogError, setCatalogError] = useState('')
  const storageKey = `opus-agent:${scope}:workspace`
  const [preferred, setPreferred] = useState(() => {
    try { return localStorage.getItem(storageKey) ?? '' } catch { return '' }
  })
  const active = catalog?.find(({ id }) => id === preferred) ?? catalog?.[0]
  const workspaceId = active?.id ?? ''
  const settingsNavigationGuard = useRef<(() => boolean) | null>(null)
  const registerSettingsGuard = useCallback((guard: (() => boolean) | null) => { settingsNavigationGuard.current = guard }, [])

  const refreshCatalog = useCallback(async () => {
    try {
      const data = await call<{ workspaces?: WorkspaceProfile[] }>({ action: 'projects', catalog: true })
      setCatalog(data.workspaces ?? [{ id: 'principal', name: 'Principal' }])
      setCatalogError('')
    } catch (reason) {
      setCatalogError((reason as Error).message)
      onLoadSettled?.()
    }
  }, [call, onLoadSettled])

  useEffect(() => { void refreshCatalog() }, [refreshCatalog])
  useEffect(() => {
    if (!remote) return
    const timer = window.setInterval(() => { void refreshCatalog() }, 15000)
    return () => window.clearInterval(timer)
  }, [remote, refreshCatalog])
  const scopedCall: AgentCall = useCallback(<T,>(command: Payload) =>
    call<T>(workspaceId ? { ...command, workspace: workspaceId } : command), [call, workspaceId])

  function switchWorkspace(id: string) {
    if (id === workspaceId || (settingsNavigationGuard.current && !settingsNavigationGuard.current())) return
    setPreferred(id)
    try { localStorage.setItem(storageKey, id) } catch { /* The switch still applies in this window. */ }
  }

  if (!catalog) return <div className="agent-catalog-status">
    {catalogError ? <><p role="alert">{catalogError}</p><button type="button" onClick={() => void refreshCatalog()}>
      Tentar novamente
    </button></> : <p role="status">Carregando perfis…</p>}
  </div>

  return <ProjectWorkspace key={workspaceId} call={scopedCall} remote={remote} workspaceId={workspaceId}
    registerSettingsGuard={registerSettingsGuard}
    sharedQuota={quota} home={home} onLoadSettled={onLoadSettled} workspaces={catalog} onProjectMoved={refreshCatalog}
    profilePicker={active && <WorkspaceSwitcher profiles={catalog} current={active} onSwitch={switchWorkspace}
      onSave={remote ? undefined : async (name, rename) => {
        if (!rename && settingsNavigationGuard.current && !settingsNavigationGuard.current()) {
          throw new Error('As alterações do agente foram mantidas. Salve ou descarte antes de criar outro perfil.')
        }
        const saved = await call<WorkspaceProfile>({
          action: rename ? 'rename-workspace' : 'add-workspace', workspace: workspaceId, name,
        })
        setCatalog((list) => rename ? (list ?? []).map((item) => item.id === saved.id ? saved : item) : [...(list ?? []), saved])
        switchWorkspace(saved.id)
      }}/>}/>
}

function ProjectWorkspace({ call, remote, onLoadSettled, sharedQuota, home = 0, profilePicker, workspaceId, workspaces, onProjectMoved, registerSettingsGuard }: {
  call: AgentCall; remote: boolean; onLoadSettled?: () => void; sharedQuota?: AgentQuotaState; home?: number; profilePicker?: ReactNode
  workspaceId: string; workspaces: WorkspaceProfile[]; onProjectMoved: () => Promise<void>
  registerSettingsGuard: (guard: (() => boolean) | null) => void
}) {
  const [projects, setProjects] = useState<Project[]>([])
  const [bots, setBots] = useState<BotEntry[]>([])
  const [homeAgent, setHomeAgent] = useState('')
  const [homeDraft, setHomeDraft] = useState('')
  const [projectId, setProject] = useState('')
  const [view, setView] = useState<ProjectView | null>(null)
  const [chatId, setChat] = useState('')
  const [readyChat, setReadyChat] = useState('')
  const [folderId, setFolder] = useState('')
  const [turns, setTurns] = useState<Turn[]>([])
  const [older, setOlder] = useState<Turn[]>([])
  const [hasOlder, setHasOlder] = useState(false)
  const [profile, setProfile] = useState('')
  const [agentId, setAgentId] = useState('')
  const [model, setModel] = useState('')
  const [prompt, setPrompt] = useState('')
  const [write, setWrite] = useState(false)
  const [reset, setReset] = useState(false)
  const [error, setError] = useState('')
  const [pending, setPending] = useState(false)
  const [loading, setLoading] = useState(true)
  const [showSidebar, setShowSidebar] = useState(true)
  const [sidebarHidden, setSidebarHidden] = useState(false)
  const [contextOpen, setContextOpen] = useState(false)
  const [contextWidth, setContextWidth] = useState(() => {
    try {
      const saved = Number(localStorage.getItem(contextWidthKey))
      return saved > 0 && Number.isFinite(saved) ? clampContextWidth(saved) : 304
    } catch { return 304 }
  })
  const [chatSearch, setChatSearch] = useState('')
  const [rosterSearch, setRosterSearch] = useState('')
  const [rosterView, setRosterView] = useState<'agents' | 'projects'>('agents')
  const [settings, setSettings] = useState<'agent' | 'project' | 'profile' | 'checkpoint' | 'context' | 'preferences' | ''>('')
  const quota = useAgentQuota(remote, sharedQuota)
  const [preferenceSection, setPreferenceSection] = useState<AgentSettingsSection>('agent')
  const [requestedPreferences, setRequestedPreferences] = useState<{ id: string; section: AgentSettingsSection } | null>(null)
  const [agentMenu, setAgentMenu] = useState<{ bot: BotEntry; x: number; y: number } | null>(null)
  const closeAgentMenu = useCallback(() => setAgentMenu(null), [])
  const preferencesDirty = useRef(false)
  const preferencesBusy = useRef(false)
  const markPreferencesDirty = useCallback((dirty: boolean) => { preferencesDirty.current = dirty }, [])
  const markPreferencesBusy = useCallback((busy: boolean) => { preferencesBusy.current = busy }, [])
  const leavePreferences = useCallback(() => {
    if (preferencesBusy.current) { setError('Aguarde a conclusão da operação nas configurações do agente.'); return false }
    if (preferencesDirty.current && !window.confirm('Sair sem salvar as alterações deste agente?')) return false
    if (preferencesDirty.current) setSettings('')
    preferencesDirty.current = false
    return true
  }, [])
  useEffect(() => {
    registerSettingsGuard(leavePreferences)
    return () => registerSettingsGuard(null)
  }, [registerSettingsGuard, leavePreferences])
  const [sharedContext, setSharedContext] = useState<SharedContext | null>(null)
  const [board, setBoard] = useState(false)
  const [checkpoint, setCheckpoint] = useState<Checkpoint>({})
  const [queue, setQueue] = useState<DeliveryQueue>({ paused: false, items: [] })
  const [taskCompleted, setTaskCompleted] = useState(false)
  const [reconnecting, setReconnecting] = useState(false)
  const [review, setReview] = useState<Review | null>(null)
  const [path, setPath] = useState('')
  const listReady = useRef(false)
  const openPrimary = useRef(true)
  const scroll = useRef<HTMLDivElement>(null)
  const composer = useRef<HTMLTextAreaElement>(null)
  const tabs = useRef<HTMLElement>(null)
  const workBody = useRef<HTMLDivElement>(null)
  const contextDrag = useRef<{ left: number; width: number } | null>(null)
  const request = useRef<{ signature: string; id: string } | null>(null)
  const homeRequest = useRef<{ signature: string; chat: string; send: string } | null>(null)
  const agentRequest = useRef<{ signature: string; id: string } | null>(null)
  const selection = useRef({ projectId, chatId })
  selection.current = { projectId, chatId }
  const active = turns.findLast((turn) => activeStates.has(turn.state))
  const draftChat = useRef('')

  const refreshProjects = useCallback(async () => {
    const data = await call<{ projects: Project[]; bots?: BotEntry[] }>({ action: 'projects' })
    listReady.current = true
    setProjects(data.projects)
    setBots(data.bots ?? [])
  }, [call])

  useEffect(() => {
    let live = true
    refreshProjects().catch((error: unknown) => { if (live) setError((error as Error).message) })
      .finally(() => { if (live) { setLoading(false); onLoadSettled?.() } })
    return () => { live = false }
  }, [refreshProjects, onLoadSettled])

  useEffect(() => {
    if (loading || !listReady.current || !projectId || projects.some(({ id }) => id === projectId)) return
    setProject('')
    setChat('')
    setAgentId('')
    setView(null)
    setTurns([])
    setOlder([])
    setBoard(false)
    setShowSidebar(true)
    setError('')
  }, [loading, projects, projectId])

  const loadProject = useCallback(async (id: string) => {
    const data = await call<ProjectView>({ action: 'project', project: id })
    if (selection.current.projectId === id) setView(data)
    return data
  }, [call])

  useEffect(() => {
    if (!projectId) return
    let live = true
    loadProject(projectId).then((data) => {
      if (live) {
        setProfile((value) => data.profiles.some((item) => item.id === value) ? value : data.profiles[0]?.id ?? '')
        setFolder(data.folders.find((item) => item.id === data.project.primary_folder)?.id ?? data.folders[0]?.id ?? '')
        if (openPrimary.current && !data.chats.some((item) => item.id === selection.current.chatId)) {
          setChat(data.chats.find((item) => item.is_primary)?.id ?? '')
        }
      }
    }).catch((error: Error) => { if (live) setError(error.message) })
    return () => { live = false }
  }, [loadProject, projectId])

  useEffect(() => {
    setQueue({ paused: false, items: [] })
    if (!chatId || !projectId) return
    let live = true
    let timer: ReturnType<typeof setTimeout>
    let first = true
    let cursor: number | undefined
    let watchBusy = false
    async function update() {
      try {
        const data = await call<ChatPage>({ action: 'chat', project: projectId, chat: chatId, since: cursor })
        if (!live) return
        cursor = data.cursor
        setReadyChat(chatId)
        setReconnecting(false)
        setCheckpoint(data.checkpoint); setQueue(data.queue ?? { paused: false, items: [] })
        setTaskCompleted(data.taskCompleted)
        setTurns((previous) => {
          if (data.reset) return data.turns
          const merged = new Map(previous.map((turn) => [turn.id, turn]))
          for (const turn of data.turns) merged.set(turn.id, turn)
          return [...merged.values()].sort((left, right) => left.created.localeCompare(right.created)).slice(-30)
        })
        if (first || data.reset) setHasOlder(data.hasOlder)
        if (request.current && data.turns.some((turn) => turn.id === request.current?.id)) {
          setPrompt('')
          setReset(false)
          request.current = null
          setError('')
        }
        const last = data.turns.at(-1)
        if (first && last) setProfile(last.profile_id)
        const busy = last ? activeStates.has(last.state) : watchBusy
        if (!busy && (watchBusy || first && last)) {
          void Promise.all([loadProject(projectId), refreshProjects()]).catch(() => {})
        }
        first = false
        watchBusy = busy
        timer = setTimeout(() => { void update() }, busy ? 750 : 2200)
      } catch (error) {
        if (live) {
          setReconnecting(true)
          if (first) setError((error as Error).message)
          timer = setTimeout(() => { void update() }, 2400)
        }
      }
    }
    void update()
    return () => { live = false; clearTimeout(timer) }
  }, [call, projectId, chatId, loadProject, refreshProjects])

  useEffect(() => {
    if (!board || !projectId) return
    const pointer = setInterval(() => { void loadProject(projectId).catch(() => {}) }, 2200)
    return () => clearInterval(pointer)
  }, [board, loadProject, projectId])

  const lastTurn = turns.at(-1)
  useEffect(() => {
    const element = scroll.current
    if (element) element.scrollTop = element.scrollHeight
  }, [lastTurn?.id, lastTurn?.state, lastTurn?.partial, chatId])

  useEffect(() => {
    tabs.current?.querySelector('[aria-current="true"]')?.scrollIntoView({ block: 'nearest', inline: 'nearest' })
  }, [chatId, view?.chats.length])

  function selectProject(id: string, openMain = true) {
    if (id === projectId) return
    if (!leavePreferences()) return
    openPrimary.current = openMain
    setProject(id)
    setAgentId('')
    setChat('')
    setReadyChat('')
    setView(null)
    setTurns([])
    setOlder([])
    setHasOlder(false)
    setPrompt('')
    setModel('')
    setWrite(false)
    setReset(false)
    setReview(null)
    setSettings('')
    setError('')
    setBoard(false)
    setChatSearch('')
    setFolder('')
    setCheckpoint({})
    draftChat.current = ''
    request.current = null
  }

  function selectChat(id: string) {
    if (!leavePreferences()) return
    openPrimary.current = false
    setShowSidebar(false)
    setReview(null)
    setBoard(false)
    setSettings('')
    if (id && id === chatId) return
    const owner = view?.chats.find((item) => item.id === id)?.agent_id
    if (owner) setAgentId(owner)
    setChat(id)
    setReadyChat('')
    setTurns([])
    setOlder([])
    setHasOlder(false)
    setPrompt('')
    setReset(false)
    setError('')
    setCheckpoint({})
    setTaskCompleted(false)
    draftChat.current = ''
    request.current = null
  }

  async function execute(action: () => Promise<void>) {
    setPending(true)
    setError('')
    try { await action() } catch (error) { setError((error as Error).message) }
    finally { setPending(false) }
  }

  function newChat() {
    if (!leavePreferences()) return
    selectChat('')
    setModel('')
    setWrite(false)
    if (ownerId) setProfile(ownerId)
    if (!window.matchMedia('(max-width: 700px)').matches) {
      requestAnimationFrame(() => composer.current?.focus())
    }
  }

  function openBot(bot: BotEntry, fresh = false) {
    if (!leavePreferences()) return
    if (projectId !== bot.project_id) selectProject(bot.project_id, false)
    if (bot.latest_chat && !fresh) selectChat(bot.latest_chat)
    else newChat()
    setAgentId(bot.id)
    setProfile(bot.id)
  }

  function send(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const message = prompt.trim()
    if (!profile || !message || !view || pending) return
    void execute(async () => {
      let chat = chatId
      if (!chat) {
        draftChat.current ||= crypto.randomUUID()
        const data = await call<{ id: string }>({
          action: 'new-chat', project: projectId, folder: folderId, request: draftChat.current, agent: ownerId || profile,
        })
        chat = data.id
        setChat(chat)
        setShowSidebar(false)
      }
      const command = { action: 'send', project: projectId, chat, profile, model: model.trim(), prompt: message,
        mode: write && allowWrite ? 'write' : 'read-only', reset }
      const signature = JSON.stringify(command)
      if (request.current?.signature !== signature) request.current = { signature, id: crypto.randomUUID() }
      const data = await call<ChatPage>({ ...command, request: request.current.id })
      setTurns(data.turns)
      setCheckpoint(data.checkpoint); setQueue(data.queue ?? { paused: false, items: [] })
      setTaskCompleted(data.taskCompleted)
      setPrompt('')
      setReset(false)
      if (!older.length) setHasOlder(data.hasOlder)
      request.current = null
      await Promise.all([refreshProjects(), loadProject(projectId)])
    })
  }

  const reachable = bots.filter((bot) => projects.some(({ id, available }) => id === bot.project_id && available))
  const resumable = reachable.filter((bot) => bot.latest_chat)
    .sort((left, right) => (right.latest_updated ?? '').localeCompare(left.latest_updated ?? ''))
  const homeBot = reachable.find(({ id }) => id === homeAgent) ?? resumable[0] ?? reachable[0]
  const faces = useMemo(() => assignFaces(bots.map(({ id }) => id)), [bots])

  function goHome() {
    selectProject('')
    setSidebarHidden(false)
    setShowSidebar(true)
  }
  const homeCount = useRef(home)
  useEffect(() => {
    if (homeCount.current === home) return
    homeCount.current = home
    goHome()
  }, [home]) // eslint-disable-line react-hooks/exhaustive-deps

  /** The start screen opens a new read-only conversation with the chosen agent. */
  function startFromHome(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const message = homeDraft.trim()
    const bot = homeBot
    if (!bot || !message || pending) return
    void execute(async () => {
      const data = await call<ProjectView>({ action: 'project', project: bot.project_id })
      const target = data.folders.find(({ id }) => id === data.project.primary_folder) ?? data.folders[0]
      if (!target?.available) throw new Error('A pasta deste agente não está disponível.')
      const signature = JSON.stringify([bot.id, message])
      if (homeRequest.current?.signature !== signature) {
        homeRequest.current = { signature, chat: crypto.randomUUID(), send: crypto.randomUUID() }
      }
      const keys = homeRequest.current
      const created = await call<{ id: string }>({
        action: 'new-chat', project: bot.project_id, folder: target.id, request: keys.chat, agent: bot.id,
      })
      await call<ChatPage>({ action: 'send', project: bot.project_id, chat: created.id, profile: bot.id, model: '',
        prompt: message, mode: 'read-only', reset: false, request: keys.send })
      homeRequest.current = null
      setHomeDraft('')
      selectProject(bot.project_id, false)
      selectChat(created.id)
      setAgentId(bot.id)
      setProfile(bot.id)
      if (!window.matchMedia('(max-width: 700px)').matches) requestAnimationFrame(() => composer.current?.focus())
      await refreshProjects()
    })
  }

  const current = projects.find((item) => item.id === projectId) ?? view?.project
  const chat = view?.chats.find((item) => item.id === chatId)
  const ownerId = chat?.agent_id ?? agentId
  const owner = bots.find(({ id }) => id === ownerId)
  const threads = (view?.chats ?? []).filter((item) => !ownerId || item.agent_id === ownerId)
  const primary = threads.find((item) => ownerId ? item.is_agent_primary : item.is_primary)
  const query = chatSearch.trim().toLocaleLowerCase('pt-BR')
  const rosterQuery = rosterSearch.trim().toLocaleLowerCase('pt-BR')
  const linkedProjects = projects.filter((project) => !project.personal)
  const visibleProjects = linkedProjects.filter((project) => project.name.toLocaleLowerCase('pt-BR').includes(rosterQuery))
  const visibleBots = bots.filter((bot) =>
    `${bot.name} ${bot.project_name} ${providerName[bot.provider]} ${bot.latest_title ?? ''} ${bot.latest_preview ?? ''}`.toLocaleLowerCase('pt-BR').includes(rosterQuery))
    .sort((left, right) => (right.latest_updated ?? '').localeCompare(left.latest_updated ?? ''))
  const selected = view?.profiles.find((item) => item.id === profile)
  const recipient = selected?.name ?? owner?.name
  const folder = view?.folders.find((item) => item.id === (chat?.folder_id ?? folderId))
  const allowWrite = !remote || !!folder?.remote_write
  const showEmpty = !turns.length && (!chatId || readyChat === chatId)
  const visible = [...older.filter((turn) => !turns.some((latest) => latest.id === turn.id)), ...turns]
  const [quotaDetailsProvider, setQuotaDetailsProvider] = useState<BotEntry['provider'] | ''>('')
  function configureBot(bot: BotEntry, section: AgentSettingsSection = 'agent', quotaProvider = bot.provider) {
    if (preferencesBusy.current) return
    if (section === 'usage') setQuotaDetailsProvider(quotaProvider)
    if (bot.id === ownerId && settings === 'preferences') { setPreferenceSection(section); return }
    if (!leavePreferences()) return
    setPreferenceSection(section); setReview(null); setContextOpen(false); setBoard(false)
    if (bot.id === ownerId && view?.profiles.some(item => item.id === bot.id)) setSettings('preferences')
    else { openBot(bot); setRequestedPreferences({ id: bot.id, section }) }
  }
  useEffect(() => {
    if (requestedPreferences?.id === ownerId && view?.profiles.some(item => item.id === ownerId)) {
      setPreferenceSection(requestedPreferences.section); setSettings('preferences'); setRequestedPreferences(null)
    }
  }, [requestedPreferences, ownerId, view])
  const showingContext = settings === 'context'
  const showInspector = !!(contextOpen && current && !board && !showingContext && settings !== 'preferences')

  useEffect(() => {
    if (!showingContext || !ownerId || !projectId) return
    let live = true
    setSharedContext(null)
    void call<SharedContext>({ action: 'agent-context', project: projectId, agent: ownerId })
      .then((data) => { if (live) setSharedContext(data) })
      .catch((reason: Error) => {
        if (live) { setSettings(''); setError(reason.message) }
      })
    return () => { live = false }
  }, [call, showingContext, ownerId, projectId, lastTurn?.state])

  function downloadContext() {
    if (!sharedContext) return
    const link = document.createElement('a')
    link.href = URL.createObjectURL(new Blob([sharedContext.markdown], { type: 'text/markdown;charset=utf-8' }))
    link.download = 'context.md'
    link.click()
    window.setTimeout(() => URL.revokeObjectURL(link.href), 1000)
  }

  function startAgent() {
    if (!leavePreferences()) return
    agentRequest.current = null
    setPath('')
    setSettings('agent')
    setSidebarHidden(false)
    setShowSidebar(true)
    setRosterView('agents')
    setRosterSearch('')
  }

  function changeRosterView(next: typeof rosterView) {
    if (next === rosterView) return
    if (!leavePreferences()) return
    setRosterSearch('')
    setSettings('')
    setRosterView(next)
  }

  function pickFolder() {
    void execute(async () => {
      const result = await agentPost<{ path: string | null }>('/api/pick-folder', {}, true)
      if (result.path) setPath(result.path)
    })
  }

  function toggleReview() {
    if (!leavePreferences()) return
    setContextOpen(false)
    setSettings('')
    if (review) setReview(null)
    else void execute(async () => setReview(await call<Review>({ action: 'review', project: projectId, folder: folder?.id })))
  }

  function toggleCheckpoint() {
    if (!leavePreferences()) return
    setContextOpen(false)
    setReview(null)
    setSettings(settings === 'checkpoint' ? '' : 'checkpoint')
  }

  function resizeContext(width: number, persist = false) {
    const available = (workBody.current?.clientWidth ?? 900) - 360
    const next = clampContextWidth(Math.min(available, width))
    setContextWidth(next)
    if (persist) {
      try { localStorage.setItem(contextWidthKey, String(next)) } catch { /* Window-only resizing. */ }
    }
  }

  return (
    <Faces.Provider value={faces}><div lang="pt-BR" className="agent-profile-layout">
      {agentMenu && <AgentActionsMenu x={agentMenu.x} y={agentMenu.y} close={closeAgentMenu} entries={[
        { label: 'Nova conversa', action: () => openBot(agentMenu.bot, true) },
        { label: 'Configurações do agente', action: () => configureBot(agentMenu.bot) },
        { label: 'Conhecimento e histórico', action: () => configureBot(agentMenu.bot, 'knowledge') },
        { label: 'Contexto .md', action: () => configureBot(agentMenu.bot, 'context') },
        { label: 'Pastas e permissões', action: () => configureBot(agentMenu.bot, 'access') },
        { label: 'Uso restante', action: () => configureBot(agentMenu.bot, 'usage') },
      ]}/>}
      <div className={`agent-workspace ${showSidebar ? 'agent-show-sidebar' : ''} ${sidebarHidden ? 'agent-sidebar-hidden' : ''}`}>
      <aside className="agent-sidebar" aria-label="Agentes e projetos" id="agent-conversation-panel">
        {profilePicker}
        <h2 className="agent-sr-only" id="agent-roster-title">{rosterView === 'agents' ? 'Agentes' : 'Projetos'}</h2>
        <div className="agent-roster-toolbar">
          <label className="agent-conversation-search agent-roster-search">
            <Search size={16} aria-hidden="true"/>
            <input type="search" value={rosterSearch}
              aria-label={rosterView === 'agents' ? 'Buscar agentes' : 'Buscar projetos'}
              placeholder={rosterView === 'agents' ? 'Buscar agentes…' : 'Buscar projetos…'}
              onChange={(event) => setRosterSearch(event.target.value)}
              onKeyDown={(event) => { if (event.key === 'Escape') setRosterSearch('') }}/>
          </label>
          {!remote && <button type="button" className="agent-icon agent-roster-add"
            title={rosterView === 'agents' ? 'Novo agente' : 'Cadastrar projeto'}
            aria-label={rosterView === 'agents' ? 'Novo agente' : 'Cadastrar projeto'}
            onClick={rosterView === 'agents' ? startAgent : () => { if (!leavePreferences()) return; setPath(''); setSettings(settings === 'project' ? '' : 'project') }}>
            <Plus size={18} aria-hidden="true"/>
          </button>}
        </div>
        <div className="agent-roster-tabs" role="group" aria-label="Lista de trabalho">
          <button type="button" aria-pressed={rosterView === 'agents'} onClick={() => changeRosterView('agents')}>Agentes</button>
          <button type="button" aria-pressed={rosterView === 'projects'} onClick={() => changeRosterView('projects')}>Projetos</button>
        </div>
        {settings === 'agent' && !remote && <form className="agent-form agent-create-form" onSubmit={(event) => {
          event.preventDefault()
          const values = Object.fromEntries(new FormData(event.currentTarget))
          const signature = JSON.stringify({ ...values, path })
          if (agentRequest.current?.signature !== signature) agentRequest.current = { signature, id: crypto.randomUUID() }
          const requestId = agentRequest.current.id
          void execute(async () => {
            const data = await call<{ id: string; project: string }>({ action: 'add-agent', ...values, path, request: requestId })
            await refreshProjects()
            selectProject(data.project, false)
            newChat()
            setAgentId(data.id)
            setProfile(data.id)
            setPath('')
            if (data.project === projectId) await loadProject(projectId)
          })
        }}>
          <label>Nome do agente <input autoFocus name="name" maxLength={80} required placeholder="Ex. Skill"/></label>
          <label>Provedor <select name="provider"><option value="codex">Codex</option><option value="claude">Claude</option></select></label>
          <label>Pasta do projeto <small className="agent-muted">Opcional</small>
            <input value={path} maxLength={4000} placeholder="C:\Projetos\Meu app" onChange={(event) => setPath(event.target.value)}/>
          </label>
          <button type="button" onClick={pickFolder}><FolderOpen size={15}/> Escolher pasta</button>
          <div className="agent-actions">
            <button type="submit" className="agent-primary" disabled={pending}>Criar agente</button>
            <button type="button" onClick={() => setSettings('')}>Cancelar</button>
          </div>
        </form>}
        {loading && <p className="agent-muted" role="status">Carregando {rosterView === 'agents' ? 'agentes' : 'projetos'}…</p>}
        {rosterView === 'projects' ? <div className="agent-projects" role="group" aria-labelledby="agent-roster-title">
          {visibleProjects.map((project) => <button className="agent-row" key={project.id} aria-current={project.id === projectId}
              onClick={() => { selectProject(project.id); setShowSidebar(false) }} title={project.path ?? project.name}>
              <Folder size={16}/><span>{project.name}</span>
              {!project.available && <small>Indisponível</small>}
            </button>)}
        </div> : <div className="agent-roster" role="group" aria-labelledby="agent-roster-title">
          {visibleBots.map((bot) => {
            const project = projects.find((item) => item.id === bot.project_id)
            return <div className="agent-roster-entry" key={bot.id}>
            <div className="agent-roster-entry-head" onContextMenu={event => { event.preventDefault(); setAgentMenu({ bot, x: event.clientX, y: event.clientY }) }}>
            <button type="button" className="agent-row agent-bot-row" onKeyDown={event => { if (event.key === 'ContextMenu' || event.shiftKey && event.key === 'F10') { event.preventDefault(); const rect = event.currentTarget.getBoundingClientRect(); setAgentMenu({ bot, x: rect.left + 20, y: rect.bottom }) } }}
              aria-current={bot.id === ownerId} disabled={pending || !project?.available}
              onClick={() => openBot(bot)} title={project?.personal ? bot.name : `${bot.name} · ${bot.project_name}`}>
              <AgentAvatar agent={bot.id}/>
              <span className="agent-roster-label">
                <span className="agent-roster-name"><strong>{bot.name}</strong>
                  <span className="agent-provider-tag">{providerName[bot.provider]}</span>
                  {bot.latest_updated && <time dateTime={bot.latest_updated}>{shortTime(bot.latest_updated)}</time>}</span>
                {bot.latest_active ? <small className="agent-roster-active">Trabalhando…</small>
                  : <small>{bot.latest_preview || bot.latest_title || bot.project_name}</small>}
              </span>
            </button>
            <button type="button" className="agent-icon agent-row-menu" aria-label={`Ações de ${bot.name}`} title={`Ações de ${bot.name}`} onClick={event => { const rect = event.currentTarget.getBoundingClientRect(); setAgentMenu({ bot, x: rect.left, y: rect.bottom }) }}><Ellipsis size={17}/></button>
            </div>
            {bot.id === ownerId && view && <div className="agent-thread-group">
              <div className="agent-thread-heading"><span>Conversas</span><button type="button" className="agent-icon" aria-label="Nova conversa" title="Nova conversa" disabled={pending || !view.project.available} onClick={newChat}><Plus size={16}/></button></div>
              {(threads.length > 8 || chatSearch) && <label className="agent-conversation-search"><Search size={14}/><input type="search" aria-label="Buscar conversas pelo título" value={chatSearch} placeholder="Buscar conversas…" onChange={event => setChatSearch(event.target.value)}/></label>}
              <nav ref={tabs} className="agent-thread-list" aria-label="Conversas do agente">
                {threads.filter(thread => thread.title.toLocaleLowerCase('pt-BR').includes(query)).map(thread => <button type="button" key={thread.id} title={thread.title} aria-current={chatId === thread.id} onClick={() => selectChat(thread.id)}>{thread.title}</button>)}
                {!chatId && <button type="button" aria-current="true" disabled>Nova conversa</button>}
                {query && !threads.some(thread => thread.title.toLocaleLowerCase('pt-BR').includes(query)) && <p className="agent-muted">Nenhuma conversa encontrada.</p>}
              </nav>
            </div>}
            </div>
          })}
        </div>}
        {!loading && !rosterQuery && (rosterView === 'agents' ? !bots.length : !visibleProjects.length) && <p className="agent-roster-empty agent-muted">
          {rosterView === 'projects' || remote ? 'Nenhum projeto neste perfil.' : 'Crie um agente para iniciar uma conversa.'}
        </p>}
        {rosterQuery && (rosterView === 'agents' ? !visibleBots.length : !visibleProjects.length) &&
          <p className="agent-roster-empty agent-muted">Nenhum resultado.</p>}
        {settings === 'project' && !remote && <form className="agent-form" onSubmit={(event) => {
          event.preventDefault()
          const form = new FormData(event.currentTarget)
          void execute(async () => {
            const data = await call<{ id: string }>({ action: 'add-project', name: form.get('name'), path })
            await refreshProjects()
            selectProject(data.id)
            setPath('')
          })
        }}>
          <label>Nome <input name="name" maxLength={80} placeholder="Nome da pasta"/></label>
          <label>Pasta <input value={path} onChange={(event) => setPath(event.target.value)} required placeholder="C:\Projetos\Meu app"/></label>
          <div className="agent-actions">
            <button type="button" onClick={pickFolder}><FolderOpen size={15}/> Escolher</button>
            <button className="agent-primary" disabled={pending}>Adicionar</button>
          </div>
        </form>}
        {view && <div className="agent-panel-footer">
          <button type="button" className="agent-row" aria-current={board} onClick={() => {
            if (!leavePreferences()) return
            setBoard(!board); setShowSidebar(false); setReview(null); setSettings('')
          }}><ListTodo size={16}/> Tarefas</button>
        </div>}
        {error && showSidebar && <p className="agent-side-error" role="alert">{error}</p>}
      </aside>

      <section className="agent-main" aria-label={current ? 'Conversa' : 'Visão geral'} data-overview={!current || undefined}>
        <header className="agent-header">
          <div className="agent-header-identity">
            <button className="agent-icon agent-desktop-panel" type="button" aria-controls="agent-conversation-panel"
              aria-expanded={!sidebarHidden} title={sidebarHidden ? 'Mostrar painel lateral' : 'Recolher painel lateral'}
              aria-label={sidebarHidden ? 'Mostrar painel lateral' : 'Recolher painel lateral'}
              onClick={() => setSidebarHidden(!sidebarHidden)}><PanelLeft size={18}/></button>
            <button className="agent-icon agent-mobile-back" type="button" onClick={() => setShowSidebar(true)}
              aria-label="Voltar a projetos e conversas"><ArrowLeft size={19}/></button>
            {owner && !board && <AgentAvatar agent={owner.id} size={30}/>}
            <div className="agent-heading">
              <h1>{board ? 'Tarefas' : owner?.name ?? current?.name ?? 'Opus Agent'}</h1>
              {owner && !board && <small>{current && !current.personal ? `${current.name} · ` : ''}{providerName[owner.provider]}</small>}
            </div>
          </div>
          <div className="agent-header-actions">
            {active && !board && <span className="agent-active" role="status" title="Em andamento"><span>Em andamento</span></span>}
            {current && owner && !board && <button type="button" className="agent-icon" aria-label="Criar conversa" title="Criar conversa"
              disabled={pending || !view?.project.available} onClick={newChat}><SquarePen size={17} aria-hidden="true"/></button>}
            {current && owner && !board && <button type="button" className="agent-icon agent-shared-context-button"
              aria-label="Configurações do agente" title="Configurações do agente" aria-pressed={settings === 'preferences'}
              onClick={() => { if (settings === 'preferences') { if (leavePreferences()) setSettings('') } else if (owner) configureBot(owner) }}>
              <PanelRight size={17} aria-hidden="true"/>
            </button>}
            {current && !board && <OpusMenu label="Ações da conversa" trigger={<Ellipsis size={20} aria-hidden="true"/>}>
              {owner && <>
                <button type="button" onClick={() => configureBot(owner)}>Editar agente</button>
                <button type="button" onClick={() => configureBot(owner, 'knowledge')}>Conhecimento e histórico</button>
                <button type="button" onClick={() => configureBot(owner, 'context')}>Contexto .md</button>
                <button type="button" onClick={() => configureBot(owner, 'access')}>Pastas e permissões</button>
                <button type="button" onClick={() => configureBot(owner, 'usage')}>Uso restante</button>
              </>}
              <button type="button" onClick={toggleReview}><FileDiff size={16}/>{review ? 'Fechar alterações' : 'Revisar alterações'}</button>
              {chatId && <button type="button" onClick={toggleCheckpoint}>
                <ClipboardList size={16}/>{settings === 'checkpoint' ? 'Fechar checkpoint' : 'Checkpoint da conversa'}</button>}
              {chatId && <button type="button" disabled={!!active || pending} onClick={() => void execute(async () => {
                  const data = await call<{ taskCompleted: boolean }>({ action: 'task-status', project: projectId,
                    chat: chatId, closed: !taskCompleted })
                  setTaskCompleted(data.taskCompleted)
                  await loadProject(projectId)
                })}><Check size={16}/>{taskCompleted ? 'Reabrir tarefa' : 'Concluir tarefa'}</button>}
              {!remote && !current.personal && <button type="button" onClick={() => {
                if (!leavePreferences()) return
                setContextOpen(false)
                setReview(null)
                setSettings(settings === 'profile' ? '' : 'profile')
              }}><Settings2 size={16}/>{settings === 'profile' ? 'Fechar configurações' : 'Configurações do projeto'}</button>}
            </OpusMenu>}
          </div>
        </header>
        <div className="agent-work-body" ref={workBody} data-inspector={showInspector || undefined} data-settings={settings === 'preferences' || undefined}>
        <div className="agent-conversation-column">
        {settings === 'profile' && view && !remote && <section className="agent-settings">
          <form className="agent-form" onSubmit={(event) => {
            event.preventDefault()
            const data = new FormData(event.currentTarget)
            const form = event.currentTarget
            void execute(async () => {
              await call({ action: 'add-profile', project: projectId, ...Object.fromEntries(data) })
              await loadProject(projectId)
              await refreshProjects()
              form.reset()
            })
          }}>
            <h2>Agentes do projeto</h2>
            <label>Nome <input name="name" placeholder="Revisão" required maxLength={80}/></label>
            <div className="agent-actions">
              <label>Provedor <select name="provider"><option value="codex">Codex</option><option value="claude">Claude</option></select></label>
              <label>Modelo <input name="model" placeholder="Padrão do projeto" maxLength={120}/></label>
            </div>
            <label>Instruções <textarea name="instructions" rows={2} maxLength={7000} placeholder="Como o agente deve trabalhar neste projeto"/></label>
            <button disabled={pending}><Plus size={15}/> Adicionar agente</button>
          </form>
          <div className="agent-form">
            <h2>Acesso pelo celular</h2>
            <label className="agent-check"><input type="checkbox" checked={!!view.project.remote} disabled={pending}
              onChange={(event) => {
                const allowed = event.target.checked
                void execute(async () => {
                  await call({ action: 'sharing', project: projectId, remote: allowed, write: false })
                  await loadProject(projectId); await refreshProjects()
                })
              }}/> Exibir este projeto nos dispositivos vinculados</label>
            <FolderSettings folders={view.folders} primary={view.project.primary_folder} project={projectId}
              call={call} refresh={async () => { await loadProject(projectId); await refreshProjects() }} execute={execute}/>
          </div>
          {workspaces.length > 1 && <MoveProject key={projectId} current={workspaceId} profiles={workspaces}
            pending={pending} onMove={(destination) => void execute(async () => {
              if (!leavePreferences()) return
              await call({ action: 'move-project', project: projectId, destination })
              selectProject('')
              await refreshProjects()
              await onProjectMoved()
            })}/>}
        </section>}
        {settings === 'checkpoint' && chatId && <section className="agent-settings">
          <CheckpointEditor key={chatId} initial={checkpoint} onSave={(fields) => void execute(async () => {
            const data = await call<{ checkpoint: Checkpoint }>({ action: 'checkpoint', project: projectId, chat: chatId, fields })
            setCheckpoint(data.checkpoint)
            setSettings('')
          })}/>
        </section>}
        {review && <section className="agent-review"><h2>Alterações do projeto</h2>
          <pre>{review.status || 'Sem arquivos alterados.'}</pre>
          {review.diff && <pre className="agent-diff">{review.diff}{review.truncated ? '\n… diferença abreviada' : ''}</pre>}
        </section>}
        {showingContext ? <section className="agent-shared-context" aria-labelledby="agent-shared-title">
          <header>
            <div><h2 id="agent-shared-title">Contexto de {owner?.name}</h2>
              <p className="agent-muted">Resumo essencial e histórico pesquisável deste agente.</p>
            </div>
            <div className="agent-actions">
              <button type="button" disabled={!sharedContext} onClick={downloadContext}><Download size={16}/> Baixar .md</button>
              <button type="button" className="agent-icon" aria-label="Fechar contexto do agente" onClick={() => setSettings('')}><X size={17}/></button>
            </div>
          </header>
          {sharedContext?.path && <p className="agent-context-path"><code>{sharedContext.path}</code></p>}
          {sharedContext ? <pre>{sharedContext.markdown}</pre> : <p className="agent-muted" role="status">Carregando contexto…</p>}
          <AgentKnowledgePanel key={`${projectId}:${ownerId}`} call={call} project={projectId} agent={ownerId || profile} chat={chatId} remote={remote}/>
        </section> : board && view ? <TaskBoard chats={view.chats} onSelect={selectChat}/> :
          <div className="agent-timeline" ref={scroll} key={chatId || agentId || projectId || 'overview'}>
          {hasOlder && visible.length > 0 && <button className="agent-load-older" disabled={pending} onClick={() =>
            void execute(async () => {
              const data = await call<ChatPage>({ action: 'chat', project: projectId, chat: chatId, before: visible[0].id })
              setOlder((existing) => [...data.turns, ...existing])
              setHasOlder(data.hasOlder)
            })}>Carregar mensagens anteriores</button>}
          {showEmpty && (current ? <div className="agent-empty">
            {owner && <AgentAvatar agent={owner.id} size={52}/>}
            <h2>O que vamos fazer?</h2>
            {owner && <p>Nova conversa com {owner.name}</p>}
          </div> : loading ? <div className="agent-empty"><p role="status">Carregando agentes…</p></div> : !homeBot ? <div className="agent-empty">
            <h2>{bots.length ? 'Nenhum projeto disponível' : remote ? 'Nada compartilhado ainda' : 'Crie seu primeiro agente'}</h2>
            <p>{bots.length ? 'As pastas destes agentes não foram encontradas neste computador.'
              : remote ? 'Escolha no computador quais projetos este dispositivo pode ver.' : 'Cada agente guarda as próprias conversas e usa a pasta do projeto dele.'}</p>
            {!remote && !bots.length && <button className="agent-primary" type="button" onClick={startAgent}><Plus size={17} aria-hidden="true"/> Novo agente</button>}
          </div> : <div className="agent-home">
            <h2>No que vamos trabalhar?</h2>
            <form className="agent-compose-card" onSubmit={startFromHome}>
              <textarea aria-label="Descreva o pedido" placeholder="Descreva o pedido" rows={2} maxLength={24000} value={homeDraft}
                onChange={(event) => setHomeDraft(event.target.value)} onKeyDown={submitOnEnter}/>
              <div className="agent-compose-actions">
                <AgentAvatar agent={homeBot.id} size={24}/>
                <label className="agent-provider-picker" title="Agente da nova conversa">
                  <select aria-label="Agente da nova conversa" value={homeBot.id} onChange={(event) => setHomeAgent(event.target.value)}>
                    {reachable.map((bot) => <option key={bot.id} value={bot.id}>{bot.name}</option>)}
                  </select><ChevronDown size={13} aria-hidden="true"/>
                </label>
                <button className="agent-primary agent-send" type="submit" aria-label="Iniciar conversa" title="Iniciar conversa" disabled={pending || !homeDraft.trim()}><ArrowUp size={18}/></button>
              </div>
            </form>
            {!!resumable.length && <section aria-labelledby="agent-home-recent">
              <h3 id="agent-home-recent">Retomar conversa</h3>
              <ul>{resumable.slice(0, 4).map((bot) => <li key={bot.id}>
                <button type="button" onClick={() => openBot(bot)}><AgentAvatar agent={bot.id} size={28}/>
                  <span>{bot.latest_title || bot.latest_preview || 'Conversa sem título'}</span>
                  <small>{bot.name}{bot.latest_updated && ` · ${shortTime(bot.latest_updated)}`}</small></button>
              </li>)}</ul>
            </section>}
          </div>)}
          {chatId && !showEmpty && visible.length === 0 && <div className="agent-empty">
            <p role="status">Carregando conversa…</p>
          </div>}
          {visible.map((turn, index) => {
            const before = visible[index - 1]
            return <article className="agent-turn agent-chat-turn" key={turn.id}>
              {before && before.provider !== turn.provider &&
                <p className="agent-switch">Mudou de {providerName[before.provider]} para {providerName[turn.provider]}</p>}
              {Boolean(turn.reset) && <p className="agent-switch">Contexto renovado</p>}
              {Boolean(turn.recovered) && <p className="agent-switch">Contexto recuperado em uma nova sessão</p>}
              <ChatMessage turn={turn}>
                  <QuestionCards cards={turn.questions} reply={async (interaction, answers, cancelled) => { await execute(async () => { const data = await call<ChatPage>({ action: "answer", project: projectId, chat: chatId, request: turn.id, interaction, answers, cancelled }); setTurns(data.turns) }) }}/>
              </ChatMessage>
            </article>
          })}
        </div>}
        {reconnecting && <p className="agent-connection" role="status">Reconectando ao computador…</p>}
        {error && <div className="agent-error" role="alert">{error}</div>}
        {current && !board && !showingContext && <form className="agent-compose" onSubmit={send}>
          <QueuePanel queue={queue} remote={remote} chat={chatId} change={async (operation, fields = {}) => { await execute(async () => { const data = await call<ChatPage>({ action: "queue", project: projectId, chat: chatId, operation, ...fields }); setQueue(data.queue ?? { paused: false, items: [] }); setTurns(data.turns) }) }}/>
          <div className="agent-compose-card">
          <textarea ref={composer} aria-label="Mensagem" placeholder={recipient ? `Mensagem para ${recipient}…` : 'Mensagem…'} rows={1} maxLength={24000}
            value={prompt} onChange={(event) => setPrompt(event.target.value)}
            onKeyDown={submitOnEnter}/>
          <div className="agent-compose-actions">
            <details className="agent-model" onBlur={(event) => {
              if (event.relatedTarget && !event.currentTarget.contains(event.relatedTarget)) event.currentTarget.open = false
            }} onKeyDown={(event) => {
              if (event.key === 'Escape' && event.currentTarget.open) {
                event.currentTarget.open = false
                event.currentTarget.querySelector('summary')?.focus()
              }
            }}>
              <summary title={write && allowWrite ? 'Pode editar · Modelo e contexto' : 'Somente leitura · Modelo e contexto'}
                aria-label={write && allowWrite ? 'Pode editar · Modelo e contexto' : 'Somente leitura · Modelo e contexto'}>
                {write && allowWrite ? <ShieldAlert size={15} aria-hidden="true"/> : <ShieldCheck size={15} aria-hidden="true"/>}<span>{write && allowWrite ? 'Pode editar' : 'Somente leitura'}</span><ChevronDown size={13} aria-hidden="true"/>
              </summary>
              <div className="agent-popover agent-form">
                {!chatId && (view?.folders.length ?? 0) > 1 && <label>Pasta da conversa
                  <select value={folderId} onChange={(event) => setFolder(event.target.value)}>
                    {view?.folders.map((item) => <option key={item.id} value={item.id}>{item.label}</option>)}
                  </select>
                </label>}
                <label>Modelo <input placeholder={selected?.model || 'Padrão do projeto'} maxLength={120}
                  value={model} onChange={(event) => setModel(event.target.value)}/></label>
                {allowWrite && <label className="agent-check"><input type="checkbox" checked={write}
                  onChange={(event) => setWrite(event.target.checked)}/> Permitir edição de arquivos</label>}
                <label className="agent-check"><input type="checkbox" checked={reset}
                  onChange={(event) => setReset(event.target.checked)}/> Renovar contexto no próximo pedido</label>
              </div>
            </details>
            {(model || selected?.model) && <span className="agent-chosen-model" title={model || selected?.model || ''}>{model || selected?.model}</span>}
            {view && <label className="agent-provider-picker" title="Agente do próximo pedido">
              <select aria-label="Agente do próximo pedido" value={profile}
                onChange={(event) => { setProfile(event.target.value); setModel('') }}>
                {view.profiles.map((item) => <option key={item.id} value={item.id}>{item.name}</option>)}
              </select>
              <ChevronDown size={13} aria-hidden="true"/>
            </label>}
            {active ? <button className="agent-stop" type="button" aria-label="Parar execução" title="Parar execução"
              disabled={pending} onClick={() => void execute(async () => {
              const data = await call<{ turns: Turn[] }>({ action: 'stop', project: projectId, chat: chatId, request: active.id })
              setTurns(data.turns)
            })}><Square size={15} aria-hidden="true"/> </button> : null}<button className="agent-primary agent-send" type="submit" title={active ? "Adicionar à fila" : "Enviar pedido"}
              aria-label={active ? "Adicionar à fila" : "Enviar pedido"} disabled={pending || !prompt.trim() || !profile || !folder?.available}><ArrowUp size={20}/></button>
          </div>
          </div>
          <div className="agent-compose-foot">
            {owner && <QuotaBadge quota={quota} provider={selected?.provider ?? owner.provider} onClick={() => configureBot(owner, 'usage', selected?.provider ?? owner.provider)}/>}
            <ContextIndicator usage={visible.at(-1)?.contextUsage}/>
          </div>
        </form>}
        </div>
        {settings === 'preferences' && owner && view?.profiles.some(item => item.id === owner.id) && <aside className="agent-settings-drawer" aria-label="Configurações do agente"><AgentSettingsPanel key={owner.id} agent={view.profiles.find(item => item.id === owner.id)!} project={projectId} chat={chatId} call={call} remote={remote} initialSection={preferenceSection} usage={<QuotaDetails quota={quota} provider={quotaDetailsProvider || owner.provider}/>}
          onClose={() => setSettings('')} onDirtyChange={markPreferencesDirty} onBusyChange={markPreferencesBusy} onSaved={async () => { await loadProject(projectId); await refreshProjects() }}
          access={<><h3>Pastas deste projeto</h3><p className="agent-muted">Os agentes do projeto compartilham as pastas. A permissão de cada pedido continua visível no chat.</p>{remote ? <p>Ajuste as permissões no computador.</p> : <FolderSettings folders={view.folders} primary={view.project.primary_folder} project={projectId} call={call} refresh={async () => { await loadProject(projectId); await refreshProjects() }} execute={execute}/>}</>}/></aside>} 
        {showInspector && current && <>
          <div className="agent-context-handle" role="separator" aria-label="Redimensionar painel de contexto"
            aria-orientation="vertical" aria-valuemin={minimumContextWidth} aria-valuemax={maximumContextWidth}
            aria-valuenow={contextWidth} aria-controls="agent-context-panel" tabIndex={0}
            onPointerDown={(event) => {
              const panel = event.currentTarget.nextElementSibling
              if (!panel || event.button !== 0) return
              event.currentTarget.setPointerCapture(event.pointerId)
              contextDrag.current = { left: event.clientX, width: panel.getBoundingClientRect().width }
            }}
            onPointerMove={(event) => {
              if (contextDrag.current) resizeContext(contextDrag.current.width + contextDrag.current.left - event.clientX)
            }}
            onPointerUp={(event) => {
              if (contextDrag.current) resizeContext(contextDrag.current.width + contextDrag.current.left - event.clientX, true)
            }}
            onLostPointerCapture={() => { contextDrag.current = null }}
            onKeyDown={(event) => {
              const widths = { ArrowLeft: contextWidth + 20, ArrowRight: contextWidth - 20,
                Home: minimumContextWidth, End: maximumContextWidth }
              if (!Object.hasOwn(widths, event.key)) return
              event.preventDefault()
              resizeContext(widths[event.key as keyof typeof widths], true)
            }}/>
          <aside className="agent-context" id="agent-context-panel" aria-label="Contexto da conversa" style={{ width: contextWidth }}>
          <div className="agent-context-header">
            <h2>Ficha da conversa</h2>
            <button type="button" className="agent-icon" aria-label="Fechar ficha da conversa" title="Fechar ficha da conversa"
              onClick={() => setContextOpen(false)}><X size={17}/></button>
          </div>
          <dl>
            <div><dt>Projeto</dt><dd>{current.name}</dd></div>
            {folder && folder.label !== current.name && <div><dt>Pasta</dt><dd>{folder.label}</dd></div>}
            {selected && <div><dt>Agente</dt><dd>{selected.name}{selected.name !== providerName[selected.provider] &&
              <small> · {providerName[selected.provider]}</small>}</dd></div>}
            <div><dt>Modelo do próximo pedido</dt><dd>{model || selected?.model || 'Padrão do agente'}</dd></div>
            {chatId && <div><dt>Estado</dt><dd>{active ? 'Em andamento' : taskCompleted ? 'Tarefa concluída' : 'Aguardando pedido'}</dd></div>}
          </dl>
          <div className="agent-context-actions">
            {chatId && <button type="button" aria-pressed={settings === 'checkpoint'} onClick={toggleCheckpoint}>
              <ClipboardList size={16}/> Checkpoint
            </button>}
            <button type="button" aria-pressed={!!review} onClick={toggleReview}>
              <FileDiff size={16}/> Revisar alterações
            </button>
            <button type="button" onClick={() => { if (!leavePreferences()) return; setBoard(true); setSettings(''); setReview(null) }}>
              <ListTodo size={16}/> Ver tarefas do projeto
            </button>
          </div>
          {owner && <button type="button" className="agent-context-memory" onClick={() => configureBot(owner, 'context')}>
            <BookOpenText size={16}/> Contexto do agente
          </button>}
          </aside>
        </>}
        </div>
      </section>
      </div>
    </div></Faces.Provider>
  )
}

