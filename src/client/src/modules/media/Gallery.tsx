import { useEffect, useState } from 'react'
import type { DragEvent } from 'react'
import { useSearchParams } from 'react-router'
import { useInfiniteQuery, useQuery } from '@tanstack/react-query'
import { FolderIcon, SearchIcon, UploadIcon } from '../../ui/icons.tsx'
import { mediaError, mediaFolders, mediaList } from './api.ts'
import { allowedKinds, canPick, categories, folderContents, folderIndex, maximum, mediaScope, sizeLabel } from './model.ts'
import type { Folder, Media, MediaLimits, Upload } from './model.ts'
import { useFileChoice } from './useFileChoice.tsx'
import { Thumbnail } from './Library.tsx'
import { FolderDialog, FolderPath } from './Folders.tsx'

interface GalleryProps {
  add: (upload: Upload) => void
  choose: (item: Media) => void
  limits?: MediaLimits
  selected?: string[]
}

function useFilters(limits?: MediaLimits) {
  const available = allowedKinds(limits ?? {})
  const [params, setParams] = useSearchParams()
  const [local, setLocal] = useState(() => new URLSearchParams())
  const current = limits ? local : params
  const folder = current.get('folder')
  const folderId = folder === 'root' ? null : folder || null
  const text = current.get('q') ?? ''
  const requested = current.get('kind')
  const kind = available.length === 1 ? available[0] : available.find(id => id === requested) ?? ''
  const [search, setSearch] = useState(text.trim())
  useEffect(() => {
    const delay = window.setTimeout(() => setSearch(text.trim()), 250)
    return () => window.clearTimeout(delay)
  }, [text])

  function update(text: string, kind: string, folder = folderId) {
    if (!text) setSearch('')
    const next = new URLSearchParams()
    if (folder) next.set('folder', folder)
    if (text) next.set('q', text)
    if (kind) next.set('kind', kind)
    if (limits) setLocal(next)
    else void setParams(next, { replace: folderId === folder, preventScrollReset: true })
  }

  return { available, text, search, kind, folderId, update }
}

function Filters({ filters }: { filters: ReturnType<typeof useFilters> }) {
  const { available, text, kind, update } = filters
  return <div className="media-filters">
    <div className="media-search">
      <SearchIcon />
      <input type="search" value={text} onChange={event => update(event.target.value, kind)}
        placeholder="Найти файл или папку" aria-label="Найти файл или папку" maxLength={160} />
    </div>
    {available.length > 1 && <div className="media-kind">
      <select value={kind} aria-label="Тип файла" onChange={event => update(text, event.target.value)}>
        <option value="">Все типы</option>
        {available.map(value => <option key={value} value={value}>{categories[value]}</option>)}
      </select>
    </div>}
  </div>
}

