import axios from 'axios'
import type { LayoutDto, SharedAreaDto } from './designer-contracts.ts'
import { httpClient } from '../../api/http-client.ts'
import type {
  ActivationDto, ActivationRequest, ContentItemDto, ContentPageDto, ContentRevisionDto,
  ContentValueDto, CreateContentRequest, CreateRevisionRequest, ModelSchemaDto,
  ModelSummaryDto, ModelVersionDto, StaticInstanceDto,
} from './contracts.ts'

const pageSize = 50
const batchSize = 50
const maxGraphNodes = 5_000

export async function listContentItems(after?: string, signal?: AbortSignal, sitesOnly = false) {
  return (await httpClient.get<ContentPageDto<ContentItemDto>>('/content/items', { params: { after, limit: pageSize, sitesOnly }, signal })).data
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

export async function listStaticInstances(publicId: string, version: string, code: string | undefined, signal?: AbortSignal, includeDrafts = false) {
  return (await httpClient.get<StaticInstanceDto[]>(`/content/models/${encodeURIComponent(publicId)}/static`, {
    params: { version, code, includeDrafts }, signal,
  })).data
}

export async function listSharedAreas(modelVersionId: string, signal?: AbortSignal) {
  return (await httpClient.get<SharedAreaDto[]>(`/content/model-versions/${encodeURIComponent(modelVersionId)}/shared-areas`, { signal })).data
}

export async function loadContentGraph(publicId: string, rootValueId: string, signal?: AbortSignal, layout?: LayoutDto | null): Promise<ReadonlyMap<string, ContentValueDto>> {
  const values = new Map<string, ContentValueDto>()
  const pending = new Set([rootValueId])
  const areas = [...(layout?.areas ?? [])]
  for (const area of areas) {
    for (const block of area.blocks) {
      pending.add(block.contentValueId)
      if (block.settingsValueId) pending.add(block.settingsValueId)
      areas.push(...block.areas)
    }
  }
  if (pending.size > maxGraphNodes) throw new Error('В объекте слишком много блоков. Откройте более раннюю версию.')
  const discovered = new Set(pending)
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
        if (discovered.size > maxGraphNodes) throw new Error('Объект превышает допустимый размер редактора.')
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
    if (error.response?.status === 409) {
      const title = error.response.data?.title
      if (typeof title === 'string' && /домен|виджет|экземпляр|страниц/i.test(title)) return title
      return 'Версии изменились на сервере. Проверьте последнюю версию и повторите действие.'
    }
    if (error.response?.status === 400) {
      const title = error.response.data?.title
      return typeof title === 'string' && /^[А-ЯЁ]/.test(title) ? title : 'Данные не соответствуют схеме. Проверьте значения полей и размещение блоков.'
    }
    if (error.response?.status === 404) return 'Объект или версия не найдены.'
    if (error.response?.status === 413) return 'Превышен допустимый размер данных.'
    return 'Не удалось подключиться к серверу.'
  }
  return error instanceof Error ? error.message : 'Не удалось загрузить данные.'
}
