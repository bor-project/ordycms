import type { FieldDefinition } from './fields/contracts.ts'
import type { Designer, LayoutDto, LayoutInput } from './designer-contracts.ts'

export type Id = string
export type ScalarKind = 'text' | 'integer' | 'decimal' | 'boolean' | 'timestamp' | 'uuid' | 'binary'
export type ValueKind = ScalarKind | 'object' | 'array'
export type ScalarValue = string | boolean

export interface ContentPageDto<T> { items: T[]; nextCursor: string | null }
export interface ModelSummaryDto { id: Id; publicId: string; code: string; latestVersion: string | null; activeVersion: string | null; activeSequence: string }
export interface ModelVersionDto { id: Id; version: string; createdAt: string }
export interface ModelSchemaDto { id: Id; modelPublicId: string; version: string; types: TypeSchemaDto[]; designer?: Designer | null }
export interface TypeSchemaDto { id: Id; code: string; kind: ValueKind; properties: PropertySchemaDto[]; itemTypeId: Id | null; constraints: ConstraintDto[]; enumeration: LiteralDto[] | null }
export interface PropertySchemaDto { field?: FieldDefinition; id: Id; code: string; typeDefinitionId: Id; isRequired: boolean; constraints: ConstraintDto[] }
export interface ConstraintDto { code: string; argument: LiteralDto }
export interface LiteralDto { kind: ScalarKind; value: ScalarValue }
export interface StaticInstanceDto { publicId: string; name: string; version: string; rootValueId: Id; isPublished: boolean }
export interface ContentItemDto { isStatic?: boolean; siteName?: string | null; domain?: string | null; name?: string | null; sharedType?: string | null; id: Id; publicId: string; latestVersion: string | null; activeVersion: string | null; activeSequence: string }
export interface ContentRevisionDto { isStatic?: boolean; id: Id; contentPublicId: string; version: string; modelVersionId: Id; typeDefinitionId: Id; rootValueId: Id; createdAt: string; layout?: LayoutDto | null }
export interface ContentValueDto { instancePublicId?: string | null; instance?: StaticInstanceDto | null; id: Id; typeDefinitionId: Id; literal: LiteralDto | null; properties: ObjectMemberDto[]; items: ArrayItemDto[] }
export interface ObjectMemberDto { propertyDefinitionId: Id; code: string; valueId: Id }
export interface ArrayItemDto { position: number; valueId: Id }
export interface ContentValueInput { makeStatic?: boolean; instancePublicId?: string | null; value?: ScalarValue; properties?: Record<string, ContentValueInput>; items?: ContentValueInput[]; reuseValueId?: Id }
export interface CreateContentRequest { isStatic?: boolean; modelVersionId: Id; typeDefinitionId: Id; root: ContentValueInput; layout?: LayoutInput | null }
export interface ContentReplacement { path: string; value: ContentValueInput }
export interface CreateRevisionRequest { isStatic?: boolean; baseVersion: string; expectedLatestVersion: string; changes: ContentReplacement[]; layout?: LayoutInput | null }
export interface ActivationRequest { version: string | null; expectedSequence: string }
export interface ActivationDto { id: Id; sequence: string; version: string | null; createdAt: string }
export interface ProblemDetails { status?: number; title?: string; detail?: string }

interface DraftBase { typeId: Id; sourceId?: Id; origin?: DraftNode }
export interface ScalarDraft extends DraftBase { kind: ScalarKind; value: ScalarValue }
export interface ObjectDraft extends DraftBase {
  makeStatic?: boolean
  kind: 'object'
  properties: Readonly<Record<string, DraftNode>>
  instanceRef?: { publicId: string; published: StaticInstanceDto | null; local?: ObjectDraft }
}
export interface ArrayDraft extends DraftBase { kind: 'array'; items: readonly DraftNode[] }
export type DraftNode = ScalarDraft | ObjectDraft | ArrayDraft
export interface DraftIssue { path: string; message: string }
