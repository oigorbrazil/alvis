import type {
  CodingOpusGeneratedPlaybook,
  CodingOpusGenerationRequest,
  CodingOpusCommandResult,
  CodingOpusModelCatalogResult,
  CodingOpusPlaybooks,
  CodingOpusPlaybooksSaveResult
} from '../../src/shared/coding-opus'
import type { DetectedCli } from '../../src/renderer/src/lib/coding-opus-playbooks/cliDetection'
import type { RateLimitState } from '../../src/shared/rate-limit-types'
import type { CodingOpusApi } from './skill-server-api'

declare global {
  interface Window {
    /**
     * Installed by installSkillServerApi before the editor renders. The shared editor code also
     * checks for desktop-only pieces (account management through the app, native rate limits);
     * the standalone page never installs `rateLimits`, and `manageAccounts` stays optional there.
     */
    api: {
      codingOpus?: Omit<CodingOpusApi, 'manageAccounts'> &
        Partial<Pick<CodingOpusApi, 'manageAccounts'>> & {
          readPlaybooks?(): Promise<CodingOpusPlaybooks>
          savePlaybooks?(text: string): Promise<CodingOpusPlaybooksSaveResult>
          modelCatalog?(): Promise<CodingOpusModelCatalogResult>
          detectClis?(): Promise<{ ok: false; error: string } | { ok: true; clis: DetectedCli[] }>
          generatePlaybook?(request: CodingOpusGenerationRequest): Promise<CodingOpusCommandResult<CodingOpusGeneratedPlaybook>>
        }
      rateLimits?: { get(): Promise<RateLimitState>; refresh(): Promise<RateLimitState> }
    }
  }
}

export {}
