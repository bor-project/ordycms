import { PublishButton } from '../components/PublishButton.tsx'
import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useBlocker, useSearchParams } from 'react-router'
import { HomeIcon } from '../../../ui/icons.tsx'
import {
  activateContent, contentErrorMessage, createContent, createContentRevision,
  getContentItem, getContentRevision, isContentConflict, listContentItems,
  listContentRevisions, loadContentGraph,
} from '../api.ts'
import type { ContentItemDto, ContentRevisionDto, DraftNode, ModelSchemaDto } from '../contracts.ts'
import { createDraft, draftEquals, draftFromGraph, getReplacements, toValueInput, validateDraft } from '../draft.ts'
import { getEditorSchema } from '../components/editor-schema.ts'
import { StaticProperty, StaticInstances, InstanceUsages, RemoveInstance } from '../components/InstanceUsages.tsx'
import { InstanceTabs } from '../components/InstanceTabs.tsx'
import type { InstanceTab } from '../components/InstanceTabs.tsx'
import { ContentEditor } from '../components/ContentEditor.tsx'
import { blueprintCatalog } from '../builder/api.ts'
import { bindBlueprint } from '../builder/structure.ts'
import { getSchemaVersion } from '../schema/api.ts'
import { layoutFromGraph, layoutInput, sameLayout, validateLayout } from '../layout/model.ts'
import type { LayoutDraft } from '../layout/model.ts'
import './content-page.css'

type BusyCallback = (key: string, value: boolean) => void
interface Actions {
  onDirty: (value: boolean) => void
  onBusy: BusyCallback
  onSaved: (revision: ContentRevisionDto, created?: 'site') => void
}

