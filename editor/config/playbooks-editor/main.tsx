import { createRoot } from 'react-dom/client'
import '../../src/renderer/src/components/settings/coding-opus/playbooks/playbook-tokens.css'
import './standalone.css'
import { installSkillServerApi } from './skill-server-api'
import { CodingOpusEditorApp } from './CodingOpusEditorApp'

installSkillServerApi()
const root = document.getElementById('root')
if (root) {
  createRoot(root).render(<CodingOpusEditorApp />)
}
