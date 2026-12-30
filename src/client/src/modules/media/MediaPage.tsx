import { useState } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { PublishButton } from '../content/components/PublishButton.tsx'
import { ChevronRightIcon, FolderIcon } from '../../ui/icons.tsx'
import { mediaError, mediaFolders, mediaUsages, mediaVersions, publishMedia, removeMedia } from './api.ts'
import { folderIndex, mediaAddress } from './model.ts'
import type { Media, Upload } from './model.ts'
import { FolderDialog } from './Folders.tsx'
import { Gallery } from './Gallery.tsx'
import { MediaDialog, Thumbnail } from './Library.tsx'
import { MediaForm, UploadDialog } from './MediaForm.tsx'

function Usages({ id }: { id: string }) {
  const query = useQuery(mediaUsages(id))
  if (query.isError) return <p role="alert">{mediaError(query.error)} <button type="button" onClick={() => query.refetch()}>Повторить</button></p>
  if (!query.data) return <p role="status">Загрузка…</p>
  return query.data.length ? <div className="field-table">
    {query.data.map(usage => {
      const link = '/content?' + new URLSearchParams({ item: usage.publicId, version: usage.version })
      return <Link key={link} to={link} className="field-row media-usage">
        <strong>{usage.name}</strong><small>v{usage.version}</small><ChevronRightIcon />
      </Link>
    })}
  </div> : <p>Пока не используется</p>
}

function Details({ item, versions }: { item: Media; versions: Media[] }) {
  const [tab, select] = useState('Файл')
  const [confirm, setConfirm] = useState(false)
  const [moving, setMoving] = useState(false)
  const [params] = useSearchParams()
  const folders = useQuery(mediaFolders)
  const path = folderIndex(folders.data ?? []).trail(item.folderId)
  const [saving, setSaving] = useState(false)
  const [dirty, setDirty] = useState(false)
  const navigate = useNavigate()
  const client = useQueryClient()
  const mutation = useMutation({
    mutationFn: async (remove: boolean) => {
      if (remove) {
        await removeMedia(item)
        return true
      }
      await publishMedia(item)
      return false
    },
    onSuccess: async removed => {
      if (removed) {
        await navigate(mediaAddress(undefined, params), { replace: true })
        client.removeQueries({ queryKey: ['media', item.publicId] })
      }
      await client.invalidateQueries({ queryKey: ['media'] })
    },
  })
  const published = item.version === item.publishedVersion
  const busy = saving || mutation.isPending
  const failure = mutation.isError && <p role="alert">{mediaError(mutation.error)}</p>
  function dismiss() {
    mutation.reset()
    setConfirm(false)
  }
  return <>
    <div className="field-line">
      <h1>{item.name}</h1>
      <div className="field-actions">
        <small>{published ? 'Опубликовано' : 'Черновик'} v{item.version}</small>
        <PublishButton className="field-button" disabled={busy} dirty={dirty} version={item.version}
          publishedVersion={item.publishedVersion} onChange={() => mutation.mutate(false)} />
      </div>
    </div>
    <div className="field-tabs">
      {['Файл', 'Где используется', 'Версии'].map(label => <button type="button" key={label} disabled={busy}
        aria-pressed={tab === label} onClick={() => select(label)}>{label}</button>)}
    </div>
    {!confirm && failure}
    <section className="field-card" hidden={tab !== 'Файл'}>
      <MediaForm basis={item} done={saved => navigate(mediaAddress(saved, params))} lock={setSaving}
        disabled={mutation.isPending} onDirty={setDirty} />
      <footer className="field-line">
        <div className="media-location">
          {(!item.folderId || path.length > 0) && <Link className="field-link"
            to={item.folderId ? '/media?folder=' + item.folderId : '/media'}>
            <FolderIcon />{['Корень', ...path.map(folder => folder.name)].join(' / ')}
          </Link>}
          <small>{new Date(item.createdAt).toLocaleString('ru-RU')}</small>
        </div>
        <div className="field-actions">
          <button className="field-button" type="button" disabled={busy || dirty}
            onClick={() => setMoving(true)}>Переместить</button>
          <button className="field-button media-remove" type="button" disabled={busy || dirty}
            onClick={() => { mutation.reset(); setConfirm(true) }}>Удалить</button>
        </div>
      </footer>
    </section>
    {tab === 'Где используется' && <Usages id={item.publicId} />}
    {tab === 'Версии' && <div className="field-table">
      {versions.map(version => <Link key={version.version} className="field-row media-version" to={mediaAddress(version, params)}
        aria-current={item.version === version.version ? 'page' : undefined} onClick={() => select('Файл')}>
        <Thumbnail item={version} />
        <div><strong>{version.name}</strong><small>{new Date(version.createdAt).toLocaleString('ru-RU')}</small></div>
        <span>{version.version === item.publishedVersion && 'Опубликовано '}v{version.version}</span><ChevronRightIcon />
      </Link>)}
    </div>}
    {moving && <FolderDialog target={{ action: 'move', item }} close={() => setMoving(false)} />}
    {confirm && <MediaDialog close={dismiss} busy={busy} title={'Удалить «' + item.name + '» со всеми версиями?'}>
      {failure}
      <footer className="media-actions">
        <button className="field-button" type="button" disabled={busy} onClick={dismiss}>Отмена</button>
        <button className="field-button media-remove" type="button" disabled={busy || dirty} onClick={() => mutation.mutate(true)}>Удалить</button>
      </footer>
    </MediaDialog>}
  </>
}

function MediaEditor({ id, version }: { id: string; version: string | null }) {
  const [params] = useSearchParams()
  const query = useQuery(mediaVersions(id))
  const item = query.data?.find(row => row.version === (version ?? row.latestVersion))
  return <section className="fields media-page">
    <Link className="field-link" to={mediaAddress(undefined, params)}>‹ Медиа</Link>
    {query.isError ? <p role="alert">{mediaError(query.error)} <button type="button" onClick={() => query.refetch()}>Повторить</button></p>
      : query.isPending ? <p role="status">Загрузка…</p>
      : !item ? <p role="alert">Версия недоступна. Выберите файл в медиатеке.</p>
      : <Details key={item.publicId + ':' + item.version} item={item} versions={query.data} />}
  </section>
}

export default function MediaPage() {
  const [params] = useSearchParams()
  const id = params.get('file')
  const [upload, setUpload] = useState<Upload>()
  const navigate = useNavigate()
  if (id) return <MediaEditor id={id} version={params.get('version')} />
  return <section className="fields media-page">
    <Gallery add={setUpload} choose={item => navigate(mediaAddress(item, params))} />
    {upload && <UploadDialog upload={upload} close={() => setUpload(undefined)} done={saved => {
      setUpload(undefined)
      void navigate(mediaAddress(saved, params))
    }} />}
  </section>
}