export default function ContentPage() {
  const [params, setParams] = useSearchParams()
  const selectedId = params.get('item')
  const selectedVersion = params.get('version')
  const initialSite = params.get('new') === 'site' ? params.get('site') ?? '' : undefined
  const creating = initialSite !== undefined
  const [dirty, setDirty] = useState(false)
  const [discardSequence, setDiscardSequence] = useState(0)
  const dirtyRef = useRef(false)
  const busySources = useRef(new Set<string>())
  const [busy, setBusy] = useState(false)
  const [notice, setNotice] = useState('')
  const [filter, setFilter] = useState('')
  const guardDialog = useRef<HTMLDialogElement>(null)
  const queryClient = useQueryClient()
  const blocker = useBlocker(useCallback(() => dirtyRef.current || busySources.current.size > 0, []))
  const items = useInfiniteQuery({
    queryKey: ['content', 'items', 'sites'], enabled: !selectedId && !creating, initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam, signal }) => listContentItems(pageParam, signal, true),
    getNextPageParam: page => page.nextCursor ?? undefined,
  })
  const allItems = items.data?.pages.flatMap(page => page.items) ?? []
  const visibleItems = allItems.filter(item => item.siteName && [item.publicId, item.name, item.siteName, item.domain].some(value => value?.toLowerCase().includes(filter.toLowerCase())))

  const onDirty = useCallback((value: boolean) => {
    dirtyRef.current = value
    setDirty(value)
  }, [])
  const onBusy = useCallback<BusyCallback>((key, value) => {
    if (value) busySources.current.add(key)
    else busySources.current.delete(key)
    setBusy(busySources.current.size > 0)
  }, [])
  const onSaved = useCallback((revision: ContentRevisionDto, created?: 'site') => {
    onDirty(false)
    queryClient.setQueryData(['content', 'revision', revision.contentPublicId, revision.version], revision)
    void queryClient.invalidateQueries({ queryKey: ['content', 'items'] })
    void queryClient.invalidateQueries({ queryKey: ['content', 'item', revision.contentPublicId] })
    void queryClient.invalidateQueries({ queryKey: ['content', 'history', revision.contentPublicId] })
    void queryClient.invalidateQueries({ queryKey: ['site-instances'] })
    void queryClient.invalidateQueries({ queryKey: ['content', 'shared-areas'] })
    void queryClient.invalidateQueries({ queryKey: ['static-instances'] })
    void queryClient.invalidateQueries({ queryKey: ['instance-usages'] })
    setNotice(created === 'site' ? 'Сайт создан' : `Версия ${revision.version} сохранена`)
    setParams({ item: revision.contentPublicId, version: revision.version })
  }, [onDirty, queryClient, setParams])

  useEffect(() => {
    const element = guardDialog.current
    if (blocker.state === 'blocked' && element && !element.open) element.showModal()
    else if (blocker.state !== 'blocked' && element?.open) element.close()
  }, [blocker.state])
  useEffect(() => {
    if (!dirty && !busy) return
    const preventExit = (event: BeforeUnloadEvent) => { event.preventDefault(); event.returnValue = '' }
    window.addEventListener('beforeunload', preventExit)
    return () => window.removeEventListener('beforeunload', preventExit)
  }, [dirty, busy])
  useEffect(() => {
    if (!notice) return
    const timeout = window.setTimeout(() => setNotice(''), 8_000)
    return () => window.clearTimeout(timeout)
  }, [notice])

  return (
    <section className="content-workspace" data-editing={!!selectedId || creating} data-site={!!selectedId || creating} aria-label="Сайты">
      <div className="content-heading">
        {selectedId || creating ? <button type="button" className="content-action" onClick={() => setParams({})}>К сайтам</button>
          : <h1>Сайты</h1>}
        {!creating && !selectedId && <div className="content-new-actions">
          <button type="button" className="content-action primary" onClick={() => setParams({ new: 'site' })}>Добавить</button>
        </div>}
      </div>
      {notice && <div className="content-notice" role="status">{notice}</div>}
      <div className="content-layout">
        {!selectedId && !creating && <aside className="content-inventory" aria-label="Сайты">
          <label className="content-search-label"><span className="sr-only">Поиск по ID, названию или домену</span>
            <input className="content-search" placeholder="ID, название или домен" value={filter} onChange={event => setFilter(event.target.value)} />
          </label>
          {items.isPending ? <Loading /> : (
            <>
              {items.isError && <ErrorState error={items.error} retry={() => void items.refetch()} />}
              <div className="content-material-list">
                {visibleItems.map(item => (
                  <button type="button" className={`content-material${selectedId === item.publicId && !creating ? ' selected' : ''}`}
                    key={item.publicId} onClick={() => setParams({ item: item.publicId })} aria-current={selectedId === item.publicId && !creating ? 'true' : undefined}>
                    <HomeIcon className="content-material-icon" />
                    <span className="content-material-copy"><strong title={item.publicId}>{item.siteName ?? item.name ?? `Сайт ${item.publicId.slice(0, 8)}`}</strong>
                      {item.domain && <span title={item.domain}>{item.domain}</span>}
                      <span>{item.sharedType && 'Общая область · '}Версия {item.latestVersion ?? '-'}</span></span>
                    {item.activeVersion !== null && <span className="content-version-badge" title={`Опубликована версия ${item.activeVersion}`}>v{item.activeVersion}</span>}
                  </button>
                ))}
                {visibleItems.length === 0 && !items.isError && <p className="content-empty-label">{filter ? 'Сайты не найдены' : 'Сайтов пока нет'}</p>}
              </div>
              {items.hasNextPage && <button type="button" className="content-action content-load-more" disabled={items.isFetchingNextPage}
                onClick={() => void items.fetchNextPage()}>{items.isFetchingNextPage ? 'Загрузка…' : 'Показать ещё'}</button>}
            </>
          )}
        </aside>}
        {(selectedId || creating) && <div className="content-detail">
          {creating ? <CreationWorkspace key={`create:${discardSequence}:${initialSite}`} initialSite={initialSite} onDirty={onDirty} onBusy={onBusy} onSaved={onSaved} /> : selectedId ? (
            <ExistingWorkspace key={`${selectedId}:${discardSequence}`} publicId={selectedId} version={selectedVersion}
              onSelectVersion={version => setParams({ item: selectedId, version })}
              onResolveVersion={version => setParams({ item: selectedId, version }, { replace: true })}
              onDirty={onDirty} onBusy={onBusy} onSaved={onSaved} />
          ) : null}
        </div>}
      </div>
      <dialog ref={guardDialog} className="content-confirm" aria-labelledby="content-confirm-title" onCancel={event => {
        event.preventDefault()
        if (blocker.state === 'blocked') blocker.reset()
      }}>
        <h2 id="content-confirm-title">{busy ? 'Операция выполняется' : 'Несохранённые изменения'}</h2>
        <div className="content-confirm-actions">
          <button type="button" className="content-action" autoFocus onClick={() => { if (blocker.state === 'blocked') blocker.reset() }}>Продолжить редактирование</button>
          <button type="button" className="content-action danger" disabled={busy} onClick={() => {
            onDirty(false)
            if (blocker.state === 'blocked') { setDiscardSequence(value => value + 1); blocker.proceed() }
          }}>Отменить изменения</button>
        </div>
      </dialog>
    </section>
  )
}

