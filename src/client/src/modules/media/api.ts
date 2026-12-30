import axios from 'axios'
import { httpClient } from '../../api/http-client.ts'
import type { Folder, Media } from './model.ts'
import { publication } from './model.ts'

interface MediaList { items: Media[]; hasMore: boolean }
interface Usage { publicId: string; version: string; name: string }
interface Filter { folder?: string; search: string; kind?: string; maxSizeMb?: string; publishedOnly: boolean }

export function mediaError(error: unknown): string {
  if (axios.isAxiosError(error)) {
    const data = error.response?.data
    for (const message of [data?.detail, data?.title]) {
      if (typeof message === 'string' && /^[А-ЯЁ]/.test(message)) return message
    }
    switch (error.response?.status) {
      case 400: case 415: return 'Файл или его описание не подходят. Проверьте формат, размер и название.'
      case 404: return 'Файл недоступен. Выберите другой файл в медиатеке.'
      case 409: return 'Состояние файла изменилось. Обновите страницу и повторите действие.'
      case 413: return 'Файл слишком большой. Выберите файл до 20 МиБ.'
    }
  }
  return 'Не удалось получить ответ от сервера. Проверьте подключение и повторите действие.'
}

function resource(id: string) {
  return '/media/' + encodeURIComponent(id)
}

export function fileUrl(url: string) {
  return url.startsWith('/api/') ? httpClient.getUri({ url: url.slice(4) }) : url
}

export const mediaFolders = {
  queryKey: ['media', 'folders'],
  queryFn: async ({ signal }: { signal: AbortSignal }) =>
    (await httpClient.get<Folder[]>('/media/folders', { signal })).data,
}

export async function saveFolder(name: string, parentId: string | null, folder?: Folder) {
  const path = folder ? '/media/folders/' + folder.publicId + '/versions' : '/media/folders'
  const body = { name: name.trim(), parentId, expectedVersion: folder?.version }
  return (await httpClient.post<Folder>(path, body)).data
}

export async function removeFolder(folder: Folder) {
  const body = { expectedVersion: folder.version }
  await httpClient.post('/media/folders/' + folder.publicId + '/removals', body)
}

export async function moveFile(item: Media, folderId: string | null) {
  const body = { folderId, expectedPlacement: item.placement }
  await httpClient.post(resource(item.publicId) + '/placements', body)
}

export function mediaList(filter: Filter) {
  return {
    queryKey: ['media', 'list', filter],
    initialPageParam: 0,
    getNextPageParam: (page: MediaList, _: MediaList[], offset: number) =>
      page.hasMore && page.items.length ? offset + page.items.length : undefined,
    queryFn: async ({ signal, pageParam }: { signal: AbortSignal; pageParam: number }) => {
      const params = { ...filter, offset: pageParam, limit: 48 }
      return (await httpClient.get<MediaList>('/media', { signal, params })).data
    },
  }
}

export function mediaVersions(id: string) {
  return {
    queryKey: ['media', id, 'versions'],
    queryFn: async ({ signal }: { signal: AbortSignal }) =>
      (await httpClient.get<Media[]>(resource(id) + '/versions', { signal })).data,
  }
}

export function publishedMedia(id: string) {
  return {
    queryKey: ['media', id, 'published'],
    retry: false,
    queryFn: async ({ signal }: { signal: AbortSignal }) =>
      (await httpClient.get<Media>(resource(id) + '/published', { signal })).data,
  }
}

export function mediaUsages(id: string) {
  return {
    queryKey: ['media', id, 'usages'],
    queryFn: async ({ signal }: { signal: AbortSignal }) =>
      (await httpClient.get<Usage[]>(resource(id) + '/usages', { signal })).data,
  }
}

export interface Metadata {
  name: string
  alt: string
  folderId?: string | null
}

export async function saveMedia(meta: Metadata, file?: File, basis?: Media) {
  const body = new FormData()
  if (file) body.set('file', file)
  body.set('name', meta.name.trim())
  body.set('alt', meta.alt.trim())
  if (!basis && meta.folderId) body.set('folderId', meta.folderId)
  if (basis) {
    body.set('baseVersion', basis.version)
    body.set('expectedLatestVersion', basis.latestVersion)
  }
  const path = basis ? resource(basis.publicId) + '/versions' : '/media'
  return (await httpClient.post<Media>(path, body, { timeout: 120_000 })).data
}

export async function publishMedia(item: Media) {
  return (await httpClient.post<Media>(resource(item.publicId) + '/publication', publication(item))).data
}

export async function removeMedia(item: Media) {
  const body = { expectedLatestVersion: item.latestVersion, expectedSequence: item.sequence }
  await httpClient.post(resource(item.publicId) + '/removals', body)
}
