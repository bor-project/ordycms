import type { FieldDefinition } from '../fields/contracts.ts'

export interface WidgetMember {
  publicId: string
  version: string
  definition: FieldDefinition
}

export interface WidgetCondition {
  source: string
  value: string
  field: string
  effect: 'show' | 'hide' | 'require'
}

export interface WidgetDefinition {
  code: string
  conditions: WidgetCondition[]
}

export interface WidgetDraft extends WidgetDefinition {
  name: string
  members: WidgetMember[]
}

export interface WidgetSummary {
  publicId: string
  code: string
  name: string
  fieldCount: number
  activeName: string | null
  latestVersion: string
  activeVersion: string | null
  activeSequence: string
}