export function Gallery({ add, limits, selected = [], choose }: GalleryProps) {
  const filters = useFilters(limits)
  const { available, kind, text, search, folderId, update } = filters
  const folders = useQuery(mediaFolders)
  const tree = folderIndex(folders.data ?? [])
  const path = tree.trail(folderId)
  const missing = !!folderId && folders.isSuccess && !path.length
  const children = folderContents(folders.data ?? [], folderId, search)
  const [dialog, setDialog] = useState<Folder | 'create'>()
  const scope = mediaScope(folderId, search)
  const filter = kind || (limits?.mediaTypes?.length ? available.join(',') : undefined)
  const query = useInfiniteQuery({
    ...mediaList({ folder: scope, search, kind: filter, maxSizeMb: limits?.maxSizeMb || undefined, publishedOnly: !!limits }),
    enabled: !folderId || !!path.length,
  })
  const rows = query.data?.pages.flatMap(page => page.items).filter(item => !limits || canPick(item, limits)) ?? []
  const filtered = !!(text || search || (kind && available.length > 1))
  const empty = query.isSuccess && !rows.length && !children.length && !query.hasNextPage
  const limitReached = limits?.many && selected.length >= maximum(limits)
  const disabled = !!limitReached || (!!folderId && !path.length)
  const file = useFileChoice(file => add({ file, folderId }), limits)
  const [dragging, setDragging] = useState(false)
  function open(id: string | null) {
    file.clear()
    update('', kind, id)
  }
  function dragOver(event: DragEvent) {
    if (!event.dataTransfer.types.includes('Files')) return
    event.preventDefault()
    event.dataTransfer.dropEffect = disabled ? 'none' : 'copy'
    setDragging(!disabled)
  }

  return <>
    <div className="media-gallery" data-dragging={dragging}
      onDragOver={dragOver}
      onDragLeave={event => {
        if (!(event.relatedTarget instanceof Node && event.currentTarget.contains(event.relatedTarget))) setDragging(false)
      }}
      onDrop={event => {
        event.preventDefault()
        setDragging(false)
        if (!disabled && event.dataTransfer.types.includes('Files')) file.select(event.dataTransfer.files)
      }}>
      {file.control}
      <header className="media-toolbar">
        {!limits && <h1>Медиа</h1>}
        <Filters filters={filters} />
        <button type="button" className="field-button" disabled={!folders.data || missing}
          onClick={() => setDialog('create')}><FolderIcon />Новая папка</button>
      </header>
      <FolderPath path={path} open={open} />
      <button type="button" className="media-drop" aria-label="Добавить" disabled={disabled} onClick={file.open}>
        <UploadIcon />
        <span className="media-drop-label">{dragging ? 'Отпустите файл' : 'Перетащите файл сюда'}</span>
        <span className="field-button primary">Добавить</span>
      </button>
      {file.error}
      {folders.isError && <p role="alert">{mediaError(folders.error)} <button type="button"
        onClick={() => folders.refetch()}>Повторить</button></p>}
      {missing && <p role="alert">Папка недоступна. <button type="button" onClick={() => open(null)}>Открыть корень</button></p>}
      {!missing && <div className="media-results" aria-busy={query.isFetching}>
        {!!children.length && <div className="media-grid media-folders">
          {children.map(folder => {
            const label = scope ? folder.name : tree.trail(folder.publicId).map(part => part.name).join(' / ')
            return <div className="media-folder" key={folder.publicId}>
              <button type="button" title={label} onClick={() => open(folder.publicId)}>
                <FolderIcon /><strong>{label}</strong>
              </button>
              {!limits && <button type="button" className="field-icon" aria-label={'Изменить папку «' + label + '»'}
                title="Изменить папку" onClick={() => setDialog(folder)}>•••</button>}
            </div>
          })}
        </div>}
        {query.isError && <p role="alert">{mediaError(query.error)} <button type="button"
          onClick={() => query.refetch()}>Повторить</button></p>}
        {query.isLoading && <div role="status" className="media-placeholder">Загрузка…</div>}
        {empty && (filtered || limits) && <div className="media-placeholder">
          <span role="status">{filtered ? 'Ничего не найдено' : 'Нет опубликованных файлов'}</span>
          {filtered && <button className="field-link" type="button" onClick={() => update('', '')}>Сбросить фильтры</button>}
        </div>}
        <div className="media-grid">
          {rows.map(item => {
            const picked = selected.includes(item.publicId)
            return <button type="button" className="media-card" key={item.publicId} onClick={() => choose(item)}
              aria-pressed={limits ? picked : undefined} disabled={!picked && limitReached} title={item.fileName}>
              <Thumbnail item={item} size="card" />
              <strong>{item.name}</strong>
              <small className="media-meta"><span>{item.fileName.split('.').at(-1)?.toUpperCase()}</span>
                <span>{sizeLabel(item.size)}</span></small>
              {!limits && <small className="media-state" data-published={item.version === item.publishedVersion}>
                {item.version === item.publishedVersion ? 'Опубликовано' : 'Черновик'} v{item.version}
              </small>}
            </button>
          })}
        </div>
        {query.hasNextPage && <button className="field-button" type="button"
          disabled={query.isFetching} onClick={() => query.fetchNextPage()}>Показать ещё</button>}
      </div>}
    </div>
    {dialog && <FolderDialog close={() => setDialog(undefined)} created={open}
      target={dialog === 'create' ? { action: 'create', parentId: folderId } : { action: 'edit', folder: dialog }} />}
  </>
}