interface ExistingProps extends Actions {
  publicId: string
  version: string | null
  onSelectVersion: (version: string) => void
  onResolveVersion: (version: string) => void
}

function ExistingWorkspace({ publicId, version, onSelectVersion, onResolveVersion, onDirty, onBusy, onSaved }: ExistingProps) {
  const queryClient = useQueryClient()
  const item = useQuery({ queryKey: ['content', 'item', publicId], queryFn: ({ signal }) => getContentItem(publicId, signal) })
  const history = useInfiniteQuery({
    queryKey: ['content', 'history', publicId], initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam, signal }) => listContentRevisions(publicId, pageParam, signal),
    getNextPageParam: page => page.nextCursor ?? undefined,
  })
  const revision = useQuery({
    queryKey: ['content', 'revision', publicId, version], enabled: version !== null,
    queryFn: ({ signal }) => getContentRevision(publicId, version!, signal), staleTime: Infinity,
  })
  const schema = useQuery({
    queryKey: ['content', 'schema', revision.data?.modelVersionId], enabled: !!revision.data,
    queryFn: ({ signal }) => getEditorSchema(queryClient, revision.data!.modelVersionId, signal), staleTime: Infinity,
  })
  const graph = useQuery({
    queryKey: ['content', 'graph', publicId, revision.data?.id], enabled: !!revision.data,
    queryFn: ({ signal }) => loadContentGraph(publicId, revision.data!.rootValueId, signal, revision.data!.layout),
    staleTime: query => query.state.data && [...query.state.data.values()].some(value => value.instancePublicId) ? 0 : Infinity,
  })
  const [sessionDirty, setSessionDirty] = useState(false)
  const [sessionSaving, setSessionSaving] = useState(false)
  const [fileBusy, setFileBusy] = useState(false)
  const reportSessionDirty = useCallback((value: boolean) => { setSessionDirty(value); onDirty(value) }, [onDirty])
  const activation = useMutation({
    mutationFn: (target: string | null) => activateContent(publicId, { version: target, expectedSequence: item.data!.activeSequence }),
    onMutate: () => onBusy(`activate:${publicId}`, true),
    onSuccess: result => {
      queryClient.setQueryData<ContentItemDto>(['content', 'item', publicId], old => old ? { ...old, activeVersion: result.version, activeSequence: result.sequence } : old)
      void queryClient.invalidateQueries({ queryKey: ['content', 'items'] })
      void queryClient.invalidateQueries({ queryKey: ['content', 'shared-areas'] })
      void queryClient.invalidateQueries({ queryKey: ['field-static-items'] })
      void queryClient.invalidateQueries({ queryKey: ['static-instances'] })
      void queryClient.invalidateQueries({ queryKey: ['instance-usages'] })
      queryClient.removeQueries({ queryKey: ['content', 'graph'], type: 'inactive' })
      void queryClient.invalidateQueries({ queryKey: ['site-instances'] })
    },
    onError: () => { void item.refetch() },
    onSettled: () => onBusy(`activate:${publicId}`, false),
  })
  useEffect(() => {
    if (!version && item.data?.latestVersion) onResolveVersion(item.data.latestVersion)
  }, [version, item.data?.latestVersion, onResolveVersion])
  useEffect(() => () => onBusy(`activate:${publicId}`, false), [onBusy, publicId])
  const initial = useMemo(() => {
    if (!revision.data || !schema.data || !graph.data) return null
    try {
      const draft = draftFromGraph(revision.data.rootValueId, graph.data, schema.data)
      const layout = layoutFromGraph(revision.data.layout, graph.data, schema.data)
      return { draft, layout, error: null }
    }
    catch (error) { return { draft: null, error } }
  }, [revision.data, schema.data, graph.data])
  if (item.isPending) return <Loading />
  if (!item.data) return <ErrorState error={item.error} retry={() => void item.refetch()} />
  if (!item.data.latestVersion) return <div className="content-placeholder"><h2>Версий пока нет</h2></div>
  const versions = new Map((history.data?.pages.flatMap(page => page.items) ?? []).map(row => [row.version, row]))
  if (revision.data) versions.set(revision.data.version, revision.data)
  const ordered = [...versions.values()].sort((a, b) => BigInt(a.version) > BigInt(b.version) ? -1 : BigInt(a.version) < BigInt(b.version) ? 1 : 0)
  const error = revision.error ?? schema.error ?? graph.error ?? initial?.error
  const loading = !version || revision.isPending || schema.isPending || graph.isPending
  const rootType = schema.data?.types.find(type => type.id === revision.data?.typeDefinitionId)
  const role = schema.data?.designer?.types.find(item => item.code === rootType?.code)
  const fields = initial?.draft?.kind === 'object' ? initial.draft.properties : null
  const site = schema.data?.designer?.site || schema.data?.designer?.blueprint?.kind === 'site'
  const heading = site ? fields?.site_name : fields && Object.values(fields).find(n => n.kind === 'text' && String(n.value).trim())
  const onLatest = async () => {
    const result = await item.refetch()
    if (result.data?.latestVersion) onSelectVersion(result.data.latestVersion)
  }
  return (
    <>
      {item.isError && <ErrorState error={item.error} retry={() => void item.refetch()} />}
      <header className="content-detail-heading">
        <div><span className="content-eyebrow">{initial?.layout?.sharedType ? 'Общая область' : role?.label ?? 'Экземпляр'}</span>
          <h2 title={publicId}>{initial?.layout?.name ?? (heading?.kind === 'text' ? String(heading.value).slice(0, site ? 160 : 100) : publicId.slice(0, 8))}</h2>
          {site && fields?.domain?.kind === 'text' && <span className="content-site-domain">{fields.domain.value}</span>}
        </div>
        <span className="content-active-label">{item.data.activeVersion === null ? 'Нет опубликованной версии' : `Опубликована v${item.data.activeVersion}`}</span>
      </header>
      <div className="content-toolbar">
        <label className="content-select-label">Версия
          <select aria-label="Версия контента" value={version ?? ''} className="content-select" onChange={event => onSelectVersion(event.target.value)}>
            {!version && <option value="">Загрузка…</option>}
            {version && !versions.has(version) && <option value={version}>v{version}</option>}
            {ordered.map(row => <option key={row.id} value={row.version}>v{row.version}{row.version === item.data.activeVersion ? ' · опубликована' : ''}{row.version === item.data.latestVersion ? ' · последняя' : ''}</option>)}
          </select>
        </label>
        {history.hasNextPage && <button type="button" className="content-action compact" disabled={history.isFetchingNextPage} onClick={() => void history.fetchNextPage()}>Ещё версии</button>}
        <div className="content-toolbar-actions">
          <RemoveInstance item={item.data} onBusy={onBusy}
            disabled={!revision.data || sessionDirty || sessionSaving || fileBusy || activation.isPending || version !== item.data.latestVersion} />
          <PublishButton version={version} publishedVersion={item.data.activeVersion} onChange={activation.mutate}
            disabled={!revision.data || sessionSaving || fileBusy || activation.isPending} dirty={sessionDirty} />
        </div>
      </div>
      {activation.isError && <ErrorState error={activation.error} />}
      {activation.isSuccess && <span className="content-operation-status" role="status">{activation.data.version === null ? 'Версия снята с публикации' : `Опубликована версия v${activation.data.version}`}</span>}
      {history.isError && <ErrorState error={history.error} retry={() => void history.refetch()} />}
      {error ? <ErrorState error={error} retry={() => { if (revision.data) { void schema.refetch(); void graph.refetch() } else void revision.refetch() }} /> : loading || !initial?.draft || !revision.data || !schema.data ? <Loading /> : (
        <RevisionSession key={revision.data.id} revision={revision.data} item={item.data} schema={schema.data} original={initial.draft} originalLayout={initial.layout}
          onDirty={reportSessionDirty} onBusy={onBusy} onSaved={onSaved}
          onFileBusy={setFileBusy} onSaving={setSessionSaving} onLatest={() => void onLatest()} disabled={activation.isPending} />
      )}
    </>
  )
}

