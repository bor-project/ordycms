import type { Designer } from '../designer-contracts.ts'
import type { ScalarKind, ScalarValue, ValueKind } from '../contracts.ts'

export interface SchemaKindDto { code: ValueKind; isScalar: boolean }
export interface SchemaConstraintDefinitionDto { code: string; argumentKind: ScalarKind; applicableKinds: ValueKind[] }
export interface SchemaLimitsDto { maxTypes: number; maxPropertiesPerType: number; maxEnumerationItems: number; maxElements: number; maxPatternLength: number; maxCodeLength: number }
export interface SchemaCatalogDto { kinds: SchemaKindDto[]; constraints: SchemaConstraintDefinitionDto[]; limits: SchemaLimitsDto }
export interface SchemaRuleInput { code: string; value: ScalarValue }
export interface SchemaPropertyInput { code: string; valueTypeCode: string; isRequired: boolean; constraints?: SchemaRuleInput[] }
export interface SchemaTypeInput { code: string; kind: ValueKind; itemTypeCode?: string | null; properties?: SchemaPropertyInput[]; constraints?: SchemaRuleInput[]; enumeration?: ScalarValue[] | null }
export interface CreateSchemaRequest { code: string; types: SchemaTypeInput[]; designer?: Designer | null }
export interface CreateSchemaVersionRequest { baseVersion: string; expectedLatestVersion: string; types: SchemaTypeInput[]; designer?: Designer | null }

export interface SchemaRuleDraft { key: string; code: string; value: ScalarValue }
export interface SchemaPropertyDraft { key: string; code: string; typeKey: string; isRequired: boolean; constraints: SchemaRuleDraft[] }
export interface SchemaTypeDraft { key: string; code: string; kind: ValueKind; itemTypeKey: string | null; properties: SchemaPropertyDraft[]; constraints: SchemaRuleDraft[]; enumeration: ScalarValue[] | null }
export interface SchemaDraft { code: string; types: SchemaTypeDraft[]; designer?: Designer | null }
export interface SchemaIssue { path: string; message: string }
