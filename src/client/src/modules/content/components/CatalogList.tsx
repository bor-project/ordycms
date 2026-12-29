import type { ArrayDraft, ModelSchemaDto } from '../contracts.ts'
import type { FieldDefinition } from '../fields/contracts.ts'
import { ListCheck } from '../fields/ListCheck.tsx'
import { useTargets } from '../fields/use-targets.ts'
import { listRows, withListRows } from './list-draft.ts'
import '../fields/fields.css'

interface Props {
  field: FieldDefinition
  node: ArrayDraft
  schema: ModelSchemaDto
  disabled: boolean
  onChange: (node: ArrayDraft) => void
}

export function CatalogList({ field, node, schema, disabled, onChange }: Props) {
  const targets = useTargets([], '', field)
  if (targets.loading) return <p role="status">Загрузка типов…</p>
  if (targets.error) return <p role="alert">Не удалось загрузить типы списка. <button type="button" onClick={targets.retry}>Повторить</button></p>
  return <fieldset className="fields content-catalog-list" disabled={disabled}>
    <ListCheck editing field={field} targets={targets.targets} rows={listRows(schema, node, field)}
      change={rows => onChange(withListRows(schema, node, field, rows))} />
  </fieldset>
}
