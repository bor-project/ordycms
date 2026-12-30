import { useEffect, useState } from 'react'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Link, useNavigate, useSearchParams } from 'react-router'
import { activateModel, contentErrorMessage, isContentConflict } from '../api.ts'
import { PublishButton } from '../components/PublishButton.tsx'
import type { ReactNode } from 'react'
import type { ModelSchemaDto } from '../contracts.ts'
import { directory, typeAddress } from './type-directory.ts'
import type { EntryKind, NamedDraft, VersionSummary } from './type-directory.ts'
import { VersionHistory } from './VersionHistory.tsx'

interface Session<T> {
  draft: T
  expected: string
}

interface EditorProps<T> {
  kind: EntryKind
  row?: VersionSummary
  version: string
  basis: T
  tabs: string[][]
  validate: (draft: T) => string
  persist: (draft: T, expected: string) => Promise<ModelSchemaDto>
  usages?: (address: string) => ReactNode
  composition?: (state: { draft: T; change: (draft: T) => void; address: string; focus: string; actions: ReactNode }) => ReactNode
  children: (state: { tab: string; draft: T; change: (draft: T) => void; address: string; focus: string }) => ReactNode
}

export function VersionEditor<T extends NamedDraft>({ kind, row, version, basis, tabs, validate,
  persist, usages, composition, children }: EditorProps<T>) {
  const [params, setParams] = useSearchParams()
  const navigate = useNavigate()
  const client = useQueryClient()
  const id = row?.publicId ?? ''
  const search = params.get('q') ?? ''
  const back = params.get('back')
  const draftKey = [kind + '-draft', id, version]
  const [session, setSession] = useState<Session<T>>(() => client.getQueryData<Session<T>>(draftKey)
    ?? { draft: basis, expected: row?.latestVersion ?? '' })
  const { draft, expected } = session
  const [revision, reset] = useState(0)
  const [attempted, setAttempted] = useState(false)
  const [notice, setNotice] = useState('')
  const labels = directory[kind]
  const visibleTabs = [...tabs]
  if (row && usages) visibleTabs.push(['usage', 'Где используется'])
  if (row) visibleTabs.push(['versions', 'Версии'])
  const tab = visibleTabs.find(([key]) => params.get('tab') === key)?.[0] ?? tabs[0][0]
  const dirty = JSON.stringify(draft) !== JSON.stringify(basis)
  const stale = dirty && row && row.latestVersion !== expected
  const problem = validate(draft)
  const address = typeAddress(kind, {}) + '?' + params

  function select(key: string) {
    const next = new URLSearchParams(params)
    next.set('tab', key)
    setParams(next, { replace: true })
  }

  function change(next: T) {
    setNotice('')
    save.reset()
    const value = { draft: next, expected: dirty ? expected : row?.latestVersion ?? '' }
    setSession(value)
    if (JSON.stringify(next) === JSON.stringify(basis)) client.removeQueries({ queryKey: draftKey })
    else client.setQueryData(draftKey, value)
  }

  function open(number: string) {
    navigate(typeAddress(kind, { [kind]: id, version: number, q: search, back: back ?? '' }))
  }

  function invalidate(publicId: string) {
    void client.invalidateQueries({ queryKey: ['content', 'model-versions', publicId] })
    void client.invalidateQueries({ queryKey: ['schemas', 'model', publicId] })
    return client.invalidateQueries({ queryKey: [kind + 's'] })
  }

  const save = useMutation({
    mutationFn: () => persist(draft, expected),
    onError: () => {
      void invalidate(id)
      void client.invalidateQueries({ queryKey: ['field-types'] })
      if (kind !== 'widget') void client.invalidateQueries({ queryKey: ['widgets', 'blueprints'] })
      if (kind === 'site') void client.invalidateQueries({ queryKey: ['pages', 'blueprints'] })
    },
    onSuccess: async schema => {
      client.removeQueries({ queryKey: draftKey })
      await invalidate(schema.modelPublicId)
      navigate(typeAddress(kind, { [kind]: schema.modelPublicId, version: schema.version, tab: 'versions',
        q: search, back: back ?? '' }), { replace: true })
    },
  })
  const publish = useMutation({
    mutationFn: (selected: string | null) => activateModel(id, { version: selected, expectedSequence: row!.activeSequence }),
    onSuccess: result => {
      setNotice(result.version ? 'Опубликована версия v' + result.version : 'Версия снята с публикации')
    },
    onSettled: () => invalidate(id),
  })
  const busy = save.isPending || publish.isPending

  useEffect(() => {
    if (!dirty && !busy) return
    const warn = (event: BeforeUnloadEvent) => event.preventDefault()
    window.addEventListener('beforeunload', warn)
    return () => window.removeEventListener('beforeunload', warn)
  }, [dirty, busy])

  function submit() {
    setAttempted(true)
    if (problem) select(tabs[0][0])
    else if (!busy && !stale) save.mutate()
  }

  const custom = tab === 'composition' && composition
  const focus = params.get('focus') ?? ''
  const actions = <>
    {attempted && tab === tabs[0][0] && problem && <p role="alert">{problem}</p>}
    {stale ? <p role="alert">Есть новая версия. Сверьте изменения перед сохранением.{' '}
      <button type="button" onClick={() => open(row.latestVersion)}>Открыть последнюю</button></p>
      : save.isError && <p role="alert">{!row && isContentConflict(save.error)
        ? 'Код API уже занят. Выберите другой код.' : contentErrorMessage(save.error)}</p>}
    <footer className="field-line">
      <button type="button" className="field-button" disabled={!dirty || busy}
        onClick={() => { change(basis); setAttempted(false); reset(value => value + 1) }}>Сбросить</button>
      <button type="button" className="field-button primary" onClick={submit}
        disabled={busy || !!stale || (!!row && !dirty)}>
        {save.isPending ? 'Сохранение…' : row ? 'Сохранить версию' : labels.create}
      </button>
    </footer>
  </>

  return <section className="fields widgets">
    <div className="field-actions">
      {back?.startsWith('/site-types?') && <Link className="field-link" to={back}>‹ К типу сайта</Link>}
      {back?.startsWith('/widgets?') && <Link className="field-link" to={back}>‹ К виджету</Link>}
      {back?.startsWith('/pages?') && <Link className="field-link" to={back}>‹ К странице</Link>}
      <Link className="field-link" to={typeAddress(kind, { q: search })}>‹ {labels.title}</Link>
    </div>
    <div className="field-line">
      <h1>{row ? basis.name : labels.heading}</h1>
      {row && <div className="field-actions">
        {kind === 'site' && version === row.activeVersion && !dirty && !busy &&
          <Link className="field-link" to={'/content?' + new URLSearchParams({ new: 'site', site: id })}>Создать сайт</Link>}
        <span>v{version}{version === row.activeVersion && ' (опубликована)'}</span>
        <PublishButton version={version} publishedVersion={row.activeVersion} className="field-button" disabled={busy}
          dirty={dirty} onChange={value => { setNotice(''); publish.mutate(value) }} />
      </div>}
    </div>
    <nav className="field-tabs" aria-label={labels.settings}>
      {visibleTabs.map(([key, title]) => <button key={key} type="button" aria-pressed={tab === key}
        disabled={busy} onClick={() => select(key)}>{title}</button>)}
    </nav>
    {notice && <p role="status" className="field-success">{notice}</p>}
    {publish.isError && <p role="alert">{contentErrorMessage(publish.error)}</p>}
    {tab === 'versions' && row ? <VersionHistory row={row} version={version} disabled={busy} open={open} />
      : tab === 'usage' && row && usages ? usages(address)
        : <div className="field-card widget-editor">
          <fieldset key={revision} className="field-stack" disabled={busy}>
            {custom ? custom({ draft, change, address, focus, actions }) : children({ tab, draft, change, address, focus })}
          </fieldset>
          {!custom && actions}
        </div>}
  </section>
}
