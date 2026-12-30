import type { ContentValueInput, Id, ScalarKind } from './contracts.ts'

export interface Designer {
  blueprint?: import('./builder/contracts.ts').Blueprint | null
  site?: import('./site-builder/contracts.ts').SiteDefinition | null
  page?: import('./page-builder/contracts.ts').PageDefinition | null
  widget?: import('./widgets/contracts.ts').WidgetDefinition | null
  types: FormType[]
  editors: FieldEditor[]
  blocks: BlockType[]
  areas: AreaType[]
}
export interface FormType {
  code: string
  label: string
  role: 'document' | 'element' | 'composition'
  compositions: string[]
  children: string[]
  tabs: FormTab[]
}
export interface FormTab { label: string; groups: FormGroup[] }
export interface FormGroup { label: string; fields: FormField[] }
export interface FormField { fieldRef?: { publicId: string; version: string } | null; code: string; label: string; editor?: string | null; areaType?: string | null }
export interface FieldEditor { code: string; label: string; kind: ScalarKind; key: string }
export interface AreaType {
  code: string
  label: string
  mode: 'list' | 'grid'
  columns: number
  min: number
  max: number
  rules: AreaRule[]
}
export interface AreaRule { block?: string | null; group?: string | null; min: number; max: number }
export interface BlockType {
  code: string
  label: string
  group: string
  icon: string
  view?: string | null
  contentType: string
  settingsType?: string | null
  columns?: number
  widths: number[]
  minRows: number
  maxRows: number
  areas: AreaSlot[]
}
export interface AreaSlot { code: string; label: string; areaType: string; width: number; rows: number }
export interface AreaSource { publicId: string; version: string }
export interface LayoutInput { areas: AreaInput[]; sharedType?: string | null; name?: string | null }
export interface AreaInput { code: string; blocks: BlockInput[]; source?: AreaSource | null }
export interface BlockInput {
  occurrenceId: string
  reuseOccurrenceId?: string | null
  block: string
  width: number
  rows: number
  content: ContentValueInput
  settings?: ContentValueInput | null
  areas: AreaInput[]
}
export interface LayoutDto { areas: AreaDto[]; sharedType?: string | null; name?: string | null }
export interface AreaDto {
  code: string
  areaType: string
  columns: number
  blocks: BlockDto[]
  source?: AreaSource | null
  sourceRevisionId?: Id | null
}
export interface BlockDto {
  occurrenceId: string
  block: string
  width: number
  rows: number
  contentValueId: Id
  settingsValueId?: Id | null
  areas: AreaDto[]
}
export interface SharedAreaDto { publicId: string; version: string; name: string; areaType: string; active: boolean }
