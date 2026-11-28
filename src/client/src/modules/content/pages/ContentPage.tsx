import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useBlocker, useSearchParams } from 'react-router'
import { ContentIcon } from '../../../ui/icons.tsx'
import {
  activateContent, activateModel, contentErrorMessage, createContent, createContentRevision,
  getContentItem, getContentRevision, getSchema, isContentConflict, listContentItems,
  listContentRevisions, listModels, listModelVersions, loadContentGraph,
} from '../api.ts'
import type { ContentItemDto, ContentRevisionDto, DraftNode, ModelSchemaDto } from '../contracts.ts'
import { createDraft, draftEquals, draftFromGraph, getReplacements, toValueInput, validateDraft } from '../draft.ts'
import { ContentEditor } from '../components/ContentEditor.tsx'
import './content-page.css'

type BusyCallback = (key: string, value: boolean) => void
interface Actions {
  onDirty: (value: boolean) => void
  onBusy: BusyCallback
  onSaved: (revision: ContentRevisionDto, created?: boolean) => void
}

export default function ContentPage() {
  const [params, setParams] = useSearchParams()
  const selectedId = params.get('item')
  const selectedVersion = params.get('version')
  const creating = params.get('new') === '1'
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
  const visibleItems = allItems.filter(item => item.publicId.toLowerCase().includes(filter.toLowerCase()))

  const onDirty = useCallback((value: boolean) => {
    dirtyRef.current = value
    setDirty(value)
  }, [])
  const onBusy = useCallback<BusyCallback>((key, value) => {
    if (value) busySources.current.add(key)
    else busySources.current.delete(key)
    setBusy(busySources.current.size > 0)
  }, [])
  const onSaved = useCallback((revision: ContentRevisionDto, created = false) => {
    onDirty(false)
    queryClient.setQueryData(['content', 'revision', revision.contentPublicId, revision.version], revision)
    void queryClient.invalidateQueries({ queryKey: ['content', 'items'] })
    void queryClient.invalidateQueries({ queryKey: ['content', 'item', revision.contentPublicId] })
    void queryClient.invalidateQueries({ queryKey: ['content', 'history', revision.contentPublicId] })
    setNotice(created ? 'Материал создан' : `Версия ${revision.version} сохранена`)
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
    <section className="content-workspace" aria-label="Контент">
      <div className="content-heading">
        <div><span className="content-eyebrow">Рабочая область</span><h1>Контент</h1></div>
        <button type="button" className="content-action primary" onClick={() => setParams({ new: '1' })}>Новый материал</button>
      </div>
      {notice && <div className="content-notice" role="status">{notice}</div>}
      <div className="content-layout">
        <aside className="content-inventory" aria-label="Материалы">
          <div className="content-inventory-heading"><h2>Материалы</h2><span>{allItems.length}{items.hasNextPage ? '+' : ''}</span></div>
          <label className="content-search-label"><span className="sr-only">Поиск по ID материала</span>
            <input className="content-search" placeholder="ID материала" value={filter} onChange={event => setFilter(event.target.value)} />
          </label>
          {items.isPending ? <Loading /> : (
            <>
              {items.isError && <ErrorState error={items.error} retry={() => void items.refetch()} />}
              <div className="content-material-list">
                {visibleItems.map(item => (
                  <button type="button" className={`content-material${selectedId === item.publicId && !creating ? ' selected' : ''}`}
                    key={item.publicId} onClick={() => setParams({ item: item.publicId })} aria-current={selectedId === item.publicId && !creating ? 'true' : undefined}>
                    <ContentIcon className="content-material-icon" />
                    <span className="content-material-copy"><strong title={item.publicId}>Материал {item.publicId.slice(0, 8)}</strong>
                      <span>Версия {item.latestVersion ?? '—'}</span></span>
                    {item.activeVersion !== null && <span className="content-version-badge" title={`Активная версия ${item.activeVersion}`}>v{item.activeVersion}</span>}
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
          {creating ? <CreationWorkspace key={`create:${discardSequence}`} onDirty={onDirty} onBusy={onBusy} onSaved={onSaved} /> : selectedId ? (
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
    queryFn: ({ signal }) => getSchema(revision.data!.modelVersionId, signal), staleTime: Infinity,
  })
  const graph = useQuery({
    queryKey: ['content', 'graph', publicId, revision.data?.rootValueId], enabled: !!revision.data,
    queryFn: ({ signal }) => loadContentGraph(publicId, revision.data!.rootValueId, signal), staleTime: Infinity,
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
    try { return { draft: draftFromGraph(revision.data.rootValueId, graph.data, schema.data), error: null } }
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
  const onLatest = async () => {
    const result = await item.refetch()
    if (result.data?.latestVersion) onSelectVersion(result.data.latestVersion)
  }
  return (
    <>
      {item.isError && <ErrorState error={item.error} retry={() => void item.refetch()} />}
      <header className="content-detail-heading">
        <div><span className="content-eyebrow">Материал</span><h2 title={publicId}>{publicId.slice(0, 8)}</h2></div>
        <span className="content-active-label">{item.data.activeVersion === null ? 'Без активной версии' : `Активная · v${item.data.activeVersion}`}</span>
      </header>
      <div className="content-toolbar">
        <label className="content-select-label">Версия
          <select aria-label="Версия контента" value={version ?? ''} className="content-select" onChange={event => onSelectVersion(event.target.value)}>
            {!version && <option value="">Загрузка…</option>}
            {version && !versions.has(version) && <option value={version}>v{version}</option>}
            {ordered.map(row => <option key={row.id} value={row.version}>v{row.version}{row.version === item.data.activeVersion ? ' · активная' : ''}{row.version === item.data.latestVersion ? ' · последняя' : ''}</option>)}
          </select>
        </label>
        {history.hasNextPage && <button type="button" className="content-action compact" disabled={history.isFetchingNextPage} onClick={() => void history.fetchNextPage()}>Ещё версии</button>}
        <div className="content-toolbar-actions">
          <button type="button" className="content-action" disabled={!revision.data || sessionDirty || sessionSaving || fileBusy || activation.isPending || version === item.data.activeVersion}
            title={sessionDirty ? 'Сохраните изменения' : undefined} onClick={() => activation.mutate(version)}>Сделать активной</button>
          <button type="button" className="content-action" disabled={item.data.activeVersion === null || sessionDirty || sessionSaving || fileBusy || activation.isPending}
            onClick={() => activation.mutate(null)}>Снять активную</button>
        </div>
      </div>
      {activation.isError && <ErrorState error={activation.error} />}
      {activation.isSuccess && <span className="content-operation-status" role="status">{activation.data.version === null ? 'Активная версия снята' : `Активная версия · v${activation.data.version}`}</span>}
      {history.isError && <ErrorState error={history.error} retry={() => void history.refetch()} />}
      {error ? <ErrorState error={error} retry={() => { if (revision.data) { void schema.refetch(); void graph.refetch() } else void revision.refetch() }} /> : loading || !initial?.draft || !revision.data || !schema.data ? <Loading /> : (
        <RevisionSession key={revision.data.id} revision={revision.data} item={item.data} schema={schema.data} original={initial.draft}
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
  onLatest: () => void
  onFileBusy: (value: boolean) => void
  onSaving: (value: boolean) => void
  disabled: boolean
}

function RevisionSession({ revision, item, schema, original, onDirty, onBusy, onSaved, onLatest, onFileBusy, onSaving, disabled }: RevisionSessionProps) {
  const queryClient = useQueryClient()
  const [draft, setDraft] = useState(original)
  const [expectedLatest] = useState(() => BigInt(item.latestVersion ?? '0') > BigInt(revision.version) ? item.latestVersion! : revision.version)
  const [fileBusy, setFileBusy] = useState(false)
  const dirty = !draftEquals(original, draft)
  const issues = useMemo(() => validateDraft(draft, schema), [draft, schema])
  const save = useMutation({
    mutationFn: () => createContentRevision(item.publicId, { baseVersion: revision.version, expectedLatestVersion: expectedLatest, changes: getReplacements(original, draft) }),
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
  const change = (next: DraftNode) => { setDraft(next); onDirty(!draftEquals(original, next)); save.reset() }
  return (
    <form className="content-edit-form" onSubmit={event => {
      event.preventDefault()
      if (issues.length === 0 && !fileBusy && !save.isPending && (dirty || revision.version !== expectedLatest)) save.mutate()
    }}>
      <div className="content-schema-reference"><span>Схема v{schema.version}</span><time dateTime={revision.createdAt}>{new Date(revision.createdAt).toLocaleString('ru-RU')}</time></div>
      <ContentEditor schema={schema} value={draft} onChange={change} issues={issues} sessionKey={`${item.publicId}:${revision.version}`}
        disabled={disabled || save.isPending} onBusyChange={value => { setFileBusy(value); onFileBusy(value); onBusy(`file:${revision.id}`, value) }} />
      {save.isError && <ErrorState error={save.error}>{isContentConflict(save.error) && <button type="button" className="content-action" onClick={onLatest}>Открыть последнюю</button>}</ErrorState>}
      <footer className="content-form-actions">
        <span className="content-draft-status" role="status">{save.isPending ? 'Сохранение…' : dirty ? 'Есть изменения' : `Версия ${revision.version}`}</span>
        <button type="button" className="content-action" disabled={!dirty || save.isPending || fileBusy || disabled} onClick={() => change(original)}>Сбросить</button>
        <button type="submit" className="content-action primary" disabled={save.isPending || disabled || fileBusy || issues.length > 0 || (!dirty && revision.version === expectedLatest)}>
          {save.isPending ? 'Сохранение…' : !dirty && revision.version !== expectedLatest ? 'Восстановить версию' : 'Сохранить версию'}
        </button>
      </footer>
    </form>
  )
}

function CreationWorkspace({ onDirty, onBusy, onSaved }: Actions) {
  const queryClient = useQueryClient()
  const [modelId, setModelId] = useState('')
  const [versionChoice, setModelVersionId] = useState('')
  const [typeId, setTypeId] = useState('')
  const [draft, setDraft] = useState<DraftNode | null>(null)
  const [original, setOriginal] = useState<DraftNode | null>(null)
  const [formError, setFormError] = useState<unknown>(null)
  const [fileBusy, setFileBusy] = useState(false)
  const models = useInfiniteQuery({ queryKey: ['content', 'models'], initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam, signal }) => listModels(pageParam, signal), getNextPageParam: page => page.nextCursor ?? undefined })
  const allModels = models.data?.pages.flatMap(page => page.items) ?? []
  const model = allModels.find(row => row.publicId === modelId)
  const versions = useInfiniteQuery({ queryKey: ['content', 'model-versions', modelId], enabled: !!modelId,
    initialPageParam: undefined as string | undefined, queryFn: ({ pageParam, signal }) => listModelVersions(modelId, pageParam, signal),
    getNextPageParam: page => page.nextCursor ?? undefined })
  const allVersions = useMemo(() => versions.data?.pages.flatMap(page => page.items) ?? [], [versions.data])
  const preferredVersion = allVersions.find(row => row.version === (model?.activeVersion ?? model?.latestVersion))
  const modelVersionId = versionChoice || preferredVersion?.id || (!versions.hasNextPage ? allVersions[0]?.id : '') || ''
  const { hasNextPage: moreModelVersions, isFetchingNextPage: fetchingModelVersions, fetchNextPage: fetchMoreModelVersions } = versions
  const selectedVersion = allVersions.find(row => row.id === modelVersionId)
  const schema = useQuery({ queryKey: ['content', 'schema', modelVersionId], enabled: !!modelVersionId,
    queryFn: ({ signal }) => getSchema(modelVersionId, signal), staleTime: Infinity })
  const dirty = draft !== null && original !== null && !draftEquals(original, draft)
  const issues = useMemo(() => draft && schema.data ? validateDraft(draft, schema.data) : [], [draft, schema.data])
  const save = useMutation({ mutationFn: () => createContent({ modelVersionId, typeDefinitionId: typeId, root: toValueInput(draft!) }),
    onMutate: () => onBusy('create', true), onSuccess: result => { onBusy('create', false); onDirty(false); onSaved(result, true) },
    onSettled: () => onBusy('create', false) })
  const activation = useMutation({ mutationFn: (version: string | null) => activateModel(modelId, { version, expectedSequence: model!.activeSequence }),
    onMutate: () => onBusy('model-activation', true), onSuccess: () => { void queryClient.invalidateQueries({ queryKey: ['content', 'models'] }) },
    onError: () => { void models.refetch() }, onSettled: () => onBusy('model-activation', false) })
  useEffect(() => () => { onDirty(false); onBusy('create', false); onBusy('create-file', false); onBusy('model-activation', false) }, [onBusy, onDirty])
  useEffect(() => {
    if (model && !versionChoice && !preferredVersion && allVersions.length > 0 && moreModelVersions && !fetchingModelVersions) void fetchMoreModelVersions()
  }, [model, versionChoice, preferredVersion, allVersions.length, moreModelVersions, fetchingModelVersions, fetchMoreModelVersions])
  const clearDraft = () => { setDraft(null); setOriginal(null); setTypeId(''); setFormError(null); onDirty(false); save.reset() }
  const changeDraft = (next: DraftNode) => { setDraft(next); onDirty(original !== null && !draftEquals(original, next)); save.reset() }
  if (models.isPending) return <Loading />
  if (models.isError) return <ErrorState error={models.error} retry={() => void models.refetch()} />
  return (
    <>
      <header className="content-detail-heading"><div><span className="content-eyebrow">Создание</span><h2>Новый материал</h2></div></header>
      {allModels.length === 0 ? <div className="content-placeholder"><h2>Схем пока нет</h2></div> : (
        <>
          <div className="content-creation-selectors">
            <label className="content-select-label">Схема
              <select className="content-select" aria-label="Схема" value={modelId} disabled={dirty || fileBusy || save.isPending || activation.isPending} onChange={event => {
                setModelId(event.target.value); setModelVersionId(''); clearDraft(); activation.reset()
              }}><option value="">Выберите схему</option>{allModels.map(row => <option key={row.id} value={row.publicId}>{row.code}</option>)}</select>
            </label>
            <label className="content-select-label">Версия схемы
              <select className="content-select" aria-label="Версия схемы" value={modelVersionId} disabled={!model || dirty || fileBusy || save.isPending || activation.isPending} onChange={event => {
                setModelVersionId(event.target.value); clearDraft(); activation.reset()
              }}><option value="">{versions.isFetching ? 'Загрузка…' : 'Выберите версию'}</option>
                {allVersions.map(row => <option key={row.id} value={row.id}>v{row.version}{row.version === model?.activeVersion ? ' · активная' : ''}</option>)}
              </select>
            </label>
            <label className="content-select-label">Тип
              <select className="content-select" aria-label="Тип материала" value={typeId} disabled={!schema.data || dirty || fileBusy || save.isPending || activation.isPending} onChange={event => {
                setTypeId(event.target.value); setModelVersionId(modelVersionId); setFormError(null); save.reset()
                if (!event.target.value) { setDraft(null); setOriginal(null); return }
                try { const initial = createDraft(schema.data!, event.target.value); setDraft(initial); setOriginal(initial) }
                catch (error) { setFormError(error); setDraft(null); setOriginal(null) }
              }}><option value="">{schema.isFetching ? 'Загрузка…' : 'Выберите тип'}</option>
                {schema.data?.types.map(type => <option key={type.id} value={type.id}>{type.code}</option>)}
              </select>
            </label>
          </div>
          <div className="content-creation-tools">
            {models.hasNextPage && <button type="button" className="content-action compact" disabled={models.isFetchingNextPage} onClick={() => void models.fetchNextPage()}>Ещё схемы</button>}
            {versions.hasNextPage && <button type="button" className="content-action compact" disabled={versions.isFetchingNextPage} onClick={() => void versions.fetchNextPage()}>Ещё версии схемы</button>}
            {model && selectedVersion && <>
              <span className="content-active-label">{model.activeVersion === null ? 'Без активной схемы' : `Активная схема · v${model.activeVersion}`}</span>
              <button type="button" className="content-action compact" disabled={activation.isPending || save.isPending || fileBusy || selectedVersion.version === model.activeVersion}
                onClick={() => activation.mutate(selectedVersion.version)}>Сделать схему активной</button>
              <button type="button" className="content-action compact" disabled={activation.isPending || save.isPending || fileBusy || model.activeVersion === null}
                onClick={() => activation.mutate(null)}>Снять активную схему</button>
            </>}
          </div>
          {(versions.isError || schema.isError || formError) && <ErrorState error={versions.error ?? schema.error ?? formError} retry={() => { if (modelVersionId) void schema.refetch(); if (modelId) void versions.refetch() }} />}
          {activation.isError && <ErrorState error={activation.error} />}
          {activation.isSuccess && <span className="content-operation-status" role="status">Выбор схемы сохранён</span>}
          {draft && schema.data && <form className="content-edit-form" onSubmit={event => {
            event.preventDefault(); if (issues.length === 0 && !fileBusy && !save.isPending && !activation.isPending) save.mutate()
          }}>
            <ContentEditor schema={schema.data} value={draft} onChange={changeDraft} issues={issues} disabled={save.isPending || activation.isPending}
              sessionKey={`create:${modelVersionId}:${typeId}`} onBusyChange={value => { setFileBusy(value); onBusy('create-file', value) }} />
            {save.isError && <ErrorState error={save.error} />}
            <footer className="content-form-actions">
              <span className="content-draft-status" role="status">{save.isPending ? 'Создание…' : dirty ? 'Есть изменения' : ''}</span>
              <button type="button" className="content-action" disabled={!dirty || fileBusy || save.isPending || activation.isPending} onClick={() => { if (original) changeDraft(original) }}>Сбросить</button>
              <button type="submit" className="content-action primary" disabled={issues.length > 0 || fileBusy || save.isPending || activation.isPending}>{save.isPending ? 'Создание…' : 'Создать материал'}</button>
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
