import { useEffect, useRef } from 'react'
import { createPortal } from 'react-dom'
export type AgentMenuEntry = { label: string; action: () => void }
export function AgentActionsMenu({ x, y, entries, close }: { x: number; y: number; entries: AgentMenuEntry[]; close: () => void }) {
  const menu = useRef<HTMLDivElement>(null)
  useEffect(() => {
    const previous = document.activeElement as HTMLElement | null
    menu.current?.querySelector<HTMLButtonElement>('button')?.focus()
    const pointer = (event: PointerEvent) => { if (!menu.current?.contains(event.target as Node)) close() }
    const escape = (event: KeyboardEvent) => { if (event.key === 'Escape') { event.preventDefault(); close() } }
    document.addEventListener('pointerdown', pointer); document.addEventListener('keydown', escape)
    return () => { document.removeEventListener('pointerdown', pointer); document.removeEventListener('keydown', escape); previous?.focus() }
  }, [close])
  return createPortal(<div ref={menu} className="agent-context-menu" role="menu" aria-label="Ações do agente" style={{ left: Math.max(8, Math.min(x, window.innerWidth - 252)), top: Math.max(8, Math.min(y, window.innerHeight - entries.length * 39 - 20)) }} onKeyDown={event => {
    const buttons = [...event.currentTarget.querySelectorAll<HTMLButtonElement>('button')], index = buttons.indexOf(document.activeElement as HTMLButtonElement)
    if (event.key === 'ArrowDown' || event.key === 'ArrowUp') { event.preventDefault(); buttons[(index + (event.key === 'ArrowDown' ? 1 : -1) + buttons.length) % buttons.length]?.focus() }
  }}>{entries.map(entry => <button role="menuitem" type="button" key={entry.label} onClick={() => { close(); entry.action() }}>{entry.label}</button>)}</div>, document.body)
}
