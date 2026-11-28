import { httpClient } from '../../../api/http-client.ts'
import type { ModelSchemaDto, ModelSummaryDto } from '../contracts.ts'
import type { CreateSchemaRequest, CreateSchemaVersionRequest, SchemaCatalogDto } from './contracts.ts'

export async function getSchemaCatalog(signal?: AbortSignal) {
  return (await httpClient.get<SchemaCatalogDto>('/content/schema-catalog', { signal })).data
}

export async function getModel(publicId: string, signal?: AbortSignal) {
  return (await httpClient.get<ModelSummaryDto>(`/content/models/${encodeURIComponent(publicId)}`, { signal })).data
}

export async function getSchemaVersion(publicId: string, version: string, signal?: AbortSignal) {
  return (await httpClient.get<ModelSchemaDto>(`/content/models/${encodeURIComponent(publicId)}/versions/${encodeURIComponent(version)}`, { signal })).data
}

export async function createSchema(request: CreateSchemaRequest) {
  return (await httpClient.post<ModelSchemaDto>('/content/models', request)).data
}

export async function createSchemaVersion(publicId: string, request: CreateSchemaVersionRequest) {
  return (await httpClient.post<ModelSchemaDto>(`/content/models/${encodeURIComponent(publicId)}/versions`, request)).data
}
