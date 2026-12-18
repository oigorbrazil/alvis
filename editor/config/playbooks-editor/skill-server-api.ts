import type {
  CodingOpusAccountProvider,
  CodingOpusAccountAction,
  CodingOpusAccountManagerResult,
  CodingOpusAccountsResult,
  CodingOpusCommandResult,
  CodingOpusUsageSnapshot
} from '../../src/shared/coding-opus'
import type { LibraryKind } from './knowledge-model'

// The page is served by `editor_server.py` on 127.0.0.1 with a one-time token in the hash.
const token = new URLSearchParams(window.location.hash.slice(1)).get('token') ?? ''

async function call<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await fetch(path, {
    ...init,
    headers: { 'Content-Type': 'application/json', 'X-Coding-Opus-Token': token }
  })
  // oxlint-disable-next-line typescript/consistent-type-assertions -- SAFETY: the skill's local editor server answers with this JSON shape.
  const body = (await response.json()) as T & { error?: string }
  if (!response.ok) {
    throw new Error(body.error ?? `HTTP ${response.status}`)
  }
  return body
}

export type ComponentName = 'alvis-memory' | 'orchestration-opus'
export type ComponentInstall = 'missing' | 'managed' | 'local' | 'existing'
export type OpusComponent = {
  name: ComponentName
  codex: ComponentInstall
  claude: ComponentInstall
}
type ComponentsResult = { ok: true; components: OpusComponent[] } | { ok: false; error: string }

export const readComponents = (signal?: AbortSignal) =>
  call<ComponentsResult>('/api/components', { signal })

export const manageComponent = (name: ComponentName, action: 'install' | 'update') =>
  call<ComponentsResult>('/api/components', {
    method: 'POST',
    body: JSON.stringify({ name, action })
  })

export type Context7Client = 'codex' | 'claude'
export type Context7Status =
  | 'ready'
  | 'configured'
  | 'existing-disabled'
  | 'existing-config'
  | 'missing-client'
  | 'missing-runtime'
  | 'check-error'

type Context7Result =
  | { ok: true; clients: Record<Context7Client, Context7Status> }
  | { ok: false; error: string }

export const readContext7 = (signal?: AbortSignal) =>
  call<Context7Result>('/api/integrations/context7', { signal })

export const configureContext7 = (client: Context7Client) =>
  call<Context7Result>('/api/integrations/context7', {
    method: 'POST',
    body: JSON.stringify({ client })
  })

export type RtkSavings = {
  total_commands: number
  total_input: number
  total_output: number
  total_saved: number
  avg_savings_pct: number
}

export type RtkStatus = {
  state: 'installed' | 'missing' | 'other-rtk' | 'check-error'
  version: string | null
  /** The command that installs RTK on this system; the editor never runs it. */
  install: string
  clients: Partial<Record<Context7Client, 'ready' | 'configured'>>
  savings: RtkSavings | null
}

type RtkResult = ({ ok: true } & RtkStatus) | { ok: false; error: string }

export const readRtk = (signal?: AbortSignal) => call<RtkResult>('/api/integrations/rtk', { signal })

export const changeRtk = (client: Context7Client, action: 'enable' | 'disable') =>
  call<RtkResult>('/api/integrations/rtk', {
    method: 'POST',
    body: JSON.stringify({ client, action })
  })

export async function libraryCall<T>(
  request: { kind: LibraryKind | 'review' | 'reminders'; action: string; [key: string]: unknown },
  signal?: AbortSignal
): Promise<T> {
  const result = await call<CodingOpusCommandResult<T>>('/api/library', {
    method: 'POST',
    body: JSON.stringify(request),
    signal
  })
  if (!result.ok) {
    throw new Error(result.error)
  }
  return result.value
}

/** The `window.api.codingOpus` surface the editor reads, served by the skill's local server. */
export function createCodingOpusApi() {
  return {
    readAccounts: () =>
      call<CodingOpusAccountsResult>('/api/accounts').catch(
        (error: unknown): CodingOpusAccountsResult => ({ ok: false, error: String(error) })
      ),
    manageAccounts: (request: CodingOpusAccountAction) =>
      call<CodingOpusAccountManagerResult>('/api/accounts/manage', {
        method: 'POST',
        body: JSON.stringify(request)
      }),
    readUsage: () => call<CodingOpusCommandResult<CodingOpusUsageSnapshot>>('/api/usage'),
    orderAccounts: (provider: CodingOpusAccountProvider, names: string[]) =>
      call<CodingOpusAccountsResult>('/api/accounts/order', {
        method: 'POST',
        body: JSON.stringify({ provider, names })
      }).catch((error: unknown): CodingOpusAccountsResult => ({ ok: false, error: String(error) }))
  }
}

