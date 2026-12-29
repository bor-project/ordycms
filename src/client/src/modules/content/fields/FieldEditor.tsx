import { PublishButton } from '../components/PublishButton.tsx'
import { useEffect, useRef, useState } from 'react'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Link, useNavigate, useSearchParams } from 'react-router'
import { contentErrorMessage, isContentConflict } from '../api.ts'
import { activateField, fieldCatalog, fieldHistory, saveField } from './api.ts'
import { fieldKinds, slug } from './contracts.ts'
import type { FieldDefinition, FieldKind, FieldSummary, FieldVersion } from './contracts.ts'
import { History, Usages } from './FieldLinks.tsx'
import { Advanced, Settings, ValueCheck } from './FieldSettings.tsx'
import { ListCheck } from './ListCheck.tsx'
import { ListSettings } from './ListSettings.tsx'
import { fieldAddress, listDefaults, listIssue } from './model.ts'
import type { TrialItem } from './model.ts'
import { defaultSettings, settingsIssue } from './settings.ts'
import { useTargets } from './use-targets.ts'

interface Props {
  kind: FieldKind
  row?: FieldSummary
  basis?: FieldVersion
  versions: FieldVersion[]
  catalog: FieldSummary[]
}
interface Draft {
  field: FieldDefinition
  auto: boolean
  expected?: string
}

