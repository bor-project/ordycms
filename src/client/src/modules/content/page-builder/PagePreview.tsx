import { useQuery, useQueryClient } from '@tanstack/react-query'
import { contentErrorMessage } from '../api.ts'
import { fieldCatalog } from '../fields/api.ts'
import type { FieldSummary } from '../fields/contracts.ts'
import { widgetVersion } from '../widgets/api.ts'
import { WidgetPreview } from '../widgets/WidgetPreview.tsx'
import type { PageSlot } from './contracts.ts'

function PreviewSlot({ slot, fields }: { slot: PageSlot; fields: FieldSummary[] }) {
  const client = useQueryClient()
  const widget = useQuery(widgetVersion(client, slot.publicId, slot.version, fields))
  return <section className="page-preview-slot" style={{ gridColumn: 'span ' + slot.width }}>
    <h2>{slot.label} <small>v{slot.version}</small></h2>
    {widget.isPending ? <p role="status">Загрузка…</p>
      : widget.isError ? <p role="alert">{contentErrorMessage(widget.error)} <button type="button" onClick={() => widget.refetch()}>Повторить</button></p>
        : <WidgetPreview members={widget.data.members} conditions={widget.data.conditions} />}
  </section>
}

export function PagePreview({ slots }: { slots: PageSlot[] }) {
  const fields = useQuery(fieldCatalog)
  if (!slots.length) return <p>На странице пока нет виджетов</p>
  if (fields.isPending) return <p role="status">Загрузка полей…</p>
  if (fields.isError) return <p role="alert">{contentErrorMessage(fields.error)} <button type="button" onClick={() => fields.refetch()}>Повторить</button></p>
  return <div className="page-grid page-preview">
    {slots.map((slot, index) => <PreviewSlot key={index} slot={slot} fields={fields.data} />)}
  </div>
}
