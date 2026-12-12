import { useCallback, useEffect, useState, type FormEvent } from 'react'
import { ArrowLeft, ArrowRight, Copy, Laptop, Link2, LogOut, Smartphone, Unlink2 } from 'lucide-react'
import { AgentWorkspacePage, agentPost, type AgentCall } from './AgentWorkspacePage'
import logo from './coding-opus-app.png'

type LocalDevice = { linked: boolean; online?: boolean; origin?: string; email?: string; label?: string;
  offlineReason?: string; autostartAvailable?: boolean; autostart?: boolean }
type Device = { id: string; label: string; online: boolean }
type Account = { email: string; devices: Device[] }

function portal(input: string) {
  try {
    const url = new URL(input)
    const local = ['127.0.0.1', 'localhost', '[::1]'].includes(url.hostname)
    if (url.protocol === 'https:' || (url.protocol === 'http:' && local)) return url.origin + '/mobile'
  } catch { /* Wait for a complete URL. */ }
  return ''
}

export function AgentDevicesPage({ onLoadSettled }: { onLoadSettled: () => void }) {
  const [device, setDevice] = useState<LocalDevice | null>(null)
  const [origin, setOrigin] = useState('')
  const [error, setError] = useState('')
  const [pending, setPending] = useState(false)
  useEffect(() => {
    let live = true
    let timer: ReturnType<typeof setTimeout>
    async function update() {
      try {
        const data = await agentPost<LocalDevice>('/api/agent-device', { action: 'status' }, true)
        if (live) setDevice(data)
      } catch (error) {
        if (live) setError((error as Error).message)
      } finally {
        if (live) {
          onLoadSettled()
          timer = setTimeout(() => { void update() }, 5500)
        }
      }
    }
    void update()
    return () => { live = false; clearTimeout(timer) }
  }, [onLoadSettled])

  async function change(action: 'pair' | 'unlink' | 'autostart', form?: FormData, enabled?: boolean) {
    setPending(true)
    setError('')
    try {
      setDevice(await agentPost<LocalDevice>('/api/agent-device',
        { action, origin, label: form?.get('label'), code: form?.get('code'), enabled }, true))
    } catch (error) { setError((error as Error).message) }
    finally { setPending(false) }
  }

  const url = portal(device?.origin || origin)
  return <main lang="pt-BR" className="agent-device-page agent-device-settings">
    <header className="agent-device-heading">
      <div><h1>Dispositivos</h1><p>Vincule este computador para acessar seus projetos pelo celular.</p></div>
      <Laptop size={25} aria-hidden="true"/>
    </header>
    {!device && !error && <p role="status" className="agent-muted">Verificando este computador…</p>}
    {device?.linked ? <>
      <div className="agent-device-row">
        <Laptop size={21}/><div><strong>{device.label}</strong><p>{device.email}</p></div>
        <span className={device.online ? 'agent-online' : 'agent-muted'}>{device.online ? 'Online' : 'Offline'}</span>
      </div>
      {device.offlineReason && <p className="agent-muted">{device.offlineReason}</p>}
      <p>Abra o Opus Agent no celular e entre com este e-mail. Para compartilhar um projeto, abra a conversa e use <b>Ações da conversa → Configurações do projeto</b>.</p>
      <div className="agent-actions">
        {url && <a href={url} target="_blank" rel="noreferrer">Abrir acesso móvel <ArrowRight size={15}/></a>}
        <button type="button" disabled={pending} onClick={() => void change('unlink')}><Unlink2 size={16}/> Desvincular computador</button>
      </div>
    </> : <>
      <h2>Vincular este computador</h2>
      <p>Abra o endereço do serviço no celular, entre com seu e-mail e gere um código em <b>Vincular computador</b>.</p>
      <form className="agent-form" onSubmit={(event) => {
        event.preventDefault()
        void change('pair', new FormData(event.currentTarget))
      }}>
        <label>Endereço do serviço <input type="url" placeholder="https://opus.exemplo.com" value={origin}
          required onChange={(event) => setOrigin(event.target.value)}/></label>
        {url && <a href={url} target="_blank" rel="noreferrer">Abrir página de acesso <ArrowRight size={15}/></a>}
        <label>Nome do computador <input name="label" maxLength={80} placeholder="Meu computador" required/></label>
        <label>Código do dispositivo <input name="code" maxLength={10} minLength={10} autoComplete="off" required/></label>
        <button className="agent-primary" disabled={!device || pending}><Link2 size={16}/> {pending ? 'Vinculando…' : 'Vincular computador'}</button>
      </form>
    </>}
    {device?.autostartAvailable && <section className="agent-pair">
      <h2>Serviço deste computador</h2>
      <label className="agent-check"><input type="checkbox" checked={!!device.autostart} disabled={pending}
        onChange={(event) => void change('autostart', undefined, event.target.checked)}/> Iniciar com o Windows</label>
      <p>O computador vinculado volta a ficar online quando você entra no Windows.</p>
    </section>}
    {error && <p className="agent-error" role="alert">{error}</p>}
  </main>
}

