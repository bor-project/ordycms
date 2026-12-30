import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { CloseIcon } from '../../ui/icons.tsx'
import { fileUrl, mediaError, publishedMedia } from './api.ts'
import { maximum, selectFile, sizeLabel } from './model.ts'
import type { Media, MediaLimits, Upload } from './model.ts'
import { Gallery } from './Gallery.tsx'
import { MediaDialog, Thumbnail } from './Library.tsx'
import { UploadDialog } from './MediaForm.tsx'

interface PickerProps {
  field: MediaLimits & { name: string }
  values: string[]
  disabled?: boolean
  change: (ids: string[]) => void
}

function SelectedFile({ id }: { id: string }) {
  const { data, isError, error } = useQuery(publishedMedia(id))
  if (isError) return <p role="alert">{mediaError(error)}</p>
  if (!data) return <p role="status">Загрузка…</p>
  return <a className="media-selected-file" href={fileUrl(data.url)} target="_blank" rel="noopener noreferrer">
    <Thumbnail item={data} />
    <span><strong>{data.name}</strong><small>{data.fileName} · {sizeLabel(data.size)}</small></span>
  </a>
}

function PickDialog({ field, values, change, close }: PickerProps & { close: () => void }) {
  const [picked, setPicked] = useState(values)
  const [upload, setUpload] = useState<Upload>()
  const max = maximum(field)
  const min = Math.max(Number(field.manyMin || 0), field.required ? 1 : 0)
  const valid = (!field.required && !picked.length) || (picked.length >= min && picked.length <= max)
  const select = (item: Media) => setPicked(current => selectFile(current, item.publicId, field))
  return <MediaDialog title={field.name} close={close}>
    <Gallery add={setUpload} limits={field} selected={picked} choose={select} />
    <footer className="media-actions">
      <button className="field-button" type="button" onClick={close}>Отмена</button>
      <button className="field-button primary" type="button" disabled={!valid} onClick={() => change(picked)}>
        Выбрать
      </button>
    </footer>
    {upload && <UploadDialog upload={upload} limits={field} close={() => setUpload(undefined)} done={saved => {
      setUpload(undefined)
      if (field.many) select(saved)
      else change([saved.publicId])
    }} />}
  </MediaDialog>
}

export default function MediaPicker({ field, values, disabled, change }: PickerProps) {
  const [open, setOpen] = useState(false)
  function move(index: number, target: number) {
    const next = values.toSpliced(index, 1)
    next.splice(target, 0, values[index])
    change(next)
  }
  return <div className="media-picker">
    {values.map((id, index) => <div key={id + ":" + index} className="media-selected">
      <SelectedFile id={id} />
      <div className="media-tools">
        {field.many && field.sortable && <>
          <button type="button" className="field-icon" disabled={disabled || index === 0}
            aria-label={'Переместить файл ' + (index + 1) + ' выше'} onClick={() => move(index, index - 1)}>↑</button>
          <button type="button" className="field-icon" disabled={disabled || index === values.length - 1}
            aria-label={'Переместить файл ' + (index + 1) + ' ниже'} onClick={() => move(index, index + 1)}>↓</button>
        </>}
        <button type="button" className="field-icon" disabled={disabled}
          aria-label={'Убрать файл ' + (index + 1)} onClick={() => change(values.toSpliced(index, 1))}><CloseIcon /></button>
      </div>
    </div>)}
    <button className="field-button" type="button" data-content-control disabled={disabled}
      aria-label={'Выбрать файлы для поля «' + field.name + '»'} onClick={() => setOpen(true)}>
      {values.length ? field.many ? 'Изменить выбор' : 'Заменить' : 'Выбрать'}
    </button>
    {open && <PickDialog field={field} values={values} close={() => setOpen(false)}
      change={ids => { change(ids); setOpen(false) }} />}
  </div>
}
