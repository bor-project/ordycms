import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router'
import { ChevronRightIcon } from '../../../ui/icons.tsx'
import { FieldReferenceLinks } from '../components/FieldReferenceLinks.tsx'
import { typeAddress } from '../components/type-directory.ts'
import type { FieldSummary } from '../fields/contracts.ts'
import { fieldReferences } from '../fields/model.ts'
import { pageCatalog } from '../page-builder/api.ts'
import { pagePlacements } from '../page-builder/model.ts'
import type { WidgetSummary } from './contracts.ts'

export function WidgetUsages({ row, fields, back }: { row: WidgetSummary; fields: FieldSummary[]; back: string }) {
  const links = fieldReferences(row, fields)
  const pages = useQuery(pageCatalog)
  const placements = pagePlacements(pages.data ?? [], row.publicId)
  if (pages.isPending) return <p role="status">Загрузка…</p>
  if (!pages.isError && !links.length && !placements.length) return <p>Виджет пока нигде не используется</p>
  return <div className="field-stack">
    {pages.isError && <p role="alert">Не удалось загрузить страницы. <button type="button" onClick={() => pages.refetch()}>Повторить</button></p>}
    <div className="field-table">
      {placements.map(({ name, page, version, slot }) =>
        <Link key={page + '@' + version + ':' + slot.code} className="field-row field-use"
          to={typeAddress('page', { page, version, focus: slot.code, back })}>
          <span>Страницы</span><strong>{name} <small>v{version}</small></strong>
          <span>{slot.label} <small>{slot.code}</small></span><span>Виджет v{slot.version}</span><ChevronRightIcon />
        </Link>)}
      <FieldReferenceLinks links={links} title="Виджет" back={back} />
    </div>
  </div>
}
