import { PublishButton } from '../components/PublishButton.tsx'
import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useBlocker, useSearchParams } from 'react-router'
import { ContentIcon, HomeIcon } from '../../../ui/icons.tsx'
import {
  activateContent, activateModel, contentErrorMessage, createContent, createContentRevision,
  getContentItem, getContentRevision, isContentConflict, listContentItems,
  listContentRevisions, listModels, listModelVersions, loadContentGraph,
} from '../api.ts'
import type { ContentItemDto, ContentRevisionDto, DraftNode, ModelSchemaDto } from '../contracts.ts'
import { draftEquals, draftFromGraph, getReplacements, toValueInput, validateDraft } from '../draft.ts'
import { getEditorSchema } from '../components/editor-schema.ts'
import type { VersionSummary } from '../components/type-directory.ts'
import { ContentEditor } from '../components/ContentEditor.tsx'
import { widgetCatalog } from '../widgets/api.ts'
import { siteCatalog } from '../site-builder/api.ts'
import { pageCatalog } from '../page-builder/api.ts'
import { createMaterialDraft, layoutFromGraph, layoutInput, rootChoices, sameLayout, sharedRoot, validateLayout } from '../layout/model.ts'
import type { LayoutDraft } from '../layout/model.ts'
import './content-page.css'

type BusyCallback = (key: string, value: boolean) => void
interface Actions {
  onDirty: (value: boolean) => void
  onBusy: BusyCallback
  onSaved: (revision: ContentRevisionDto, created?: 'site' | 'material') => void
}

