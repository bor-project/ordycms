import type { WidgetCondition } from '../widgets/contracts.ts'

export interface PageSlot {
  code: string
  label: string
  publicId: string
  version: string
  width: number
  typeCode?: string | null
  conditions?: WidgetCondition[] | null
}

export interface PageDefinition {
  code: string
  name: string
  slots: PageSlot[]
}

export interface PageSummary extends PageDefinition {
  publicId: string
  latestVersion: string
  activeVersion: string | null
  activeName: string | null
  activeSequence: string
  activeSlots: PageSlot[] | null
}
