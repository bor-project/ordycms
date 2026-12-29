import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useSearchParams } from 'react-router'
import { contentErrorMessage } from '../api.ts'
import { fieldCatalog } from '../fields/api.ts'
import { widgetCatalog, widgetVersion } from './api.ts'
import { TypeCatalog } from '../components/TypeCatalog.tsx'
import { WidgetEditor } from './WidgetEditor.tsx'
import '../fields/fields.css'
import './widgets.css'

export default function WidgetsPage() {
  const [params] = useSearchParams()
  const client = useQueryClient()
  const id = params.get('widget') ?? ''
  const creating = !id && params.get('new') === '1'
  const catalog = useQuery(widgetCatalog)
  const fields = useQuery({ ...fieldCatalog, enabled: !!id || creating })
  const row = catalog.data?.find(item => item.publicId === id)
  const version = params.get('version') || row?.latestVersion || ''
  const request = widgetVersion(client, id, version, fields.data ?? [])
  const basis = useQuery({ ...request, enabled: !!row && !!version && fields.isSuccess })
  const failed = (id || creating ? [catalog, fields, basis] : [catalog]).find(query => query.isError)
  if (failed) return <section className="fields">
    {id && <Link className="field-link" to="/widgets">‹ Виджеты</Link>}
    <p role="alert">{contentErrorMessage(failed.error)}</p>
    <button className="field-button" type="button" onClick={() => failed.refetch()}>Повторить</button>
  </section>
  if (!catalog.data) return <p role="status">Загрузка виджетов…</p>
  if (!id && !creating) return <TypeCatalog kind="widget" rows={catalog.data} count={row => row.fieldCount} />
  if (id && !row && !catalog.isFetching) return <section className="fields">
    <Link to="/widgets" className="field-link">‹ Виджеты</Link>
    <p role="alert">Виджет не найден. Выберите другой виджет из каталога.</p>
  </section>
  if (!fields.data || (id && (!row || !basis.data))) return <p role="status">Загрузка виджета…</p>
  return <WidgetEditor key={id + ':' + version} row={row} version={version} basis={basis.data}
    catalog={catalog.data} fields={fields.data} />
}