interface RevisionSessionProps extends Actions {
  revision: ContentRevisionDto
  item: ContentItemDto
  schema: ModelSchemaDto
  original: DraftNode
  originalLayout: LayoutDraft | null
  onLatest: () => void
  onFileBusy: (value: boolean) => void
  onSaving: (value: boolean) => void
  disabled: boolean
}

function RevisionSession({ revision, item, schema, original, originalLayout, onDirty, onBusy, onSaved, onLatest, onFileBusy, onSaving, disabled }: RevisionSessionProps) {
  const queryClient = useQueryClient()
  const [edited, setDraft] = useState<DraftNode | null>(null)
  const draft = edited ?? original
  const originalStatic = revision.isStatic ?? false
  const [isStatic, setStatic] = useState(originalStatic)
  const [layout, setLayout] = useState(originalLayout)
  const [expectedLatest] = useState(() => BigInt(item.latestVersion ?? '0') > BigInt(revision.version) ? item.latestVersion! : revision.version)
  const [fileBusy, setFileBusy] = useState(false)
  const hasLayoutChanges = !sameLayout(originalLayout, layout)
  const dirty = !draftEquals(original, draft) || hasLayoutChanges || originalStatic !== isStatic
  const issues = useMemo(() => [...validateDraft(draft, schema), ...validateLayout(layout, schema)], [draft, layout, schema])
  const save = useMutation({
    mutationFn: () => createContentRevision(item.publicId, {
      baseVersion: revision.version, expectedLatestVersion: expectedLatest,
      isStatic,
      changes: getReplacements(original, draft), layout: hasLayoutChanges ? layoutInput(layout) : undefined,
    }),
    onMutate: () => { onSaving(true); onBusy(`save:${revision.id}`, true) },
    onSuccess: result => { onSaving(false); onBusy(`save:${revision.id}`, false); onDirty(false); onSaved(result) },
    onError: error => {
      if (isContentConflict(error)) {
        void queryClient.invalidateQueries({ queryKey: ['content', 'items'] })
        void queryClient.invalidateQueries({ queryKey: ['content', 'item', item.publicId] })
        void queryClient.invalidateQueries({ queryKey: ['content', 'history', item.publicId] })
      }
    },
    onSettled: () => { onSaving(false); onBusy(`save:${revision.id}`, false) },
  })
  useEffect(() => () => { onDirty(false); onSaving(false); onBusy(`save:${revision.id}`, false); onBusy(`file:${revision.id}`, false) }, [onBusy, onDirty, onSaving, revision.id])
  const change = (next: DraftNode, nextLayout = layout, shared = isStatic) => {
    setStatic(shared)
    setDraft(next === original ? null : next)
    setLayout(nextLayout)
    onDirty(shared !== originalStatic || !draftEquals(original, next) || !sameLayout(originalLayout, nextLayout))
    save.reset()
  }
  return (
    <form className="content-edit-form" onSubmit={event => {
      event.preventDefault()
      if (!disabled && issues.length === 0 && !fileBusy && !save.isPending && (dirty || revision.version !== expectedLatest)) save.mutate()
    }}>
      <div className="content-schema-reference"><span>Схема v{schema.version}</span><time dateTime={revision.createdAt}>{new Date(revision.createdAt).toLocaleString('ru-RU')}</time></div>
      <div className="instance-actions">
        <StaticProperty value={isStatic} disabled={disabled || save.isPending || !!schema.designer?.blueprint?.isPrivate} onChange={value => change(draft, layout, value)} />
        <InstanceUsages id={item.publicId} />
      </div>
      <ContentEditor schema={schema} value={draft} onChange={next => change(next)} issues={issues}
        layout={layout} publicId={item.publicId} onLayoutChange={next => change(draft, next)} sessionKey={`${item.publicId}:${revision.version}`}
        disabled={disabled || save.isPending} onBusyChange={value => { setFileBusy(value); onFileBusy(value); onBusy(`file:${revision.id}`, value) }} />
      {save.isError && <ErrorState error={save.error}>{isContentConflict(save.error) && <button type="button" className="content-action" onClick={onLatest}>Открыть последнюю</button>}</ErrorState>}
      <footer className="content-form-actions">
        <span className="content-draft-status" role="status">{save.isPending ? 'Сохранение…' : dirty ? 'Есть изменения' : `Версия ${revision.version}`}</span>
        <button type="button" className="content-action" disabled={!dirty || save.isPending || fileBusy || disabled} onClick={() => change(original, originalLayout, originalStatic)}>Сбросить</button>
        <button type="submit" className="content-action primary" disabled={save.isPending || disabled || fileBusy || issues.length > 0 || (!dirty && revision.version === expectedLatest)}>
          {save.isPending ? 'Сохранение…' : !dirty && revision.version !== expectedLatest ? 'Восстановить версию' : 'Сохранить версию'}
        </button>
      </footer>
    </form>
  )
}

