import { useRef, type ReactNode } from 'react'

export function OpusMenu({ label, trigger, children }: {
  label: string
  trigger: ReactNode
  children: ReactNode
}) {
  const menu = useRef<HTMLDetailsElement>(null)
  const summary = useRef<HTMLElement>(null)

  function close(restoreFocus = false) {
    if (menu.current) menu.current.open = false
    if (restoreFocus) summary.current?.focus()
  }

  return <details className="opus-menu" ref={menu} onBlur={(event) => {
    if (!event.currentTarget.contains(event.relatedTarget)) close()
  }} onKeyDown={(event) => {
    if (event.key === 'Escape' && menu.current?.open) {
      event.stopPropagation()
      close(true)
    }
  }}>
    <summary ref={summary} aria-label={label} title={label}>{trigger}</summary>
    <div className="opus-menu-panel" onClick={(event) => {
      if (event.target instanceof Element && event.target.closest('button')) close(true)
    }}>{children}</div>
  </details>
}
