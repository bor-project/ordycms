import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router'
import { ChevronRightIcon } from '../../../ui/icons.tsx'
import { contentErrorMessage } from '../api.ts'
import { widgetAddress, widgetPrefix } from '../widgets/address.ts'
import { fieldUsages } from './api.ts'
import type { FieldSummary, FieldVersion } from './contracts.ts'
import { references, fieldAddress } from './model.ts'

export function History({ versions, row, open, selected, busy }: {
  versions: FieldVersion[]
  row: FieldSummary
  open: (version: string) => void
  selected: string
  busy: boolean
}) {
  return <div className="field-table">
    {versions.map(({ version, definition, createdAt }) => {
      const active = row.activeVersion === version
      return <button type="button" className="field-open field-version" key={version}
        aria-current={version === selected ? 'true' : undefined} disabled={busy} onClick={() => open(version)}>
        <strong>v{version}</strong>
        <span>{definition.name}</span>
        {active && <span className="field-success">Опубликована</span>}
        <small>{new Date(createdAt).toLocaleString('ru-RU')}</small>
        <ChevronRightIcon />
      </button>
    })}
  </div>
}

export function Usages({ row, catalog, back }: { row: FieldSummary; catalog: FieldSummary[]; back: string }) {
  const usage = useQuery(fieldUsages(row.publicId))
  const links = catalog.flatMap(parent => {
    const versions = [{ field: parent.latest, version: parent.latestVersion }]
    if (parent.active && parent.activeVersion && parent.activeVersion !== parent.latestVersion) {
      versions.push({ field: parent.active, version: parent.activeVersion })
    }
    return versions.flatMap(({ field, version }) => references(field)
      .filter(id => id.startsWith(row.publicId + '@')).map(id => ({
        title: field.name, path: 'Поля', version, code: field.code, fieldVersion: id.split('@')[1],
        href: fieldAddress({ field: parent.publicId, version, tab: field.kind === 'list' ? 'rules' : 'basic', focus: id, back }),
      })))
  })
  for (const use of usage.data ?? []) {
    if (use.modelCode.startsWith(widgetPrefix)) {
      links.push({ title: use.label, path: 'Виджеты', version: use.version, code: use.fieldCode,
        fieldVersion: use.fieldVersion, href: widgetAddress({ widget: use.modelPublicId, version: use.version,
          focus: use.fieldCode, back }) })
      continue
    }
    const params = new URLSearchParams({ schema: use.modelPublicId, version: use.version,
      type: use.typeCode, owner: use.ownerTypeCode, focus: use.fieldCode, back })
    links.push({ title: use.path.join(' › '), path: use.modelCode, version: use.version, code: use.fieldCode,
      fieldVersion: use.fieldVersion, href: '/schemas?' + params })
  }
  if (usage.isPending) return <p role="status">Загрузка…</p>
  if (usage.isError) return <p role="alert">{contentErrorMessage(usage.error)} <button type="button" onClick={() => usage.refetch()}>Повторить</button></p>
  if (!links.length) return <p>Поле пока нигде не используется</p>
  return <div className="field-table">
    {links.map(link => <Link className="field-row field-use" key={link.href} to={link.href}>
      <span>{link.path}</span><strong>{link.title} <small>v{link.version}</small></strong>
      <code>{link.code}</code><span>Поле v{link.fieldVersion}</span><ChevronRightIcon />
    </Link>)}
  </div>
}
