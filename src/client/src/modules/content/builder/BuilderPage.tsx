import { useQueries, useQuery } from '@tanstack/react-query'
import { Link, useSearchParams } from 'react-router'
import { ChevronRightIcon } from '../../../ui/icons.tsx'
import { contentErrorMessage } from '../api.ts'
import { TypeCatalog } from '../components/TypeCatalog.tsx'
import { VersionEditor } from '../components/VersionEditor.tsx'
import { directory, typeAddress } from '../components/type-directory.ts'
import { WidgetPreview } from '../widgets/WidgetPreview.tsx'
import type { Blueprint, BlueprintKind } from './contracts.ts'
import { blueprintCatalog, blueprintVersion, fieldTypes, saveBlueprint } from './api.ts'
import { blueprintIssue, newBlueprint, references, toBlueprint } from './model.ts'
import { Composition } from './Composition.tsx'
import '../fields/fields.css'
import '../fields/settings.css'
import './builder.css'

function Usages({ kind, id, back }: { kind: BlueprintKind; id: string; back: string }) {
  const parents: BlueprintKind[] = kind === 'widget' ? ['widget', 'page', 'site'] : ['site']
  const catalogs = useQueries({ queries: parents.map(blueprintCatalog) })
  const failed = catalogs.find(query => query.isError)
  if (failed) return <p role="alert">{contentErrorMessage(failed.error)} <button type="button" onClick={() => failed.refetch()}>Повторить</button></p>
  if (catalogs.some(query => query.isPending)) return <p role="status">Загрузка…</p>
  const links = catalogs.flatMap((catalog, i) => references(catalog.data ?? [], id).map(({ row, version, name }) => {
    const parent = parents[i]
    const path = typeAddress(parent, { [parent]: row.publicId, version, focus: id, back })
    return <Link key={path} to={path} className="field-row field-type">
      <strong>{name}</strong><span>{parent === 'site' ? 'Тип сайта' : parent === 'widget' ? 'Виджет' : 'Страница'}</span><span>v{version}</span><ChevronRightIcon />
    </Link>
  }))
  return links.length ? <div className="field-table">{links}</div> : <p>Пока не используется</p>
}

function members(draft: Blueprint, version: string) {
  return draft.fields.map(definition => ({ publicId: definition.code, definition, version }))
}

export default function BuilderPage({ kind }: { kind: BlueprintKind }) {
  const [params] = useSearchParams()
  const id = params.get(kind) ?? ''
  const creating = !id && params.get('new') === '1'
  const editing = !!id || creating
  const catalog = useQuery(blueprintCatalog(kind))
  const row = catalog.data?.find(entry => entry.publicId === id)
  const version = row ? params.get('version') || row.latestVersion : ''
  const basis = useQuery(blueprintVersion(kind, id, version))
  const types = useQuery({ ...fieldTypes, enabled: editing })
  const widgets = useQuery({ ...blueprintCatalog('widget'), enabled: editing && kind !== 'widget' })
  const pages = useQuery({ ...blueprintCatalog('page'), enabled: editing && kind === 'site' })
  const labels = directory[kind]
  const back = <Link to={typeAddress(kind, {})} className="field-link">‹ {labels.title}</Link>
  const queries = [catalog, basis, types, widgets, pages].filter(query => query.isEnabled)
  const failed = queries.find(query => query.isError)
  if (failed) return <section className="fields">
    {editing && back}
    <p role="alert">{contentErrorMessage(failed.error)}</p>
    <button className="field-button" type="button" onClick={() => failed.refetch()}>Повторить</button>
  </section>
  if (id && !row && catalog.isSuccess && !catalog.isFetching) return <section className="fields">
    {back}<p role="alert">Тип не найден. Выберите другой тип из каталога.</p>
  </section>
  if (!catalog.data || queries.some(query => query.isPending)) return <p role="status">Загрузка…</p>
  if (!editing) return <TypeCatalog kind={kind} rows={catalog.data} />
  if (!types.data || (id && (!row || !basis.data))) return <p role="status">Загрузка…</p>

  const widgetCatalog = kind === 'widget' ? catalog.data : widgets.data ?? []
  const tabs = [['composition', 'Состав']]
  if (kind === 'widget') tabs.push(['preview', 'Проверка'])
  return <VersionEditor key={[kind, id, version].join(':')} kind={kind} row={row} version={version}
    basis={basis.data ?? newBlueprint(kind)} tabs={tabs}
    validate={draft => blueprintIssue(draft, catalog.data, id, types.data)}
    persist={(draft, expected) => saveBlueprint(toBlueprint(draft, types.data), id, version, expected)}
    composition={({ draft, change, address, focus, actions }) => <Composition key={focus} id={id} draft={draft} change={change}
      back={address} focus={focus} actions={actions} creating={creating}
      types={types.data} pages={pages.data ?? []} widgets={widgetCatalog} />}
    usages={kind !== 'site' ? address => <Usages id={id} kind={kind} back={address} /> : undefined}>
    {({ draft }) => <WidgetPreview blueprint={draft} members={members(draft, version)} />}
  </VersionEditor>
}
