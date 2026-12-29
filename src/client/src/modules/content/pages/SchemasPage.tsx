import { PublishButton } from '../components/PublishButton.tsx'
import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ReactNode } from 'react'
import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useSearchParams } from 'react-router'
import { ModelIcon } from '../../../ui/icons.tsx'
import { activateModel, contentErrorMessage, isContentConflict, listModels, listModelVersions } from '../api.ts'
import type { ModelSchemaDto, ModelSummaryDto } from '../contracts.ts'
import { createSchema, createSchemaVersion, getModel, getSchemaCatalog, getSchemaVersion } from '../schema/api.ts'
import type { SchemaCatalogDto, SchemaDraft } from '../schema/contracts.ts'
import { fromSchema, newSchemaDraft, schemaDraftEquals, toSchemaTypes, validateSchemaDraft } from '../schema/model.ts'
import { SchemaEditor } from '../schema/SchemaEditor.tsx'
import { useSchemaGuard } from '../schema/use-schema-guard.tsx'
import './content-page.css'
import './schema-page.css'

interface Actions {
  onDirty: (value: boolean) => void
  onBusy: (key: string, value: boolean) => void
  onSaved: (schema: ModelSchemaDto, created?: boolean) => void
}

export default function SchemasPage() {
  const [params, setParams] = useSearchParams()
  const back = params.get('back')
  const fromPages = back === '/pages' || back?.startsWith('/pages?')
  const fromWidgets = back === '/widgets' || back?.startsWith('/widgets?')
  const fromField = !!back?.startsWith('/fields?') && !!params.get('focus')
  const publicId = params.get('schema')
  const version = params.get('version')
  const creating = params.get('new') === '1'
  const [notice, setNotice] = useState('')
  const [filter, setFilter] = useState('')
  const { onDirty, onBusy, dialog, discardSequence } = useSchemaGuard()
  const queryClient = useQueryClient()
  const models = useInfiniteQuery({ queryKey: ['content', 'models'], initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam, signal }) => listModels(pageParam, signal), getNextPageParam: page => page.nextCursor ?? undefined })
  const catalog = useQuery({ queryKey: ['schemas', 'catalog'], queryFn: ({ signal }) => getSchemaCatalog(signal), staleTime: Infinity })
  const rows = models.data?.pages.flatMap(page => page.items) ?? []
  const visible = rows.filter(row => row.code.toLowerCase().includes(filter.toLowerCase()))
  const onSaved = useCallback((schema: ModelSchemaDto, created = false) => {
    onDirty(false)
    void queryClient.invalidateQueries({ queryKey: ['field-usages'] })
    queryClient.setQueryData(['schemas', 'version', schema.modelPublicId, schema.version], schema)
    void queryClient.invalidateQueries({ queryKey: ['content', 'models'] })
    void queryClient.invalidateQueries({ queryKey: ['content', 'model-versions', schema.modelPublicId] })
    void queryClient.invalidateQueries({ queryKey: ['schemas', 'model', schema.modelPublicId] })
    setNotice(created ? 'Схема создана' : `Версия схемы ${schema.version} сохранена`)
    setParams({ schema: schema.modelPublicId, version: schema.version })
  }, [onDirty, queryClient, setParams])
  useEffect(() => {
    if (!notice) return
    const timeout = window.setTimeout(() => setNotice(''), 8_000)
    return () => window.clearTimeout(timeout)
  }, [notice])
  const editing = creating || !!publicId
  return (
    <section className={`content-workspace schema-workspace${editing ? ' editing' : ''}`} aria-label="Схемы контента">
      {(fromField || fromPages || fromWidgets) && back ? <div className="content-heading">
        <Link className="designer-link" to={back}>{fromPages ? '‹ Страницы' : fromWidgets ? '‹ Виджеты' : '‹ Где используется'}</Link>
        <button type="button" className="designer-link" onClick={() => {
          const next = new URLSearchParams(params)
          next.delete('back')
          setParams(next)
        }}>Все типы схемы</button>
      </div> : <div className="content-heading">{editing ? <button type="button" className="designer-link" onClick={() => setParams({})}>‹ Список схем</button> : <div><span className="content-eyebrow">Структура контента</span><h1>Схемы</h1></div>}
        <button type="button" className="content-action primary" onClick={() => setParams({ new: '1' })}>Новая схема</button></div>}
      {notice && <div className="content-notice" role="status">{notice}</div>}
      <div className="content-layout schema-workspace-layout">
        {!editing && <aside className="content-inventory" aria-label="Схемы">
          <div className="content-inventory-heading"><h2>Схемы</h2><span>{rows.length}{models.hasNextPage ? '+' : ''}</span></div>
          <label className="content-search-label"><span className="sr-only">Найти схему</span><input className="content-search" placeholder="Найти схему" value={filter} onChange={event => setFilter(event.target.value)} /></label>
          {models.isPending ? <Loading /> : <>
            {models.isError && <ErrorState error={models.error} retry={() => void models.refetch()} />}
            <div className="content-material-list">
              {visible.map(row => <button type="button" key={row.id} className={`content-material${row.publicId === publicId && !creating ? ' selected' : ''}`}
                aria-current={row.publicId === publicId && !creating ? 'true' : undefined} onClick={() => setParams({ schema: row.publicId })}>
                <ModelIcon className="content-material-icon" /><span className="content-material-copy"><strong title={row.code}>{row.code}</strong><span>Версия {row.latestVersion ?? '-'}</span></span>
                {row.activeVersion !== null && <span className="content-version-badge" title={`Опубликована версия ${row.activeVersion}`}>v{row.activeVersion}</span>}
              </button>)}
              {visible.length === 0 && !models.isError && <p className="content-empty-label">{filter ? 'Схемы не найдены' : 'Схем пока нет'}</p>}
            </div>
            {models.hasNextPage && <button type="button" className="content-action content-load-more" disabled={models.isFetchingNextPage} onClick={() => void models.fetchNextPage()}>Ещё схемы</button>}
          </>}
        </aside>}
        <div className="content-detail schema-detail">
          {catalog.isPending ? <Loading /> : catalog.isError ? <ErrorState error={catalog.error} retry={() => void catalog.refetch()} /> : creating ? (
            <SchemaSession key={`new:${discardSequence}`} catalog={catalog.data} onDirty={onDirty} onBusy={onBusy} onSaved={onSaved} />
          ) : publicId ? <SchemaWorkspace key={`${publicId}:${discardSequence}`} publicId={publicId} version={version} catalog={catalog.data}
            onSelectVersion={next => setParams({ schema: publicId, version: next })}
            onResolveVersion={next => setParams({ schema: publicId, version: next }, { replace: true })}
            onDirty={onDirty} onBusy={onBusy} onSaved={onSaved} /> : (
              <div className="content-placeholder"><ModelIcon className="content-placeholder-icon" /><h2>Схема не выбрана</h2></div>
          )}
        </div>
      </div>
      {dialog}
    </section>
  )
}

