import type { FieldDefinition, FieldKind } from '../fields/contracts.ts'
import type { WidgetCondition } from '../widgets/contracts.ts'

export type BlueprintKind = 'widget' | 'page' | 'site'
export interface Blueprint {
  regions?: RegionRule[]
  allowLayout?: boolean
  isPrivate?: boolean
  allowedParents?: string[]
  kind: BlueprintKind
  code: string
  name: string
  fields: FieldDefinition[]
  conditions?: WidgetCondition[]
  children: ChildRule[]
  min: number
  max: number
}
export interface RegionRule {
  code: string
  name: string
  width: number
  children: ChildRule[]
  min: number
  max: number
}
export interface ChildRule {
  publicId: string
  version: string
  required: boolean
  unique: boolean
  typeCode?: string
  target?: Blueprint
}
export interface BlueprintSummary {
  publicId: string
  code: string
  name: string
  latestVersion: string
  activeVersion: string | null
  activeSequence: string
  activeName: string | null
  children: string[]
  activeChildren: string[]
  isPrivate?: boolean
  allowedParents?: string[]
  activeIsPrivate?: boolean
  activeAllowedParents?: string[]
}
export type FieldSettingKey = Exclude<keyof FieldDefinition, 'kind'>
export type FieldTab = 'basic' | 'additional'
export const fieldEditors = ['text', 'textarea', 'email', 'number', 'checkbox', 'select', 'multiselect', 'date', 'pairs', 'value'] as const
export interface FieldCondition {
  key: FieldSettingKey
  values: string[]
}
export interface FieldChoice {
  value: string
  label: string
  when?: FieldCondition
}
export interface FieldControl {
  key: FieldSettingKey
  label: string
  tab: FieldTab
  order: number
  editor: typeof fieldEditors[number]
  choices?: FieldChoice[]
  min?: number
  max?: number
  group?: string
  when?: FieldCondition
}
export interface FieldType {
  kind: FieldKind
  name: string
  settings: string[]
  controls: FieldControl[]
}