export default function ContentPage() {
  const [params, setParams] = useSearchParams()
  const selectedId = params.get('item')
  const selectedVersion = params.get('version')
  const initialSite = params.get('new') === 'site' ? params.get('site') ?? '' : undefined
  const creating = initialSite !== undefined || params.get('new') === '1'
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
    queryKey: ['content', 'items'], initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam, signal }) => listContentItems(pageParam, signal),
    getNextPageParam: page => page.nextCursor ?? undefined,
  })
  const allItems = items.data?.pages.flatMap(page => page.items) ?? []
  const visibleItems = allItems.filter(item => [item.publicId, item.name, item.siteName, item.domain].some(value => value?.toLowerCase().includes(filter.toLowerCase())))

  const onDirty = useCallback((value: boolean) => {
    dirtyRef.current = value
    setDirty(value)
  }, [])
  const onBusy = useCallback<BusyCallback>((key, value) => {
    if (value) busySources.current.add(key)
    else busySources.current.delete(key)
    setBusy(busySources.current.size > 0)
  }, [])
  const onSaved = useCallback((revision: ContentRevisionDto, created?: 'site' | 'material') => {
    onDirty(false)
    queryClient.setQueryData(['content', 'revision', revision.contentPublicId, revision.version], revision)
    void queryClient.invalidateQueries({ queryKey: ['content', 'items'] })
    void queryClient.invalidateQueries({ queryKey: ['content', 'item', revision.contentPublicId] })
    void queryClient.invalidateQueries({ queryKey: ['content', 'history', revision.contentPublicId] })
    void queryClient.invalidateQueries({ queryKey: ['site-instances'] })
    void queryClient.invalidateQueries({ queryKey: ['content', 'shared-areas'] })
    setNotice(created === 'site' ? 'Сайт создан' : created ? 'Материал создан' : `Версия ${revision.version} сохранена`)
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
    <section className="content-workspace" data-editing={!!selectedId || creating} data-site={initialSite !== undefined} aria-label="Сайты">
      <div className="content-heading">
        {selectedId || creating ? <button type="button" className="content-action" onClick={() => setParams({})}>← К материалам</button>
          : <div><span className="content-eyebrow">Рабочая область</span><h1>Сайты</h1></div>}
        {!creating && <div className="content-new-actions">
          <button type="button" className="content-action" onClick={() => setParams({ new: '1' })}>Новый материал</button>
          <button type="button" className="content-action primary" onClick={() => setParams({ new: 'site' })}>Новый сайт</button>
        </div>}
      </div>
      {notice && <div className="content-notice" role="status">{notice}</div>}
      <div className="content-layout">
        <aside className="content-inventory" aria-label="Материалы">
          <div className="content-inventory-heading"><h2>Материалы</h2><span>{allItems.length}{items.hasNextPage ? '+' : ''}</span></div>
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
                    {item.siteName ? <HomeIcon className="content-material-icon" /> : <ContentIcon className="content-material-icon" />}
                    <span className="content-material-copy"><strong title={item.publicId}>{item.siteName ?? item.name ?? `Материал ${item.publicId.slice(0, 8)}`}</strong>
                      {item.domain && <span title={item.domain}>{item.domain}</span>}
                      <span>{item.sharedType && 'Общая область · '}Версия {item.latestVersion ?? '-'}</span></span>
                    {item.activeVersion !== null && <span className="content-version-badge" title={`Опубликована версия ${item.activeVersion}`}>v{item.activeVersion}</span>}
                  </button>
                ))}
                {visibleItems.length === 0 && !items.isError && <p className="content-empty-label">{filter ? 'Материалы не найдены' : 'Материалов пока нет'}</p>}
              </div>
              {items.hasNextPage && <button type="button" className="content-action content-load-more" disabled={items.isFetchingNextPage}
                onClick={() => void items.fetchNextPage()}>{items.isFetchingNextPage ? 'Загрузка…' : 'Ещё материалы'}</button>}
            </>
          )}
        </aside>
        <div className="content-detail">
          {creating ? <CreationWorkspace key={`create:${discardSequence}:${initialSite ?? 'material'}`} initialSite={initialSite} onDirty={onDirty} onBusy={onBusy} onSaved={onSaved} /> : selectedId ? (
            <ExistingWorkspace key={`${selectedId}:${discardSequence}`} publicId={selectedId} version={selectedVersion}
              onSelectVersion={version => setParams({ item: selectedId, version })}
              onResolveVersion={version => setParams({ item: selectedId, version }, { replace: true })}
              onDirty={onDirty} onBusy={onBusy} onSaved={onSaved} />
          ) : <div className="content-placeholder"><ContentIcon className="content-placeholder-icon" /><h2>Материал не выбран</h2></div>}
        </div>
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
    queryFn: ({ signal }) => loadContentGraph(publicId, revision.data!.rootValueId, signal, revision.data!.layout), staleTime: Infinity,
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
  const site = schema.data?.designer?.site
  const heading = site ? fields?.site_name : fields && Object.values(fields).find(n => n.kind === 'text' && String(n.value).trim())
  const onLatest = async () => {
    const result = await item.refetch()
    if (result.data?.latestVersion) onSelectVersion(result.data.latestVersion)
  }
  return (
    <>
      {item.isError && <ErrorState error={item.error} retry={() => void item.refetch()} />}
      <header className="content-detail-heading">
        <div><span className="content-eyebrow">{initial?.layout?.sharedType ? 'Общая область' : role?.label ?? 'Материал'}</span>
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
  const [draft, setDraft] = useState(original)
  const [layout, setLayout] = useState(originalLayout)
  const [expectedLatest] = useState(() => BigInt(item.latestVersion ?? '0') > BigInt(revision.version) ? item.latestVersion! : revision.version)
  const [fileBusy, setFileBusy] = useState(false)
  const hasLayoutChanges = !sameLayout(originalLayout, layout)
  const dirty = !draftEquals(original, draft) || hasLayoutChanges
  const issues = useMemo(() => [...validateDraft(draft, schema), ...validateLayout(layout, schema)], [draft, layout, schema])
  const save = useMutation({
    mutationFn: () => createContentRevision(item.publicId, {
      baseVersion: revision.version, expectedLatestVersion: expectedLatest,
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
  const change = (next: DraftNode, nextLayout = layout) => {
    setDraft(next)
    setLayout(nextLayout)
    onDirty(!draftEquals(original, next) || !sameLayout(originalLayout, nextLayout))
    save.reset()
  }
  return (
    <form className="content-edit-form" onSubmit={event => {
      event.preventDefault()
      if (!disabled && issues.length === 0 && !fileBusy && !save.isPending && (dirty || revision.version !== expectedLatest)) save.mutate()
    }}>
      <div className="content-schema-reference"><span>Схема v{schema.version}</span><time dateTime={revision.createdAt}>{new Date(revision.createdAt).toLocaleString('ru-RU')}</time></div>
      <ContentEditor schema={schema} value={draft} onChange={next => change(next)} issues={issues}
        layout={layout} publicId={item.publicId} onLayoutChange={next => change(draft, next)} sessionKey={`${item.publicId}:${revision.version}`}
        disabled={disabled || save.isPending} onBusyChange={value => { setFileBusy(value); onFileBusy(value); onBusy(`file:${revision.id}`, value) }} />
      {save.isError && <ErrorState error={save.error}>{isContentConflict(save.error) && <button type="button" className="content-action" onClick={onLatest}>Открыть последнюю</button>}</ErrorState>}
      <footer className="content-form-actions">
        <span className="content-draft-status" role="status">{save.isPending ? 'Сохранение…' : dirty ? 'Есть изменения' : `Версия ${revision.version}`}</span>
        <button type="button" className="content-action" disabled={!dirty || save.isPending || fileBusy || disabled} onClick={() => change(original, originalLayout)}>Сбросить</button>
        <button type="submit" className="content-action primary" disabled={save.isPending || disabled || fileBusy || issues.length > 0 || (!dirty && revision.version === expectedLatest)}>
          {save.isPending ? 'Сохранение…' : !dirty && revision.version !== expectedLatest ? 'Восстановить версию' : 'Сохранить версию'}
        </button>
      </footer>
    </form>
  )
}

function CreationWorkspace({ onDirty, onBusy, onSaved, initialSite }: Actions & { initialSite?: string }) {
  const queryClient = useQueryClient()
  const siteOnly = initialSite !== undefined
  const [modelId, setModelId] = useState(initialSite ?? '')
  const [versionChoice, setModelVersionId] = useState('')
  const [choice, setChoice] = useState('')
  const [edit, setEdit] = useState<{ draft: DraftNode; layout: LayoutDraft | null } | null>(null)
  const [fileBusy, setFileBusy] = useState(false)
  const models = useInfiniteQuery({ queryKey: ['content', 'models'], enabled: !siteOnly, initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam, signal }) => listModels(pageParam, signal), getNextPageParam: page => page.nextCursor ?? undefined })
  const allModels = siteOnly ? [] : models.data?.pages.flatMap(page => page.items) ?? []
  const widgets = useQuery({ ...widgetCatalog, enabled: !siteOnly })
  const pages = useQuery({ ...pageCatalog, enabled: !siteOnly })
  const sites = useQuery(siteCatalog)
  const siteTypes = sites.data?.filter(item => item.activeVersion !== null) ?? []
  const catalogs: { label: string; items: VersionSummary[] }[] = [
    { label: 'Сайты', items: siteTypes },
    { label: 'Страницы', items: siteOnly ? [] : pages.data?.filter(item => item.activeVersion !== null) ?? [] },
    { label: 'Виджеты', items: siteOnly ? [] : widgets.data?.filter(item => item.activeVersion !== null) ?? [] },
  ]
  const model = allModels.find(row => row.publicId === modelId)
  const published = catalogs.flatMap(group => group.items)
  const publication = published.find(item => item.publicId === modelId)
  const creatingSite = siteOnly || siteTypes.some(item => item.publicId === modelId)
  const preferredNumber = publication?.activeVersion ?? model?.activeVersion ?? model?.latestVersion
  const versions = useInfiniteQuery({ queryKey: ['content', 'model-versions', modelId], enabled: !!(model || publication),
    initialPageParam: undefined as string | undefined, queryFn: ({ pageParam, signal }) => listModelVersions(modelId, pageParam, signal),
    getNextPageParam: page => page.nextCursor ?? undefined })
  const allVersions = useMemo(() => versions.data?.pages.flatMap(page => page.items) ?? [], [versions.data])
  const preferredVersion = allVersions.find(row => row.version === preferredNumber)
  const modelVersionId = versionChoice || preferredVersion?.id || (model && !versions.hasNextPage ? allVersions[0]?.id : '') || ''
  const { hasNextPage: moreModelVersions, isFetchingNextPage: fetchingModelVersions, fetchNextPage: fetchMoreModelVersions } = versions
  const selectedVersion = allVersions.find(row => row.id === modelVersionId)
  const schema = useQuery({ queryKey: ['content', 'schema', modelVersionId], enabled: !!modelVersionId,
    queryFn: ({ signal }) => getEditorSchema(queryClient, modelVersionId, signal), staleTime: Infinity })
  const initial = useMemo(() => {
    try {
      return { value: schema.data ? createMaterialDraft(schema.data, choice) : null, error: null }
    } catch (error) { return { value: null, error } }
  }, [schema.data, choice])
  const formError = initial.error
  const original = initial.value?.draft ?? null
  const originalLayout = initial.value?.layout ?? null
  const draft = edit?.draft ?? original
  const layout = edit ? edit.layout : originalLayout
  const typeId = draft?.typeId ?? ''
  const dirty = draft !== null && original !== null && (!draftEquals(original, draft) || !sameLayout(originalLayout, layout))
  const issues = useMemo(() => draft && schema.data ? [...validateDraft(draft, schema.data), ...validateLayout(layout, schema.data)] : [], [draft, layout, schema.data])
  const save = useMutation({ mutationFn: () => createContent({ modelVersionId, typeDefinitionId: typeId, root: toValueInput(draft!), layout: layoutInput(layout) }),
    onMutate: () => onBusy('create', true), onSuccess: result => { onBusy('create', false); onDirty(false); onSaved(result, schema.data?.designer?.site ? 'site' : 'material') },
    onSettled: () => onBusy('create', false) })
  const activation = useMutation({ mutationFn: (version: string | null) => activateModel(modelId, { version, expectedSequence: model!.activeSequence }),
    onMutate: () => onBusy('model-activation', true), onSuccess: async () => {
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ['content', 'models'] }),
        queryClient.invalidateQueries({ queryKey: ['schemas', 'model', modelId] }),
        queryClient.invalidateQueries({ queryKey: ['field-targets'] }),
        queryClient.invalidateQueries({ queryKey: ['field-usages'] }),
      ])
    },
    onError: () => { void models.refetch() }, onSettled: () => onBusy('model-activation', false) })
  useEffect(() => () => { onDirty(false); onBusy('create', false); onBusy('create-file', false); onBusy('model-activation', false) }, [onBusy, onDirty])
  useEffect(() => {
    if (preferredNumber && !versionChoice && !preferredVersion && allVersions.length > 0 && moreModelVersions && !fetchingModelVersions) void fetchMoreModelVersions()
  }, [preferredNumber, versionChoice, preferredVersion, allVersions.length, moreModelVersions, fetchingModelVersions, fetchMoreModelVersions])
  const clearDraft = (selection = '') => { setChoice(selection); setEdit(null); onDirty(false); save.reset() }
  const changeDraft = (next: DraftNode, nextLayout = layout) => {
    setModelVersionId(modelVersionId)
    setEdit({ draft: next, layout: nextLayout })
    onDirty(original !== null && (!draftEquals(original, next) || !sameLayout(originalLayout, nextLayout)))
    save.reset()
  }
  const sharedRootId = schema.data?.types.find(type => type.code === sharedRoot)?.id
  const empty = !allModels.length && !published.length && !draft
  const loading = sites.isPending || !siteOnly && (models.isPending || pages.isPending || widgets.isPending)
  const failed = sites.isError || !siteOnly && (models.isError || pages.isError || widgets.isError)
  if (empty && loading) return <Loading />
  return (
    <>
      <header className="content-detail-heading"><div><span className="content-eyebrow">Создание</span><h2>{creatingSite ? 'Новый сайт' : 'Новый материал'}</h2></div></header>
      {sites.isError && <ErrorState error={sites.error} retry={() => void sites.refetch()} />}
      {!siteOnly && models.isError && <ErrorState error={models.error} retry={() => void models.refetch()} />}
      {!siteOnly && pages.isError && <ErrorState error={pages.error} retry={() => void pages.refetch()} />}
      {!siteOnly && widgets.isError && <ErrorState error={widgets.error} retry={() => void widgets.refetch()} />}
      {empty && !failed && <div className="content-placeholder">
        <h2>{siteOnly ? 'Нет опубликованных типов сайтов' : 'Схем пока нет'}</h2>
        {siteOnly && <Link className="content-action" to="/site-types">Типы сайтов</Link>}
      </div>}
      {!empty && (
        <>
          {siteOnly && modelId && !publication && !sites.isError && <p className="content-alert" role="alert">
            Выбранный тип сайта недоступен. Выберите другой опубликованный тип.
          </p>}
          <div className={creatingSite ? 'content-creation-selectors site-only' : 'content-creation-selectors'}>
            <label className="content-select-label">{siteOnly ? 'Тип сайта' : 'Схема'}
              <select className="content-select" aria-label={siteOnly ? 'Тип сайта' : 'Схема'} value={modelId} disabled={dirty || fileBusy || save.isPending || activation.isPending} onChange={event => {
                setModelId(event.target.value); setModelVersionId(''); clearDraft(); activation.reset()
              }}><option value="">{siteOnly ? 'Выберите тип сайта' : 'Выберите схему'}</option>
                {allModels.map(row => <option key={row.id} value={row.publicId}>{row.code}</option>)}
                {catalogs.map(group => !!group.items.length && <optgroup key={group.label} label={group.label}>
                  {group.items.map(item => <option key={item.publicId} value={item.publicId}>{item.activeName ?? item.code}</option>)}
                </optgroup>)}
              </select>
            </label>
            <label className="content-select-label">Версия схемы
              <select className="content-select" aria-label="Версия схемы" value={modelVersionId} disabled={!model || dirty || fileBusy || save.isPending || activation.isPending} onChange={event => {
                setModelVersionId(event.target.value); clearDraft(); activation.reset()
              }}><option value="">{versions.isFetching ? 'Загрузка…' : 'Выберите версию'}</option>
                {allVersions.filter(row => model || row.version === publication?.activeVersion || row.id === versionChoice).map(row => <option key={row.id} value={row.id}>v{row.version}{row.version === (publication ?? model)?.activeVersion ? ' · опубликована' : ''}</option>)}
              </select>
            </label>
            {!creatingSite && <label className="content-select-label">Тип
              <select className="content-select" aria-label="Тип материала" value={layout?.sharedType ? 'area:' + layout.sharedType : typeId} disabled={!model || !schema.data || dirty || fileBusy || save.isPending || activation.isPending} onChange={event => {
                clearDraft(event.target.value)
                setModelVersionId(modelVersionId)
              }}><option value="">{schema.isFetching ? 'Загрузка…' : 'Выберите тип'}</option>
                {schema.data && rootChoices(schema.data).map(type => <option key={type.id} value={type.id}>{type.label}</option>)}
                {sharedRootId && schema.data?.designer && <optgroup label="Общие области">
                  {schema.data.designer.areas.map(area => <option key={area.code} value={'area:' + area.code}>Общая область · {area.label}</option>)}
                </optgroup>}
              </select>
            </label>}
          </div>
          <div className="content-creation-tools">
            {!siteOnly && models.hasNextPage && <button type="button" className="content-action compact" disabled={models.isFetchingNextPage} onClick={() => void models.fetchNextPage()}>Ещё схемы</button>}
            {model && versions.hasNextPage && <button type="button" className="content-action compact" disabled={versions.isFetchingNextPage} onClick={() => void versions.fetchNextPage()}>Ещё версии схемы</button>}
            {model && selectedVersion && <>
              <span className="content-active-label">{model.activeVersion === null ? 'Схема не опубликована' : `Опубликована схема v${model.activeVersion}`}</span>
              <PublishButton className="content-action compact" version={selectedVersion.version}
                publishedVersion={model.activeVersion} disabled={activation.isPending || save.isPending || fileBusy}
                onChange={activation.mutate} />
            </>}
          </div>
          {(versions.isError || schema.isError || formError) && <ErrorState error={versions.error ?? schema.error ?? formError} retry={() => { if (modelVersionId) void schema.refetch(); if (modelId) void versions.refetch() }} />}
          {activation.isError && <ErrorState error={activation.error} />}
          {activation.isSuccess && <span className="content-operation-status" role="status">{activation.data.version === null ? 'Схема снята с публикации' : 'Схема опубликована'}</span>}
          {draft && schema.data && <form className="content-edit-form" onSubmit={event => {
            event.preventDefault(); if (issues.length === 0 && !fileBusy && !save.isPending && !activation.isPending) save.mutate()
          }}>
            <ContentEditor schema={schema.data} value={draft} onChange={next => changeDraft(next)} issues={issues}
              layout={layout} onLayoutChange={next => changeDraft(draft, next)} disabled={save.isPending || activation.isPending}
              sessionKey={`create:${modelVersionId}:${typeId}`} onBusyChange={value => { setFileBusy(value); onBusy('create-file', value) }} />
            {save.isError && <ErrorState error={save.error} />}
            <footer className="content-form-actions">
              <span className="content-draft-status" role="status">{save.isPending ? 'Создание…' : dirty ? 'Есть изменения' : ''}</span>
              <button type="button" className="content-action" disabled={!dirty || fileBusy || save.isPending || activation.isPending} onClick={() => { if (original) changeDraft(original, originalLayout) }}>Сбросить</button>
              <button type="submit" className="content-action primary" disabled={issues.length > 0 || fileBusy || save.isPending || activation.isPending}>{save.isPending ? 'Создание…' : creatingSite ? 'Создать сайт' : 'Создать материал'}</button>
            </footer>
          </form>}
        </>
      )}
    </>
  )
}

function Loading() { return <div className="content-loading" role="status">Загрузка…</div> }

function ErrorState({ error, retry, children }: { error: unknown; retry?: () => void; children?: React.ReactNode }) {
  return <div className="content-alert" role="alert"><span>{contentErrorMessage(error)}</span>{retry && <button type="button" className="content-action" onClick={retry}>Повторить</button>}{children}</div>
}