interface WorkspaceProps extends Actions {
  publicId: string
  version: string | null
  catalog: SchemaCatalogDto
  onSelectVersion: (version: string) => void
  onResolveVersion: (version: string) => void
}

function SchemaWorkspace({ publicId, version, catalog, onSelectVersion, onResolveVersion, onDirty, onBusy, onSaved }: WorkspaceProps) {
  const queryClient = useQueryClient()
  const [sessionDirty, setSessionDirty] = useState(false)
  const [sessionSaving, setSessionSaving] = useState(false)
  const [fileBusy, setFileBusy] = useState(false)
  const reportDirty = useCallback((value: boolean) => { setSessionDirty(value); onDirty(value) }, [onDirty])
  const model = useQuery({ queryKey: ['schemas', 'model', publicId], queryFn: ({ signal }) => getModel(publicId, signal) })
  const history = useInfiniteQuery({ queryKey: ['content', 'model-versions', publicId], initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam, signal }) => listModelVersions(publicId, pageParam, signal), getNextPageParam: page => page.nextCursor ?? undefined })
  const schema = useQuery({ queryKey: ['schemas', 'version', publicId, version], enabled: version !== null,
    queryFn: ({ signal }) => getSchemaVersion(publicId, version!, signal), staleTime: Infinity })
  const activation = useMutation({ mutationFn: (target: string | null) => activateModel(publicId, { version: target, expectedSequence: model.data!.activeSequence }),
    onMutate: () => onBusy(`schema-activate:${publicId}`, true), onSuccess: result => {
      queryClient.setQueryData<ModelSummaryDto>(['schemas', 'model', publicId], old => old ? { ...old, activeVersion: result.version, activeSequence: result.sequence } : old)
      void queryClient.invalidateQueries({ queryKey: ['content', 'models'] })
      void queryClient.invalidateQueries({ queryKey: ['field-targets'] })
      void queryClient.invalidateQueries({ queryKey: ['field-usages'] })
    }, onError: () => { void model.refetch() }, onSettled: () => onBusy(`schema-activate:${publicId}`, false) })
  useEffect(() => { if (!version && model.data?.latestVersion) onResolveVersion(model.data.latestVersion) }, [version, model.data?.latestVersion, onResolveVersion])
  useEffect(() => () => onBusy(`schema-activate:${publicId}`, false), [onBusy, publicId])
  if (model.isPending) return <Loading />
  if (!model.data) return <ErrorState error={model.error} retry={() => void model.refetch()} />
  if (!model.data.latestVersion) return <div className="content-placeholder"><h2>Версий схемы пока нет</h2></div>
  const allVersions = new Map((history.data?.pages.flatMap(page => page.items) ?? []).map(row => [row.version, row.id]))
  if (schema.data) allVersions.set(schema.data.version, schema.data.id)
  const ordered = [...allVersions.entries()].sort(([a], [b]) => BigInt(a) > BigInt(b) ? -1 : BigInt(a) < BigInt(b) ? 1 : 0)
  const disabled = sessionDirty || sessionSaving || fileBusy || activation.isPending
  const openLatest = async () => { const result = await model.refetch(); if (result.data?.latestVersion) onSelectVersion(result.data.latestVersion) }
  return <>
    {model.isError && <ErrorState error={model.error} retry={() => void model.refetch()} />}
    <header className="content-detail-heading"><div><span className="content-eyebrow">Схема</span><h2>{model.data.code}</h2></div>
      <span className="content-active-label">{model.data.activeVersion === null ? 'Нет опубликованной версии' : `Опубликована v${model.data.activeVersion}`}</span></header>
    <div className="content-toolbar">
      <label className="content-select-label">Версия<select aria-label="Версия схемы" className="content-select" value={version ?? ''} onChange={event => onSelectVersion(event.target.value)}>
        {!version && <option value="">Загрузка…</option>}{version && !allVersions.has(version) && <option value={version}>v{version}</option>}
        {ordered.map(([number, id]) => <option key={id} value={number}>v{number}{number === model.data.activeVersion ? ' · опубликована' : ''}{number === model.data.latestVersion ? ' · последняя' : ''}</option>)}
      </select></label>
      {history.hasNextPage && <button type="button" className="content-action compact" disabled={history.isFetchingNextPage} onClick={() => void history.fetchNextPage()}>Ещё версии</button>}
      <div className="content-toolbar-actions">
        <PublishButton version={version} publishedVersion={model.data.activeVersion} onChange={activation.mutate}
          disabled={disabled || !schema.data} dirty={sessionDirty} />
      </div>
    </div>
    {activation.isError && <ErrorState error={activation.error} />}
    {activation.isSuccess && <span role="status" className="content-operation-status">{activation.data.version === null ? 'Версия снята с публикации' : `Опубликована версия v${activation.data.version}`}</span>}
    {history.isError && <ErrorState error={history.error} retry={() => void history.refetch()} />}
    {schema.isError ? <ErrorState error={schema.error} retry={() => void schema.refetch()} /> : !version || schema.isPending || !schema.data ? <Loading /> : (
      <SchemaSession key={schema.data.id} catalog={catalog} basis={schema.data} model={model.data} disabled={activation.isPending}
        onDirty={reportDirty} onBusy={onBusy} onSaved={onSaved} onSaving={setSessionSaving} onFileBusy={setFileBusy} onLatest={() => void openLatest()} />
    )}
  </>
}

