import { useEffect, useState } from 'react'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { mediaError, publishMedia, saveMedia } from './api.ts'
import type { Media, MediaLimits, Upload } from './model.ts'
import { ChooseFile, MediaDialog, Preview } from './Library.tsx'

interface FormProps {
  basis?: Media
  upload?: Upload
  limits?: MediaLimits
  done: (saved: Media) => void
  cancel?: () => void
  lock?: (busy: boolean) => void
  onDirty?: (changed: boolean) => void
  disabled?: boolean
}

export function MediaForm({ basis, upload, limits, done, cancel, lock, onDirty, disabled }: FormProps) {
  const cache = useQueryClient()
  const [file, setFile] = useState(upload?.file)
  const [name, setName] = useState(basis?.name ?? upload?.file.name.replace(/\.[^.]+$/, '').slice(0, 160) ?? '')
  const [alt, setAlt] = useState(basis?.alt ?? '')
  const [draft, setDraft] = useState<Media>()
  const changed = !!file || name.trim() !== basis?.name || alt.trim() !== (basis?.alt ?? '')
  useEffect(() => onDirty?.(changed), [onDirty, changed])
  const save = useMutation({
    mutationFn: async () => {
      const result = draft ?? await saveMedia({ name, alt, folderId: upload?.folderId }, file, basis)
      if (!limits) return result
      setDraft(result)
      return publishMedia(result)
    },
    onMutate: () => lock?.(true),
    onSuccess: async result => {
      if (basis) await cache.invalidateQueries({ queryKey: ['media', basis.publicId, 'versions'] })
      done(result)
    },
    onSettled: () => {
      lock?.(false)
      void cache.invalidateQueries({ queryKey: ['media'] })
    },
  })
  const locked = disabled || save.isPending || !!draft
  return <form className="media-form" onSubmit={event => {
    event.preventDefault()
    event.stopPropagation()
    if (changed && name.trim() && !save.isPending && !disabled) save.mutate()
  }}>
    <div className="field-split">
      <Preview file={file} item={basis} />
      <div className="field-stack">
        <label>Название<input value={name} onChange={event => setName(event.target.value)}
          disabled={locked} required maxLength={160} /></label>
        <label>Альтернативный текст<textarea value={alt} onChange={event => setAlt(event.target.value)}
          disabled={locked} maxLength={500} rows={3} /></label>
        <div className="field-actions">
          <ChooseFile limits={limits} change={setFile} disabled={locked} label="Заменить файл" />
          {file && basis && <button className="field-link" type="button" disabled={locked} onClick={() => setFile(undefined)}>
            Отменить замену
          </button>}
        </div>
      </div>
    </div>
    {save.isError && <p role="alert">
      {draft ? 'Черновик сохранён в медиатеке. ' : ''}{mediaError(save.error)}
    </p>}
    <footer className={basis ? 'field-actions' : 'media-actions'}>
      {basis && <button className="field-button" type="button" disabled={!changed || locked} onClick={() => {
        setName(basis.name)
        setAlt(basis.alt)
        setFile(undefined)
        save.reset()
      }}>Сбросить</button>}
      {cancel && <button type="button" className="field-button" disabled={save.isPending} onClick={cancel}>Отмена</button>}
      <button className="field-button primary" type="submit" disabled={!changed || !name.trim() || save.isPending || disabled}>
        {save.isPending ? 'Сохранение…' : basis ? 'Сохранить версию' : limits ? 'Опубликовать и выбрать' : 'Сохранить черновик'}
      </button>
    </footer>
  </form>
}

export function UploadDialog({ upload, limits, done, close }: {
  upload: Upload
  limits?: MediaLimits
  done: (item: Media) => void
  close: () => void
}) {
  const [busy, setBusy] = useState(false)
  return <MediaDialog title="Новый файл" close={close} busy={busy}>
    <MediaForm upload={upload} limits={limits} done={done} cancel={close} lock={setBusy} />
  </MediaDialog>
}