export type CodingOpusApi = ReturnType<typeof createCodingOpusApi>

/** Gives the editor its `window.api.codingOpus`, backed by the skill's local server. */
export function installSkillServerApi(): void {
  window.api = { codingOpus: createCodingOpusApi() }
  // Tell the server the page is still open; it shuts down a while after the last ping.
  window.setInterval(() => void call('/api/ping').catch(() => undefined), 20_000)
}

export type AutomationPreset = 'hourly' | 'daily' | 'weekdays' | 'weekly' | 'cron'

export type AutomationRun = {
  id: string
  automation_id: string
  trigger: 'schedule' | 'manual'
  scheduled_for: string | null
  created: string
  status: string
  task_id: string | null
  detail: string | null
  result?: string | null
  /** The project this run went to; null for runs from before multi-project automations. */
  project?: string | null
}

export type Automation = {
  id: string
  name: string
  prompt: string
  agent: 'claude' | 'codex'
  project: string
  projects: string[]
  mode: 'read-only' | 'write'
  model: string | null
  isolate: boolean
  preset: AutomationPreset
  cron: string
  hour?: number
  minute?: number
  weekday?: number
  enabled: boolean
  precheck: string | null
  check_mode?: "none" | "git_changes" | "script"
  check_script?: string | null
  precheck_timeout: number
  grace_minutes: number
  reuse_session: boolean
  next_run: string | null
  last_run: string | null
  schedule: string
  last: AutomationRun | null
}

export type AutomationDraft = {
  name: string
  prompt: string
  agent: 'claude' | 'codex'
  projects: string[]
  mode: 'read-only' | 'write'
  model: string
  isolate: boolean
  preset: AutomationPreset
  hour: number
  minute: number
  weekday: number
  cron: string
  enabled: boolean
  precheck: string
  check_mode?: "none" | "git_changes" | "script"
  check_script?: string | null
  precheck_timeout: number
  grace_minutes: number
  reuse_session: boolean
}

export type AutomationsState = {
  automations: Automation[]
  running: boolean
  /** Folder paths for automations saved with older project names. */
  projectPaths: Record<string, string>
}

type AutomationsResult = ({ ok: true } & AutomationsState) | { ok: false; error: string }

export const readAutomations = () => call<AutomationsResult>('/api/automations')

export const automationAction = (body: {
  action: 'create' | 'edit' | 'remove' | 'run' | 'start-scheduler' | 'stop-scheduler'
  id?: string
  data?: Partial<AutomationDraft>
}) => call<AutomationsResult>('/api/automations', { method: 'POST', body: JSON.stringify(body) })

/** Opens this computer's folder dialog; `path` is null when the person cancels. */
export const pickFolder = (initial?: string) =>
  call<{ ok: true; path: string | null } | { ok: false; error: string }>('/api/pick-folder', {
    method: 'POST',
    body: JSON.stringify({ initial: initial ?? null })
  })

export const automationRuns = (id: string) =>
  call<{ ok: true; runs: AutomationRun[] } | { ok: false; error: string }>('/api/automations', {
    method: 'POST',
    body: JSON.stringify({ action: 'runs', id })
  })

export type UpdateReport = {
  upToDate: boolean
  version: string | null
  latest: { commit: string; date: string; title: string }
  changed: string[]
  missing: string[]
  howto: string
  localBuild?: { commit: string | null } | null
  /** False when this installation updates from a local checkout, marketplace, or Git. */
  canApply: boolean
}

export const checkUpdates = () =>
  call<({ ok: true } & UpdateReport) | { ok: false; error: string }>('/api/updates', {
    signal: AbortSignal.timeout(30000)
  })

export type AppliedUpdate = {
  updated: string[]
  version: string | null
  latest: UpdateReport['latest']
}

export const applyUpdate = () =>
  call<({ ok: true } & AppliedUpdate) | { ok: false; error: string }>('/api/updates', {
    method: 'POST',
    body: JSON.stringify({ action: 'apply' }),
    signal: AbortSignal.timeout(120000)
  })
