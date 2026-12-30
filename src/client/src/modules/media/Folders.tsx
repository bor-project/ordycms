import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ChevronRightIcon, FolderIcon } from '../../ui/icons.tsx'
import { mediaError, mediaFolders, moveFile, removeFolder, saveFolder } from './api.ts'
import { folderIndex, folderNameIssue } from './model.ts'
import type { Folder, Media } from './model.ts'
import { MediaDialog } from './Library.tsx'

export function FolderPath({ path, open }: { path: Folder[]; open: (id: string | null) => void }) {
  return <nav className="media-path" aria-label="Путь к папке">
    <button type="button" onClick={() => open(null)} aria-current={!path.length ? 'location' : undefined}>
      <FolderIcon />Корень
    </button>
    {path.map((folder, i) => <span key={folder.publicId}>
      <ChevronRightIcon />
      <button type="button" onClick={() => open(folder.publicId)} title={folder.name}
        aria-current={i === path.length - 1 ? 'location' : undefined}>{folder.name}</button>
    </span>)}
  </nav>
}

type Target =
  | { action: 'create'; parentId: string | null }
  | { action: 'edit'; folder: Folder }
  | { action: 'move'; item: Media }

export function FolderDialog({ target, close, created }: {
  target: Target
  close: () => void
  created?: (parentId: string | null) => void
}) {
  const client = useQueryClient()
  const folders = useQuery(mediaFolders)
  const folder = target.action === 'edit' ? target.folder : undefined
  const item = target.action === 'move' ? target.item : undefined
  const parent = target.action === 'create' ? target.parentId : folder?.parentId ?? item?.folderId ?? null
  const [name, setName] = useState(folder?.name ?? '')
  const [destination, setDestination] = useState(parent)
  const [remove, setRemove] = useState(false)
  const choices = folderIndex(folders.data ?? []).destinations(folder?.publicId)
  const invalid = item || remove ? '' : folderNameIssue(name)
  const missing = !!destination && !choices.some(option => option.id === destination)
  const unchanged = parent === destination && (!!item || folder?.name === name.trim())
  const action = remove ? 'Удалить' : item ? 'Переместить' : folder ? 'Сохранить' : 'Создать'
  const title = remove ? 'Удалить папку «' + folder?.name + '»?' : item ? 'Переместить «' + item.name + '»'
    : folder ? 'Изменить папку' : 'Новая папка'
  const mutation = useMutation({
    mutationFn: async () => {
      if (item) await moveFile(item, destination)
      else if (remove && folder) await removeFolder(folder)
      else await saveFolder(name, destination, folder)
    },
    onSuccess: async () => {
      await client.invalidateQueries({ queryKey: ['media'] })
      close()
      if (target.action === 'create') created?.(destination)
    },
  })
  const busy = mutation.isPending
  const disabled = busy || (!remove && !!(invalid || unchanged || !folders.data || missing))
  function confirm(value: boolean) {
    mutation.reset()
    setRemove(value)
  }
  return <MediaDialog compact title={title} close={close} busy={busy}>
    <form className="field-stack" onSubmit={event => {
      event.preventDefault()
      event.stopPropagation()
      if (!disabled) mutation.mutate()
    }}>
      {!remove && <>
        {!item && <label>Название папки
          <input value={name} onChange={event => setName(event.target.value)} required maxLength={160} disabled={busy} />
        </label>}
        {invalid && name && <p role="alert">{invalid}</p>}
        <label>{item ? 'Папка' : 'Родительская папка'}
          <select value={destination ?? ''} disabled={busy || !folders.data}
            onChange={event => setDestination(event.target.value || null)}>
            <option value="">Корень</option>
            {missing && <option value={destination} disabled>Папка недоступна</option>}
            {choices.map(option => <option key={option.id} value={option.id}>{option.label}</option>)}
          </select>
        </label>
        {folders.isError && <p role="alert">{mediaError(folders.error)} <button type="button"
          onClick={() => folders.refetch()}>Повторить</button></p>}
      </>}
      {mutation.isError && <p role="alert">{mediaError(mutation.error)}</p>}
      <footer className="media-actions">
        {folder && !remove && <button type="button" className="field-button media-remove"
          disabled={busy} onClick={() => confirm(true)}>Удалить</button>}
        <button type="button" className="field-button" disabled={busy}
          onClick={remove ? () => confirm(false) : close}>Отмена</button>
        <button type="submit" className={remove ? 'field-button media-remove' : 'field-button primary'}
          disabled={disabled}>{action}</button>
      </footer>
    </form>
  </MediaDialog>
}