export function FieldEditor({ kind, row, basis, versions, catalog }: Props) {
  const [params, setParams] = useSearchParams()
  const navigate = useNavigate()
  const client = useQueryClient()
  const list = kind === 'list'
  const id = row?.publicId ?? ''
  const draftKey = ['field-draft', id, basis?.version, kind]
  const [original] = useState<FieldDefinition>(() => basis?.definition ?? {
    name: '', code: '', kind, ...defaultSettings(kind), ...list ? listDefaults : {},
  })
  const [draft, setDraft] = useState<Draft>(() => client.getQueryData<Draft>(draftKey)
    ?? { field: original, auto: !row, expected: row?.latestVersion })
  const { field } = draft
  const [attempted, setAttempted] = useState(false)
  const [samples, setSamples] = useState<TrialItem[]>([])
  const [notice, setNotice] = useState('')
  const form = useRef<HTMLDivElement>(null)
  const source = useTargets(catalog, id, field)
  const controls = { field, targets: source.targets, change }
  const dirty = JSON.stringify(field) !== JSON.stringify(original)
  const tabs: [string, string][] = [['basic', 'Основные']]
  if (list) tabs.push(['rules', 'Список'], ['test', 'Проверка'])
  tabs.push(['advanced', 'Дополнительно'])
  if (row) tabs.push(['usage', 'Где используется'], ['versions', 'Версии'])
  const tab = tabs.find(([key]) => key === params.get('tab'))?.[0] ?? 'basic'
  const back = params.get('back')
  const q = params.get('q') ?? ''
  const focus = params.get('focus') ?? ''
  const listProblem = list && !source.loading ? listIssue(field, source.targets, id) : ''
  const basicProblem = !field.name.trim() ? 'Укажите название поля.'
    : !/^[a-z][a-z0-9_]{0,116}$/.test(field.code)
      ? 'Начните код API с латинской буквы. Используйте строчные латинские буквы, цифры и подчёркивание.'
      : !row && catalog.some(item => item.code === field.code) ? 'Этот код API уже занят. Укажите другой код.' : ''
  const issue = basicProblem || listProblem || settingsIssue(field)
  const latest = row?.latestVersion
  const stale = dirty && draft.expected !== latest

  function update(next: Draft) {
    setNotice('')
    if (save.isError) save.reset()
    setDraft(next)
    if (JSON.stringify(next.field) === JSON.stringify(original)) client.removeQueries({ queryKey: draftKey })
    else client.setQueryData(draftKey, next)
  }
  function change(patch: Partial<FieldDefinition>) {
    if (patch.name != null && draft.auto) patch.code = slug(patch.name)
    if (patch.rules || patch.level) setSamples([])
    update({ ...draft, field: { ...field, ...patch } })
  }
  function selectTab(key: string) {
    const next = new URLSearchParams(params)
    next.set('tab', key)
    setParams(next, { replace: true })
  }
  function open(version: string) {
    const next = new URLSearchParams(params)
    next.set('version', version)
    next.delete('tab')
    setParams(next)
  }
  function refresh(result: FieldSummary) {
    client.setQueryData(fieldCatalog.queryKey, rows =>
      rows?.some(item => item.publicId === result.publicId)
        ? rows.map(item => item.publicId === result.publicId ? result : item) : [result, ...rows ?? []])
    void client.invalidateQueries({ queryKey: ['field-usages'] })
  }
  function conflict() {
    void client.invalidateQueries({ queryKey: fieldCatalog.queryKey })
    if (id) void client.invalidateQueries({ queryKey: fieldHistory(id).queryKey })
  }
  const save = useMutation({
    mutationFn: () => saveField({ ...field, name: field.name.trim() },
      row && { ...row, latestVersion: draft.expected! }, basis?.version),
    onError: error => { if (isContentConflict(error)) conflict() },
    onSuccess: result => {
      refresh(result)
      client.removeQueries({ queryKey: draftKey })
      client.removeQueries({ queryKey: fieldHistory(result.publicId).queryKey })
      navigate(fieldAddress({ field: result.publicId, version: result.latestVersion, tab: 'versions', q,
        back: back ?? '' }), { replace: true })
    },
  })
  const activate = useMutation({
    mutationFn: (version: string | null) => activateField(row!, version),
    onError: error => { if (isContentConflict(error)) conflict() },
    onSuccess: result => {
      refresh(result)
      setNotice(result.activeVersion ? 'Опубликована версия v' + result.activeVersion : 'Версия снята с публикации')
    },
  })
  const busy = save.isPending || activate.isPending
  useEffect(() => {
    if (!dirty && !busy) return
    const warn = (event: BeforeUnloadEvent) => { event.preventDefault() }
    window.addEventListener('beforeunload', warn)
    return () => window.removeEventListener('beforeunload', warn)
  }, [dirty, busy])
  useEffect(() => {
    if (focus && !source.loading) form.current?.querySelector('[data-highlight="true"]')?.scrollIntoView({ block: 'nearest' })
  }, [focus, source.loading])
  function submit() {
    setAttempted(true)
    if (basicProblem) selectTab('basic')
    else if (listProblem) selectTab('rules')
    else if (!issue && !busy && !stale) save.mutate()
  }
  const config = tab === 'basic' || tab === 'advanced'
  const preview = !['list', 'computed', 'join'].includes(field.kind)
  return <section className="fields">
    <div className="field-actions">
      {back?.startsWith('/pages?') && <Link className="field-link" to={back}>‹ К странице</Link>}
      {back?.startsWith('/widgets?') && <Link className="field-link" to={back}>‹ К виджету</Link>}
      {back?.startsWith('/fields?') && <Link className="field-link" to={back}>‹ Где используется</Link>}
      <Link className="field-link" to={fieldAddress({ q })}>‹ Поля</Link>
      {!row && <Link className="field-link" to={fieldAddress({ q, new: 'choose', back: back ?? '' })}>Выбрать другой тип</Link>}
    </div>
    <div className="field-line">
      <h1>{basis?.definition.name ?? 'Новое поле'}</h1>
      <div className="field-actions">
        <span>{fieldKinds[kind]}{basis && ' / v' + basis.version}
          {basis && basis.version === row?.activeVersion && ' (опубликована)'}</span>
        {row && basis && <PublishButton version={basis.version} publishedVersion={row.activeVersion}
          className="field-button" disabled={busy} dirty={dirty}
          onChange={version => { setNotice(''); activate.mutate(version) }} />}
      </div>
    </div>
    <nav className="field-tabs" aria-label="Настройки поля">
      {tabs.map(([key, title]) => <button key={key} type="button" aria-pressed={tab === key}
        disabled={busy} onClick={() => selectTab(key)}>{title}</button>)}
    </nav>
    {notice && <p role="status" className="field-success">{notice}</p>}
    {activate.isError && <p role="alert">{contentErrorMessage(activate.error)}</p>}
    {tab === 'versions' && row && basis ? <History versions={versions} row={row} open={open}
      selected={basis.version} busy={busy} />
      : tab === 'usage' && row ? <Usages row={row} catalog={catalog} back={'/fields?' + params} />
      : <div className="field-card" ref={form}>
        {source.error && <p role="alert">{contentErrorMessage(source.error)} <button type="button" onClick={source.retry}>Повторить</button></p>}
        <fieldset disabled={busy} className="field-stack">
          {config && <div className={preview ? 'field-split' : 'field-single'}>
            <div className="field-stack">
              {tab === 'basic' ? <>
                <div className="field-pair">
                  <label>Название<input autoFocus={!row} maxLength={160} value={field.name}
                    onChange={event => change({ name: event.target.value })} /></label>
                  <label>Код API<input maxLength={117} readOnly={!!row} value={field.code}
                    onChange={event => update({ ...draft, auto: !event.target.value, field: { ...field, code: event.target.value } })} /></label>
                </div>
                {list ? <label className="field-check"><input type="checkbox" checked={!!field.required}
                  onChange={event => change({ required: event.target.checked })} />Обязательное поле</label>
                  : <Settings {...controls} highlight={focus} />}
              </> : <Advanced {...controls} />}
            </div>
            {preview && <div className="field-preview"><ValueCheck {...controls} /></div>}
          </div>}
          {tab === 'rules' && <ListSettings {...controls} owner={id} highlight={focus} />}
          {tab === 'test' && (listProblem ? <p role="alert">{listProblem} <button type="button" className="field-link"
            onClick={() => selectTab('rules')}>Настроить список</button></p>
            : <ListCheck field={field} targets={source.targets} rows={samples} change={setSamples} />)}
        </fieldset>
        {attempted && issue && !(tab === 'rules' && issue === listProblem) && <p role="alert">{issue}</p>}
        {stale ? <p role="alert">Сохранена более новая версия. Откройте её и сверьте изменения.{' '}
          <button type="button" className="field-link" onClick={() => open(latest!)}>Открыть последнюю</button></p>
          : save.isError && <p role="alert">{!row && isContentConflict(save.error) ?
            'Такой код уже используется. Укажите другой код API.' : contentErrorMessage(save.error)}</p>}
        <footer className="field-line">
          <button type="button" disabled={busy || !dirty} className="field-button" onClick={() => {
            update({ field: original, auto: !row, expected: latest })
            setSamples([])
            setAttempted(false)
          }}>Сбросить</button>
          <div className="field-actions">
            {list && tab === 'rules' && <button type="button" className="field-button" onClick={() => selectTab('test')}>Проверить список</button>}
            <button type="button" className="field-button primary" onClick={submit}
              disabled={busy || stale || !!source.error || source.loading || (!!row && !dirty)}>
              {save.isPending ? 'Сохранение…' : row ? 'Сохранить версию' : 'Создать поле'}
            </button>
          </div>
        </footer>
      </div>}
  </section>
}