function CreationWorkspace({ onDirty, onBusy, onSaved, initialSite }: Actions & { initialSite?: string }) {
  const [modelId, setModelId] = useState(initialSite ?? '')
  const sites = useQuery(blueprintCatalog('site'))
  const published = sites.data?.filter(item => item.activeVersion !== null) ?? []
  const selected = published.find(item => item.publicId === modelId)
  const version = selected?.activeVersion
  const schema = useQuery({
    queryKey: ['content', 'site-schema', modelId, version], enabled: !!version,
    queryFn: async ({ signal }) => bindBlueprint(await getSchemaVersion(modelId, version!, signal)),
    staleTime: Infinity,
  })
  const [locked, setLocked] = useState(false)
  const reportDirty = useCallback((flag: boolean) => { setLocked(flag); onDirty(flag) }, [onDirty])
  if (sites.isPending) return <Loading />
  if (sites.isError) return <ErrorState error={sites.error} retry={() => void sites.refetch()} />
  if (!published.length) return <div className="content-placeholder">
    <h2>Нет опубликованных типов сайтов</h2>
    <Link className="content-action" to="/site-types">Типы сайтов</Link>
  </div>
  return <>
    <header className="content-detail-heading"><h2>Новый сайт</h2></header>
    <label className="content-select-label">Тип сайта
      <select className="content-select" value={modelId} onChange={event => setModelId(event.target.value)} disabled={locked}>
        <option value="">Выберите тип сайта</option>
        {published.map(type => <option key={type.publicId} value={type.publicId}>
          {type.activeName ?? type.name} v{type.activeVersion}
        </option>)}
      </select>
    </label>
    {modelId && !version && <p role="alert">Этот тип снят с публикации. Выберите другой.</p>}
    {version && (schema.isError ? <ErrorState error={schema.error} retry={() => void schema.refetch()} />
      : schema.data ? <SiteDraft key={schema.data.id} schema={schema.data} onDirty={reportDirty} onBusy={onBusy} onSaved={onSaved} />
        : <Loading />)}
  </>
}

