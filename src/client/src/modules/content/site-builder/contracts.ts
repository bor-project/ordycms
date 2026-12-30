import type { PageSlot } from '../page-builder/contracts.ts'
import type { VersionSummary } from '../components/type-directory.ts'

export interface SiteNode {
  code: string
  label: string
  publicId: string
  version: string
  parent: string | null
  slug: string
  typeCode?: string | null
  slots?: PageSlot[] | null
}

export interface SiteDefinition {
  code: string
  name: string
  nodes: SiteNode[]
}

export interface SiteSummary extends VersionSummary {
  nodes: SiteNode[]
  activeNodes: SiteNode[] | null
}

export interface SiteInstance {
  publicId: string
  name: string
  domain: string
  version: string
  typeVersion: string
  activeVersion: string | null
}