interface SessionProps extends Actions {
  catalog: SchemaCatalogDto
  basis?: ModelSchemaDto
  model?: ModelSummaryDto
  disabled?: boolean
  onSaving?: (value: boolean) => void
  onFileBusy?: (value: boolean) => void
  onLatest?: () => void
}

function SchemaSession({ catalog, basis, model, disabled = false, onDirty, onBusy, onSaved, onSaving, onFileBusy, onLatest }: SessionProps) {
  const queryClient = useQueryClient()
  const [original] = useState(() => basis && model ? fromSchema(basis, model.code) : newSchemaDraft())
  const [draft, setDraft] = useState<SchemaDraft>(original)
  const [pendingEdit, setPendingEdit] = useState(false)
  const [expectedLatest] = useState(() => basis ? BigInt(model?.latestVersion ?? '0') > BigInt(basis.version) ? model!.latestVersion! : basis.version : '0')
  const [fileBusy, setFileBusy] = useState(false)
  const creating = !basis
  const sessionKey = basis?.id ?? 'new-schema'
  const dirty = !schemaDraftEquals(original, draft)
  const issues = useMemo(() => validateSchemaDraft(draft, catalog, creating), [draft, catalog, creating])
  const save = useMutation({ mutationFn: () => basis ? createSchemaVersion(basis.modelPublicId, {
    baseVersion: basis.version, expectedLatestVersion: expectedLatest, types: toSchemaTypes(draft), designer: draft.designer,
  }) : createSchema({ code: draft.code, types: toSchemaTypes(draft), designer: draft.designer }),
    onMutate: () => { onSaving?.(true); onBusy(`schema-save:${sessionKey}`, true) },
    onSuccess: result => { onSaving?.(false); onBusy(`schema-save:${sessionKey}`, false); onDirty(false); onSaved(result, creating) },
    onError: error => {
      if (isContentConflict(error)) {
        void queryClient.invalidateQueries({ queryKey: ['content', 'models'] })
      void queryClient.invalidateQueries({ queryKey: ['field-targets'] })
      void queryClient.invalidateQueries({ queryKey: ['field-usages'] })
        if (basis) {
          void queryClient.invalidateQueries({ queryKey: ['schemas', 'model', basis.modelPublicId] })
          void queryClient.invalidateQueries({ queryKey: ['content', 'model-versions', basis.modelPublicId] })
        }
      }
    },
    onSettled: () => { onSaving?.(false); onBusy(`schema-save:${sessionKey}`, false) } })
  useEffect(() => () => { onDirty(false); onSaving?.(false); onFileBusy?.(false); onBusy(`schema-save:${sessionKey}`, false); onBusy(`schema-file:${sessionKey}`, false) }, [onDirty, onBusy, onSaving, onFileBusy, sessionKey])
  const change = (next: SchemaDraft) => { setDraft(next); onDirty(!schemaDraftEquals(original, next)); save.reset() }
  const codeIssues = issues.filter(issue => issue.path === '/code')
  const restoring = !!basis && !dirty && basis.version !== expectedLatest
  const canSave = !pendingEdit && !disabled && !save.isPending && !fileBusy && issues.length === 0 && (creating || dirty || restoring)
  return <>
    <div className="content-edit-form schema-edit-form">
      <div className="designer-session">
      {creating && <label className="schema-code-label">Код схемы<input aria-label="Код схемы" className="content-search" value={draft.code} maxLength={catalog.limits.maxCodeLength}
        readOnly={!creating} disabled={pendingEdit || disabled || save.isPending || fileBusy} aria-invalid={draft.code && codeIssues.length > 0 || undefined}
        onChange={event => change({ ...draft, code: event.target.value })} placeholder="articles" autoComplete="off" spellCheck={false} /></label>}
      {draft.code && codeIssues.map((issue, index) => <p key={index} className="content-field-error" role="alert">{issue.message}</p>)}
      <footer className="content-form-actions"><span className="content-draft-status" role="status">{save.isPending ? 'Сохранение…' : dirty ? 'Есть изменения' : basis ? `Версия ${basis.version}` : ''}</span>
        <button type="button" className="content-action" disabled={pendingEdit || !dirty || save.isPending || fileBusy || disabled} onClick={() => change(original)}>Сбросить</button>
        <button type="button" className="content-action primary" disabled={!canSave} onClick={() => save.mutate()}>{save.isPending ? 'Сохранение…' : creating ? 'Создать схему' : restoring ? 'Восстановить версию' : 'Сохранить версию'}</button>
      </footer>
      </div>
      {save.isError && <ErrorState error={save.error} message={creating && isContentConflict(save.error) ? 'Схема с таким кодом уже существует.' : undefined}>
        {!creating && isContentConflict(save.error) && onLatest && <button type="button" className="content-action" onClick={onLatest}>Открыть последнюю</button>}
      </ErrorState>}
      <SchemaEditor value={draft} onPendingChange={pending => { setPendingEdit(pending); onDirty(pending || dirty) }} catalog={catalog} onChange={change} disabled={disabled || save.isPending} issues={issues}
        sessionKey={sessionKey} onBusyChange={value => { setFileBusy(value); onFileBusy?.(value); onBusy(`schema-file:${sessionKey}`, value) }} />
    </div>
  </>
}

function Loading() { return <div className="content-loading" role="status">Загрузка…</div> }
function ErrorState({ error, retry, children, message }: { error: unknown; retry?: () => void; children?: ReactNode; message?: string }) {
  return <div className="content-alert" role="alert"><span>{message ?? contentErrorMessage(error)}</span>{retry && <button type="button" className="content-action" onClick={retry}>Повторить</button>}{children}</div>
}
