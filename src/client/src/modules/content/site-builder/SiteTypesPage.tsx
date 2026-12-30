import { useQuery } from '@tanstack/react-query'
import { Link, useSearchParams } from 'react-router'
import { ChevronRightIcon } from '../../../ui/icons.tsx'
import { contentErrorMessage } from '../api.ts'
import { TypeCatalog } from '../components/TypeCatalog.tsx'
import { VersionEditor } from '../components/VersionEditor.tsx'
import { pageCatalog } from '../page-builder/api.ts'
import { siteCatalog, siteVersion, siteInstances, saveSite } from './api.ts'
import type { SiteDefinition } from './contracts.ts'
import { siteIssue } from './model.ts'
import { SiteComposition } from './SiteComposition.tsx'
import { SitePreview } from './SitePreview.tsx'
import '../fields/fields.css'
import '../widgets/widgets.css'
import './sites.css'

const empty: SiteDefinition = { name: '', code: '', nodes: [] }
const tabs = [['pages', 'Структура'], ['preview', 'Проверка']]

function Instances({ id }: { id: string }) {
  const items = useQuery(siteInstances(id))
  if (items.isPending) return <p role="status">Загрузка…</p>
  if (items.isError) return <p role="alert">{contentErrorMessage(items.error)} <button type="button" onClick={() => items.refetch()}>Повторить</button></p>
  if (!items.data.length) return <p>Сайтов этого типа пока нет</p>
  return <div className="field-table">
    {items.data.map(site => <Link className="field-row field-use" key={site.publicId}
      to={'/content?' + new URLSearchParams({ item: site.publicId, version: site.version })}>
      <strong>{site.name} <small>v{site.version}</small></strong><code>{site.domain}</code>
      <span>Тип v{site.typeVersion}</span><span>{site.activeVersion ? 'Опубликована v' + site.activeVersion : 'Не опубликован'}</span>
      <ChevronRightIcon />
    </Link>)}
  </div>
}

export default function SiteTypesPage() {
  const [params] = useSearchParams()
  const id = params.get('site') ?? ''
  const editing = !!id || params.get('new') === '1'
  const catalog = useQuery(siteCatalog)
  const pages = useQuery({ ...pageCatalog, enabled: editing })
  const row = catalog.data?.find(item => item.publicId === id)
  const version = params.get('version') || row?.latestVersion || ''
  const basis = useQuery({ ...siteVersion(id, version), enabled: !!row && !!version })
  const failed = (editing ? [catalog, pages, basis] : [catalog]).find(query => query.isError)
  if (failed) return <section className="fields">
    {editing && <Link className="field-link" to="/site-types">‹ Типы сайтов</Link>}
    <p role="alert">{contentErrorMessage(failed.error)}</p>
    <button className="field-button" type="button" onClick={() => failed.refetch()}>Повторить</button>
  </section>
  const types = catalog.data
  if (!types) return <p role="status">Загрузка типов сайтов…</p>
  if (!editing) return <TypeCatalog kind="site" rows={types} count={item => item.nodes.length} />
  if (id && !row && !catalog.isFetching) return <section className="fields">
    <Link to="/site-types" className="field-link">‹ Типы сайтов</Link>
    <p role="alert">Тип сайта не найден. Выберите другой тип из каталога.</p>
  </section>
  const library = pages.data
  if (!library || (id && (!row || !basis.data))) return <p role="status">Загрузка типа сайта…</p>
  return <VersionEditor key={id + ':' + version} kind="site" row={row} version={version}
    basis={basis.data ?? empty} tabs={tabs} validate={draft => siteIssue(draft, types, id)}
    persist={(draft, expected) => saveSite(draft, id, version, expected)}
    usages={() => <Instances id={id} />}>
    {({ tab, draft, change, address, focus }) => tab === 'preview' ? <SitePreview nodes={draft.nodes} />
      : <SiteComposition draft={draft} pages={library} creating={!row} back={address} focus={focus} change={change} />}
  </VersionEditor>
}
