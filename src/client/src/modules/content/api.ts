import axios from 'axios'
import { httpClient } from '../../api/http-client.ts'
import type {
  ActivationDto, ActivationRequest, ContentItemDto, ContentPageDto, ContentRevisionDto,
  ContentValueDto, CreateContentRequest, CreateRevisionRequest, ModelSchemaDto,
  ModelSummaryDto, ModelVersionDto,
} from './contracts.ts'

const pageSize = 50
const batchSize = 50
const maxGraphNodes = 5_000

export async function listContentItems(after?: string, signal?: AbortSignal) {
  return (await httpClient.get<ContentPageDto<ContentItemDto>>('/content/items', { params: { after, limit: pageSize }, signal })).data
}

export async function getContentItem(publicId: string, signal?: AbortSignal) {
  return (await httpClient.get<ContentItemDto>(`/content/items/${encodeURIComponent(publicId)}`, { signal })).data
}

export async function listModels(after?: string, signal?: AbortSignal) {
  return (await httpClient.get<ContentPageDto<ModelSummaryDto>>('/content/models', { params: { after, limit: pageSize }, signal })).data
}

export async function listModelVersions(publicId: string, before?: string, signal?: AbortSignal) {
  return (await httpClient.get<ContentPageDto<ModelVersionDto>>(`/content/models/${encodeURIComponent(publicId)}/versions`, { params: { before, limit: pageSize }, signal })).data
}

export async function getSchema(id: string, signal?: AbortSignal) {
  return (await httpClient.get<ModelSchemaDto>(`/content/model-versions/${encodeURIComponent(id)}`, { signal })).data
}

export async function listContentRevisions(publicId: string, before?: string, signal?: AbortSignal) {
  return (await httpClient.get<ContentPageDto<ContentRevisionDto>>(`/content/items/${encodeURIComponent(publicId)}/revisions`, { params: { before, limit: pageSize }, signal })).data
}

export async function getContentRevision(publicId: string, version: string, signal?: AbortSignal) {
  return (await httpClient.get<ContentRevisionDto>(`/content/items/${encodeURIComponent(publicId)}/revisions/${encodeURIComponent(version)}`, { signal })).data
}

export async function loadContentGraph(publicId: string, rootValueId: string, signal?: AbortSignal): Promise<ReadonlyMap<string, ContentValueDto>> {
  const values = new Map<string, ContentValueDto>()
  const pending = new Set([rootValueId])
  const discovered = new Set([rootValueId])
  while (pending.size > 0) {
    signal?.throwIfAborted()
    const ids = Array.from(pending).slice(0, batchSize)
    ids.forEach(id => pending.delete(id))
    const response = await httpClient.get<ContentValueDto[]>(`/content/items/${encodeURIComponent(publicId)}/values`, {
      params: { ids: ids.join(',') }, signal,
    })
    if (response.data.length !== ids.length || new Set(response.data.map(node => node.id)).size !== ids.length
      || response.data.some(node => !ids.includes(node.id))) {
      throw new Error('Сервер вернул неполный набор значений.')
    }
    for (const node of response.data) {
      values.set(node.id, node)
      for (const child of [...node.properties.map(member => member.valueId), ...node.items.map(item => item.valueId)]) {
        if (discovered.has(child)) continue
        discovered.add(child)
        if (discovered.size > maxGraphNodes) throw new Error('Материал превышает допустимый размер редактора.')
        pending.add(child)
      }
    }
  }
  return values
}

export async function createContent(request: CreateContentRequest) {
  return (await httpClient.post<ContentRevisionDto>('/content/items', request)).data
}

export async function createContentRevision(publicId: string, request: CreateRevisionRequest) {
  return (await httpClient.post<ContentRevisionDto>(`/content/items/${encodeURIComponent(publicId)}/revisions`, request)).data
}

export async function activateContent(publicId: string, request: ActivationRequest) {
  return (await httpClient.post<ActivationDto>(`/content/items/${encodeURIComponent(publicId)}/activations`, request)).data
}

export async function activateModel(publicId: string, request: ActivationRequest) {
  return (await httpClient.post<ActivationDto>(`/content/models/${encodeURIComponent(publicId)}/activations`, request)).data
}

export function isContentConflict(error: unknown): boolean {
  return axios.isAxiosError(error) && error.response?.status === 409
}

export function contentErrorMessage(error: unknown): string {
  if (axios.isAxiosError(error)) {
    if (error.response?.status === 409) return 'Данные изменились на сервере.'
    if (error.response?.status === 400) return 'Данные не соответствуют выбранной схеме.'
    if (error.response?.status === 404) return 'Материал или версия не найдены.'
    if (error.response?.status === 413) return 'Превышен допустимый размер данных.'
    return 'Не удалось подключиться к серверу.'
  }
  return error instanceof Error ? error.message : 'Не удалось загрузить данные.'
}
