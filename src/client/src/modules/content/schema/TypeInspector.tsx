import { focus } from './interactions.ts'
import { useState } from 'react'
import type { FormType } from '../designer-contracts.ts'
import type { ValueKind } from '../contracts.ts'
import type { SchemaCatalogDto, SchemaDraft, SchemaTypeDraft } from './contracts.ts'
import { Inspector, Select, TextField, Toggle } from './DesignerControls.tsx'
import { createForm, getDesigner, getFields, kindLabels, roleLabels, typeUsages, updateType, withForm } from './designer.ts'
import { isScalar, newType, validateSchemaDraft } from './model.ts'
import { Rules, Enumeration } from './Rules.tsx'
import { validLabel } from './validate-designer.ts'

export interface EditProps {
  draft: SchemaDraft
  catalog: SchemaCatalogDto
  onChange: (draft: SchemaDraft) => void
  onCancel: () => void
}

export function TypeInspector({ draft, catalog, initial, onChange, onCancel, disabled, onBusyChange }: EditProps & {
  initial?: SchemaTypeDraft
  disabled: boolean
  onBusyChange: (busy: boolean) => void
}) {
  const designer = getDesigner(draft)
  const [type, setType] = useState(() => initial ?? newType('object'))
  const [form, setForm] = useState(() => designer.types.find(item => item.code === type.code) ?? createForm(type))
  const roleOptions = Object.entries(roleLabels).map(([value, label]) => ({ value, label }))
  const options = [
    ...(catalog.kinds.some(item => item.code === 'object') ? roleOptions : []),
    ...catalog.kinds.filter(item => item.code !== 'object').map(item => ({ value: item.code, label: kindLabels[item.code] })),
  ]
  const next = updateType(draft, type, type.kind === 'object' ? form : undefined)
  const path = '/types/' + type.key
  const issues = validateSchemaDraft(next, catalog).filter(issue =>
    issue.path.startsWith(path + '/') || issue.path === '/designer/types/' + type.code)
  if (type.kind === 'object' && !validLabel(form.label)) issues.push({ path, message: 'Укажите название без пробелов по краям.' })
  if (type.code === 'ordy_shared_area') issues.push({ path, message: 'Этот код зарезервирован. Выберите другой код.' })
  const referenced = typeUsages(draft, type.key).some(usage => usage.code !== initial?.code)
  const canChangeRole = initial?.kind === 'object' && !referenced && !form.children.length && !getFields(form).some(field => field.areaType)
  const remove = () => onChange({
    ...draft, types: draft.types.filter(item => item.key !== type.key),
    designer: draft.designer && { ...designer, types: designer.types.filter(item => item.code !== type.code) },
  })
  return <Inspector title={initial ? 'Настройки типа' : 'Новый тип'} onApply={() => onChange(next)} onCancel={onCancel}
    onRemove={initial && !referenced && initial.code === type.code ? remove : undefined} disabled={disabled} issues={issues}>
    <Select label="Вид типа" value={type.kind === 'object' ? form.role : type.kind}
      options={canChangeRole ? roleOptions : options} disabled={!!initial && !canChangeRole} onChange={value => {
        if (roleOptions.some(item => item.value === value)) {
          setForm({ ...form, role: value as FormType['role'] })
          if (type.kind !== 'object') setType({ ...newType('object'), key: type.key, code: type.code })
        } else setType({ ...newType(value as ValueKind), key: type.key, code: type.code })
      }} />
    {type.kind === 'object' && <TextField label="Название" value={form.label} maxLength={160} onChange={label => setForm({ ...form, label })} />}
    <TextField label="Код типа" value={type.code} maxLength={catalog.limits.maxCodeLength} onChange={code => setType({ ...type, code })} />
    {type.kind === 'array' && <Select label="Тип элемента" value={type.itemTypeKey ?? ''} empty="Выберите тип"
      options={next.types.filter(item => !designer.types.some(form => form.code === item.code && form.role === 'composition'))
        .map(item => ({ value: item.key, label: item.code + ' · ' + kindLabels[item.kind] }))}
      onChange={itemTypeKey => setType({ ...type, itemTypeKey })} />}
    <Rules value={type.constraints} kind={type.kind} path={path + '/constraints'} catalog={catalog} disabled={disabled}
      issues={issues} onChange={constraints => setType({ ...type, constraints })} onFocus={focus} />
    {isScalar(type.kind) && <Enumeration type={type} catalog={catalog} issues={issues} disabled={disabled}
      changeType={setType} onBusyChange={onBusyChange} />}
  </Inspector>
}

export function Relations({ draft, catalog, form, compositions, onChange, onCancel }: EditProps & {
  form: FormType
  compositions: boolean
}) {
  const [current, setCurrent] = useState(form)
  const designer = getDesigner(draft)
  const options = designer.types.filter(item => compositions ? item.role === 'composition' && item.code !== form.code : item.role === 'document')
  const key = compositions ? 'compositions' : 'children'
  const selected = current[key]
  const next = { ...draft, designer: withForm(designer, current) }
  const issues = validateSchemaDraft(next, catalog).filter(issue => issue.path.startsWith('/designer/types/'))
  return <Inspector title={compositions ? 'Композиции' : 'Дочерние документы'} onCancel={onCancel} onApply={() => onChange(next)} issues={issues}>
    {options.length === 0 && <p className="designer-empty">Нет доступных типов</p>}
    {options.map(item => <Toggle label={item.label} key={item.code} checked={selected.includes(item.code)} onChange={checked => {
      const updated = checked ? [...selected, item.code] : selected.filter(code => code !== item.code)
      setCurrent({ ...current, [key]: updated })
    }} />)}
  </Inspector>
}