function SiteDraft({ schema, onDirty, onBusy, onSaved }: Actions & { schema: ModelSchemaDto }) {
  const [tab, setTab] = useState<InstanceTab>('new')
  const [isStatic, setStatic] = useState(false)
  const [busy, setBusy] = useState(false)
  const code = schema.designer!.blueprint!.code
  const original = useMemo(() => createDraft(schema, schema.types.find(type => type.code === code)!.id), [schema, code])
  const [draft, setDraft] = useState(original)
  const issues = useMemo(() => validateDraft(draft, schema), [draft, schema])
  const save = useMutation({
    mutationFn: () => createContent({ modelVersionId: schema.id, typeDefinitionId: draft.typeId, root: toValueInput(draft), isStatic }),
    onMutate: () => onBusy('create', true),
    onSuccess: result => { onBusy('create', false); onDirty(false); onSaved(result, 'site') },
    onSettled: () => onBusy('create', false),
  })
  const dirty = isStatic || !draftEquals(original, draft)
  function change(next: DraftNode, shared = isStatic) {
    setDraft(next)
    setStatic(shared)
    onDirty(shared || !draftEquals(original, next))
    save.reset()
  }
  return <InstanceTabs label="Сайт" active={tab} onChange={setTab} disabled={busy || save.isPending}
    newPanel={<form className="content-edit-form" onSubmit={event => {
      event.preventDefault()
      if (!issues.length && !busy && !save.isPending) save.mutate()
    }}>
      <StaticProperty value={isStatic} onChange={flag => change(draft, flag)} disabled={save.isPending} />
      <ContentEditor schema={schema} value={draft} onChange={change} issues={issues} disabled={save.isPending}
        sessionKey={'create:' + schema.id} onBusyChange={flag => { setBusy(flag); onBusy('create-file', flag) }} />
      {save.isError && <ErrorState error={save.error} />}
      <footer className="content-form-actions">
        <button type="button" className="content-action" disabled={!dirty || busy || save.isPending}
          onClick={() => change(original, false)}>Сбросить</button>
        <button type="submit" className="content-action primary" disabled={!!issues.length || busy || save.isPending}>
          {save.isPending ? 'Создание…' : 'Создать сайт'}
        </button>
      </footer>
    </form>}>
    <StaticInstances schema={schema} code={code} />
  </InstanceTabs>
}

function Loading() { return <div className="content-loading" role="status">Загрузка…</div> }

function ErrorState({ error, retry, children }: { error: unknown; retry?: () => void; children?: React.ReactNode }) {
  return <div className="content-alert" role="alert"><span>{contentErrorMessage(error)}</span>{retry && <button type="button" className="content-action" onClick={retry}>Повторить</button>}{children}</div>
}
