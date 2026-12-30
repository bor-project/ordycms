import { useQuery } from '@tanstack/react-query'
import { Link, useSearchParams } from 'react-router'
import { contentErrorMessage } from '../api.ts'
import { ChevronRightIcon } from '../../../ui/icons.tsx'
import { typeAddress } from '../components/type-directory.ts'
import { siteCatalog } from '../site-builder/api.ts'
import { sitePlacements } from '../site-builder/model.ts'
import { FieldReferenceLinks } from '../components/FieldReferenceLinks.tsx'
import { TypeCatalog } from '../components/TypeCatalog.tsx'
import { VersionEditor } from '../components/VersionEditor.tsx'
import { fieldCatalog } from '../fields/api.ts'
import { fieldReferences } from '../fields/model.ts'
import { widgetCatalog } from '../widgets/api.ts'
import { pageCatalog, pageVersion, savePage } from './api.ts'
import type { PageDefinition, PageSummary } from './contracts.ts'
import { pageIssue } from './model.ts'
import { PageComposition } from './PageComposition.tsx'
import { PagePreview } from './PagePreview.tsx'
import '../fields/fields.css'
import '../widgets/widgets.css'
import './pages.css'

const empty: PageDefinition = { name: '', code: '', slots: [] }
const tabs = [['widgets', 'Состав'], ['preview', 'Проверка']]

function PageUsages({ row, back }: { row: PageSummary; back: string }) {
  const fields = useQuery(fieldCatalog)
  const sites = useQuery(siteCatalog)
  if (fields.isPending || sites.isPending) return <p role="status">Загрузка…</p>
  const links = fieldReferences(row, fields.data ?? [])
  const placements = sitePlacements(sites.data ?? [], row.publicId)
  const failed = fields.isError ? fields : sites.isError ? sites : null
  if (!failed && !links.length && !placements.length) return <p>Страница пока нигде не используется</p>
  return <div className="field-stack">
    {failed && <p role="alert">{contentErrorMessage(failed.error)} <button type="button" onClick={() => failed.refetch()}>Повторить</button></p>}
    {!!(links.length || placements.length) && <div className="field-table">
      {placements.map(({ name, site, version, node, path }) =>
        <Link key={site + '@' + version + ':' + node.code} className="field-row field-use"
          to={typeAddress('site', { site, version, focus: node.code, back })}>
          <span>Типы сайтов</span><strong>{name} <small>v{version}</small></strong>
          <span>{node.label} <small>{path}</small></span><span>Страница v{node.version}</span><ChevronRightIcon />
        </Link>)}
      <FieldReferenceLinks links={links} title="Страница" back={back} />
    </div>}
  </div>
}

export default function PagesPage() {
  const [params] = useSearchParams()
  const id = params.get('page') ?? ''
  const editing = !!id || params.get('new') === '1'
  const catalog = useQuery(pageCatalog)
  const widgets = useQuery({ ...widgetCatalog, enabled: editing })
  const row = catalog.data?.find(item => item.publicId === id)
  const version = params.get('version') || row?.latestVersion || ''
  const basis = useQuery({ ...pageVersion(id, version), enabled: !!row && !!version })
  const failed = (editing ? [catalog, widgets, basis] : [catalog]).find(query => query.isError)
  if (failed) return <section className="fields">
    {editing && <Link className="field-link" to="/pages">‹ Страницы</Link>}
    <p role="alert">{contentErrorMessage(failed.error)}</p>
    <button className="field-button" type="button" onClick={() => failed.refetch()}>Повторить</button>
  </section>
  const pages = catalog.data
  if (!pages) return <p role="status">Загрузка страниц…</p>
  if (!editing) return <TypeCatalog kind="page" rows={pages} count={item => item.slots.length} />
  if (id && !row && !catalog.isFetching) return <section className="fields">
    <Link to="/pages" className="field-link">‹ Страницы</Link>
    <p role="alert">Страница не найдена. Выберите другую страницу из каталога.</p>
  </section>
  const library = widgets.data
  if (!library || (id && (!row || !basis.data))) return <p role="status">Загрузка страницы…</p>
  return <VersionEditor key={id + ':' + version} kind="page" row={row} version={version}
    basis={basis.data ?? empty} tabs={tabs} validate={draft => pageIssue(draft, pages, id)}
    persist={(draft, expected) => savePage(draft, id, version, expected)}
    usages={back => row && <PageUsages row={row} back={back} />}>
    {({ tab, draft, change, address, focus }) => tab === 'preview' ? <PagePreview slots={draft.slots} />
      : <PageComposition draft={draft} widgets={library} creating={!row} back={address} focus={focus} change={change} />}
  </VersionEditor>
}
