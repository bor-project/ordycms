export const categories = {
  image: 'Изображения',
  video: 'Видео',
  audio: 'Аудио',
  document: 'Документы',
}
export type MediaKind = keyof typeof categories
export const kinds = Object.keys(categories) as MediaKind[]

const extensions: Record<MediaKind, string[]> = {
  image: ['jpg', 'jpeg', 'png', 'gif', 'webp'],
  video: ['mp4', 'webm'],
  audio: ['mp3', 'wav'],
  document: ['pdf'],
}

export interface Media {
  publicId: string
  version: string
  latestVersion: string
  publishedVersion: string | null
  sequence: string
  name: string
  alt: string
  fileName: string
  kind: MediaKind
  mimeType: string
  size: number
  createdAt: string
  url: string
  folderId: string | null
  placement: string
}

export interface Folder {
  publicId: string
  parentId: string | null
  name: string
  version: string
}

export interface Upload {
  file: File
  folderId: string | null
}

export function folderIndex(folders: Folder[]) {
  const index = new Map(folders.map(folder => [folder.publicId, folder]))

  function trail(id: string | null) {
    const path: Folder[] = []
    const seen = new Set<string>()
    while (id && !seen.has(id)) {
      const current = index.get(id)
      if (!current) break
      path.unshift(current)
      seen.add(id)
      id = current.parentId
    }
    return path
  }

  function destinations(exclude?: string) {
    return folders.flatMap(folder => {
      const path = trail(folder.publicId)
      if (path.some(part => part.publicId === exclude)) return []
      return [{ id: folder.publicId, label: path.map(part => part.name).join(' / ') }]
    }).sort((a, b) => a.label.localeCompare(b.label, 'ru', { numeric: true }))
  }

  return { trail, destinations }
}

export function folderContents(folders: Folder[], folderId: string | null, search: string) {
  const term = search.trim().toLowerCase()
  const global = !folderId && !!term
  return folders.filter(row => (global || row.parentId === folderId) && row.name.toLowerCase().includes(term))
    .sort((a, b) => a.name.localeCompare(b.name, 'ru', { numeric: true }))
}

export function folderNameIssue(name: string) {
  const clean = name.trim()
  if (!clean) return 'Укажите название папки.'
  if (clean.length > 160) return 'Сократите название папки до 160 символов.'
  if (clean === '.' || clean === '..' || /[\\/]/.test(clean)) return 'Укажите название папки без пути.'
  return ''
}

export function mediaScope(folderId: string | null, search: string) {
  return folderId || (search.trim() ? undefined : 'root')
}

export interface MediaLimits {
  mediaTypes?: string[]
  maxSizeMb?: string
  many?: boolean
  manyMax?: string
  manyMin?: string
  sortable?: boolean
  required?: boolean
}

const imageWidths = { icon: 64, card: 256, preview: 720 }
export type ImageSize = keyof typeof imageWidths

export function imageSources(url: string, size: ImageSize, original = false) {
  if (original) return { src: url }
  const width = imageWidths[size]
  const variant = (pixels: number) => `${url}?width=${pixels}&format=webp&quality=82`
  const src = variant(width)
  return { src, srcSet: `${src} 1x, ${variant(width * 2)} 2x` }
}

export function allowedKinds({ mediaTypes }: MediaLimits) {
  return mediaTypes?.length ? kinds.filter(kind => mediaTypes.includes(kind)) : kinds
}

export function accepts(limits: MediaLimits) {
  return allowedKinds(limits).flatMap(kind => extensions[kind]).map(ext => '.' + ext).join(',')
}

export function fileKind(fileName: string) {
  const ext = fileName.slice(fileName.lastIndexOf('.') + 1).toLowerCase()
  return fileName.includes('.') ? kinds.find(kind => extensions[kind].includes(ext)) : undefined
}

export function fileIssue(file: Pick<File, 'name' | 'size'>, limits: MediaLimits) {
  const kind = fileKind(file.name)
  if (!kind || !allowedKinds(limits).includes(kind)) {
    return 'Формат файла не подходит. Выберите ' + allowedKinds(limits).flatMap(k => extensions[k]).join(', ').toUpperCase() + '.'
  }
  if (file.name.length > 255) return 'Сократите имя файла до 255 символов.'
  if (file.size < 1) return 'Файл пуст. Выберите другой файл.'
  const max = Number(limits.maxSizeMb || 20)
  if (file.size > max * 1_048_576) return 'Файл слишком большой. Выберите файл до ' + max + ' МиБ.'
  return ''
}

export function uploadIssue(files: ArrayLike<Pick<File, 'name' | 'size'>>, limits: MediaLimits) {
  if (files.length !== 1) return 'Выберите один файл для загрузки.'
  return fileIssue(files[0], limits)
}

export function sizeLabel(bytes: number) {
  const unit = bytes >= 1_048_576 ? 1_048_576 : bytes >= 1024 ? 1024 : 1
  const label = unit === 1 ? 'Б' : unit === 1024 ? 'КиБ' : 'МиБ'
  return (bytes / unit).toLocaleString('ru-RU', { maximumFractionDigits: 1 }) + ' ' + label
}

export function canPick(item: Media, limits: MediaLimits) {
  return item.publishedVersion === item.version && allowedKinds(limits).includes(item.kind)
    && item.size <= Number(limits.maxSizeMb || 20) * 1_048_576
}

export function maximum(limits: MediaLimits) {
  return limits.many ? Number(limits.manyMax || Infinity) : 1
}

export function selectFile(selected: string[], id: string, limits: MediaLimits) {
  if (selected.includes(id)) return selected.filter(value => value !== id)
  if (!limits.many) return [id]
  return selected.length < maximum(limits) ? [...selected, id] : selected
}

export function mediaAddress(item?: Media, context?: URLSearchParams) {
  const query = new URLSearchParams(context)
  if (item) {
    query.set('file', item.publicId)
    query.set('version', item.version)
  } else {
    query.delete('file')
    query.delete('version')
  }
  return query.size ? '/media?' + query : '/media'
}

export function publication(item: Media) {
  return { version: item.version === item.publishedVersion ? null : item.version, expectedSequence: item.sequence }
}
