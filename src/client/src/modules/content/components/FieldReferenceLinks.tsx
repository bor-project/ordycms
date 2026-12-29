import { Link } from 'react-router'
import { ChevronRightIcon } from '../../../ui/icons.tsx'
import { fieldAddress, type fieldReferences } from '../fields/model.ts'

export function FieldReferenceLinks({ links, title, back }: {
  links: ReturnType<typeof fieldReferences>
  title: string
  back: string
}) {
  return links.map(({ version, id, name, code, field, targetVersion, tab }) =>
      <Link key={field + '@' + version + id} className="field-row field-use"
        to={fieldAddress({ field, version, tab, focus: id, back })}>
        <span>Поля</span><strong>{name} <small>v{version}</small></strong><code>{code}</code>
        <span>{title} v{targetVersion}</span><ChevronRightIcon />
      </Link>)
}
