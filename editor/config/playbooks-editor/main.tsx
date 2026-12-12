import { createRoot } from 'react-dom/client'
import '../../src/renderer/src/components/settings/coding-opus/playbooks/playbook-tokens.css'
import './standalone.css'
import { installSkillServerApi } from './skill-server-api'
import { CodingOpusEditorApp } from './CodingOpusEditorApp'
import { MobileAgentApp } from './AgentDevicesPage'

const mobile = !new URLSearchParams(window.location.hash.slice(1)).has('token')
if (mobile) {
  const manifest = document.createElement('link')
  manifest.rel = 'manifest'
  manifest.href = '/opus-agent.webmanifest'
  document.head.append(manifest)
  if ('serviceWorker' in navigator) void navigator.serviceWorker.register('/opus-worker.js').catch(() => {})
} else {
  installSkillServerApi()
}
const root = document.getElementById('root')
if (root) {
  createRoot(root).render(mobile ? <MobileAgentApp /> : <CodingOpusEditorApp />)
}