export function MobileAgentApp() {
  const [account, setAccount] = useState<Account | null>(null)
  const [deviceId, setDevice] = useState(() => {
    try { return sessionStorage.getItem('opus-agent:mobile:device') ?? '' } catch { return '' }
  })
  const [email, setEmail] = useState('')
  const [code, setCode] = useState('')
  const [sent, setSent] = useState(false)
  const [pairCode, setPairCode] = useState('')
  const [status, setStatus] = useState('')
  const [error, setError] = useState('')
  const [pending, setPending] = useState(false)
  const [loading, setLoading] = useState(true)

  const refresh = useCallback(async () => {
    try { setAccount(await agentPost<Account>('/relay/devices', {})) }
    catch { setAccount(null) }
    finally { setLoading(false) }
  }, [])

  useEffect(() => { void refresh() }, [refresh])
  useEffect(() => {
    try { sessionStorage.setItem('opus-agent:mobile:device', deviceId) } catch { /* Optional storage. */ }
  }, [deviceId])
  useEffect(() => {
    if (!account) return
    const timer = window.setInterval(() => {
      void agentPost<Account>('/relay/devices', {}).then(setAccount).catch(() => {})
    }, 6500)
    return () => window.clearInterval(timer)
  }, [account?.email])

  const call: AgentCall = useCallback(<T,>(command: Record<string, unknown>) =>
    agentPost<T>('/relay/workspace', { device: deviceId, command }), [deviceId])
  const selected = account?.devices.find((device) => device.id === deviceId)

  async function run(action: () => Promise<void>) {
    setError('')
    setStatus('')
    setPending(true)
    try { await action() } catch (error) { setError((error as Error).message) }
    finally { setPending(false) }
  }

  function authenticate(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    void run(async () => {
      if (sent) {
        await agentPost('/relay/auth/verify', { email, code })
        setCode('')
        await refresh()
      } else {
        await agentPost('/relay/auth/code', { email })
        setSent(true)
      }
    })
  }

  return <div lang="pt-BR" className="agent-mobile-shell">
    <nav className="agent-mobile-nav" aria-label="Opus Agent">
      {selected && <button className="agent-icon" onClick={() => { setDevice(''); setError('') }}
        aria-label="Voltar aos dispositivos"><ArrowLeft size={18}/></button>}
      <img src={logo} width="27" height="27" alt=""/>
      <strong>Opus Agent</strong>
      {selected && <span className={selected.online ? 'agent-online' : 'agent-muted'}>
        {selected.label} · {selected.online ? 'Online' : 'Offline'}
      </span>}
    </nav>
    {loading ? <p className="agent-mobile-status" role="status">Carregando…</p> :
      !account ? <main className="agent-device-page agent-login">
        <Smartphone size={30}/>
        <h1>Entre no Opus Agent</h1>
        <p>Use seu e-mail para acessar os agentes dos computadores vinculados.</p>
        <form className="agent-form" onSubmit={authenticate}>
          <label>E-mail <input type="email" autoComplete="email" value={email} onChange={(event) => setEmail(event.target.value)}
            readOnly={sent} placeholder="voce@exemplo.com" required/></label>
          {sent && <label>Código recebido por e-mail <input autoFocus inputMode="numeric" autoComplete="one-time-code"
            value={code} onChange={(event) => setCode(event.target.value)} pattern="[0-9]{8}" maxLength={8} required/></label>}
          <button className="agent-primary" disabled={pending}>{pending ? 'Aguarde…' : sent ? 'Entrar' : 'Enviar código'}</button>
          {sent && <button type="button" className="agent-text-button" onClick={() => { setSent(false); setCode(''); setError('') }}>Usar outro e-mail ou pedir outro código</button>}
        </form>
        {error && <p className="agent-error" role="alert">{error}</p>}
      </main> : selected ? <AgentWorkspacePage key={selected.id} call={call} remote scope={selected.id}/> :
        <main className="agent-device-page">
          <div className="agent-device-heading"><div><h1>Dispositivos</h1><p>{account.email}</p></div>
            <button className="agent-icon" aria-label="Sair" title="Sair" onClick={() => void run(async () => {
              await agentPost('/relay/auth/signout', {})
              setAccount(null); setPairCode(''); setSent(false); setDevice('')
            })}><LogOut size={18}/></button>
          </div>
          {account.devices.length === 0 && <p>Vincule um computador para acessar os projetos compartilhados.</p>}
          <div className="agent-device-list">
            {account.devices.map((device) => <div className="agent-device-row" key={device.id}>
              <Laptop size={21}/><div><strong>{device.label}</strong>
                <p className={device.online ? 'agent-online' : 'agent-muted'}>{device.online ? 'Online' : 'Offline'}</p></div>
              <button disabled={!device.online} onClick={() => setDevice(device.id)}>Abrir <ArrowRight size={15}/></button>
              <button className="agent-icon" disabled={pending} title="Revogar acesso" aria-label={`Revogar acesso a ${device.label}`}
                onClick={() => void run(async () => {
                  await agentPost('/relay/revoke', { device: device.id })
                  await refresh()
                })}><Unlink2 size={16}/></button>
            </div>)}
          </div>
          <button className="agent-primary" disabled={pending} onClick={() => void run(async () => {
            const data = await agentPost<{ code: string }>('/relay/pairing', {})
            setPairCode(data.code)
          })}><Link2 size={16}/> Vincular computador</button>
          {pairCode && <section className="agent-pair">
            <h2>Insira este código no computador</h2>
            <p>No Opus Agent do computador, abra <b>Dispositivos</b> e use o mesmo endereço deste site. O código vence em cinco minutos.</p>
            <div className="agent-actions">
              <code>{pairCode}</code>
              <button onClick={() => void run(async () => {
                await navigator.clipboard.writeText(pairCode)
                setStatus('Código copiado.')
              })}><Copy size={15}/> Copiar</button>
            </div>
          </section>}
          {status && <p role="status">{status}</p>}
          {error && <p className="agent-error" role="alert">{error}</p>}
        </main>}
  </div>
}

