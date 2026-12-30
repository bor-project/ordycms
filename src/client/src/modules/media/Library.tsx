import { useCallback, useEffect, useRef, useState } from 'react'
import type { ReactNode } from 'react'
import { createPortal } from 'react-dom'
import { CloseIcon } from '../../ui/icons.tsx'
import { fileUrl } from './api.ts'
import { useFileChoice } from './useFileChoice.tsx'
import { fileKind, imageSources, sizeLabel } from './model.ts'
import type { ImageSize, Media, MediaLimits } from './model.ts'
import '../content/fields/fields.css'
import './media.css'

interface DialogProps {
  title: string
  close: () => void
  busy?: boolean
  compact?: boolean
  children: ReactNode
}

export function MediaDialog({ title, children, close, busy, compact }: DialogProps) {
  const ref = useRef<HTMLDialogElement>(null)
  useEffect(() => {
    const dialog = ref.current!
    dialog.showModal()
    return () => dialog.close()
  }, [])
  return createPortal(<dialog ref={ref} className="media-dialog" data-compact={compact} aria-label={title} aria-busy={busy}
    onCancel={event => { event.preventDefault(); event.stopPropagation(); if (!busy) close() }}>
    <div className="fields media-modal">
      <header className="field-line">
        <h2>{title}</h2>
        <button className="field-icon" type="button" aria-label="Закрыть" onClick={close} disabled={busy}><CloseIcon /></button>
      </header>
      {children}
    </div>
  </dialog>, document.body)
}

export function ChooseFile({ limits, change, label, disabled }: {
  limits?: MediaLimits
  change: (file: File) => void
  label: string
  disabled?: boolean
}) {
  const file = useFileChoice(change, limits)
  return <>
    {file.control}
    <button className="field-button" type="button" disabled={disabled} onClick={file.open}>{label}</button>
    {file.error}
  </>
}

function StoredImage({ item, size }: { item: Media; size: ImageSize }) {
  const [failures, setFailures] = useState(0)
  if (item.kind !== 'image' || failures >= 2) {
    return <span className="media-format">{item.fileName.split('.').at(-1)?.toUpperCase()}</span>
  }
  const sources = imageSources(fileUrl(item.url), size, failures === 1)
  const preview = size === 'preview'
  return <img {...sources} loading={preview ? 'eager' : 'lazy'} alt={preview ? item.alt : ''}
    onError={() => setFailures(failures + 1)} />
}

export function Thumbnail({ item, size = 'icon' }: { item: Media; size?: 'icon' | 'card' }) {
  return <span className="media-thumb">
    <StoredImage key={`${item.publicId}:${item.version}`} item={item} size={size} />
  </span>
}

export function Preview({ file, item }: { file?: File; item?: Media }) {
  const attach = useCallback((target: HTMLMediaElement | HTMLImageElement | HTMLAnchorElement | null) => {
    if (!target || !file) return
    const url = URL.createObjectURL(file)
    if (target instanceof HTMLAnchorElement) target.href = url
    else target.src = url
    return () => URL.revokeObjectURL(url)
  }, [file])
  const kind = file ? fileKind(file.name) : item?.kind
  const src = file || !item ? undefined : fileUrl(item.url)
  const name = file?.name ?? item?.fileName
  return <section className="media-preview">
    <div className="media-stage">
      {kind === 'image' && item && !file ? <StoredImage key={`${item.publicId}:${item.version}`} item={item} size="preview" />
        : kind === 'image' ? <img ref={attach} alt={item?.alt || ''} />
        : kind === 'video' ? <video ref={attach} src={src} controls preload="metadata" />
        : kind === 'audio' ? <audio ref={attach} src={src} controls preload="metadata" />
        : <span className="media-format">PDF</span>}
    </div>
    <div className="field-line">
      {file || src ? <a ref={attach} href={src} className="field-link" target="_blank" rel="noopener noreferrer" download={name}>{name}</a> : name}
      <small>{sizeLabel(file?.size ?? item?.size ?? 0)}</small>
    </div>
  </section>
}
