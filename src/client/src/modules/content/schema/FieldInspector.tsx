import { useQuery, useQueryClient, useMutation } from '@tanstack/react-query'
import { activeFields, references } from '../fields/model.ts'
import { resolvePinned } from '../fields/use-targets.ts'
import { fieldCatalog } from '../fields/api.ts'
import { bindField } from '../fields/binding.ts'
import type { Binding } from '../fields/binding.ts'
import { focus } from './interactions.ts'
import { useState } from 'react'
import { usePluginRegistry } from '../../../plugins/index.ts'
import type { FormType, FieldEditor } from '../designer-contracts.ts'
import type { ScalarKind } from '../contracts.ts'
import type { EditProps } from './TypeInspector.tsx'
import type { SchemaDraft, SchemaTypeDraft } from './contracts.ts'
import type { Location } from './designer.ts'
import { Inspector, Position, Select, TextField, Toggle } from './DesignerControls.tsx'
import { createArea, getDesigner, kindLabels, moveField, replace, setGroup, withForm } from './designer.ts'
import { isScalar, newProperty, newType, validateSchemaDraft } from './model.ts'
import { Rules } from './Rules.tsx'
import { validCode, validLabel } from './validate-designer.ts'

export function FieldInspector({ draft, catalog, form, type, location, onApply, onCancel }: Omit<EditProps, 'onChange'> & {
  form: FormType
  type: SchemaTypeDraft
  location: Location
  onApply: (value: SchemaDraft, tab: number, grid?: string) => void
}) {
  const designer = getDesigner(draft)
  const { propertyEditors } = usePluginRegistry()
  const group = form.tabs[location.tab].groups[location.group]
  const original = group.fields[location.field]
  const before = type.properties.find(property => property.code === original?.code)
  const client = useQueryClient()
  const catalogFields = useQuery(fieldCatalog)
  const resolve = useMutation({
    mutationFn: async (key: string) => {
      const fields = catalogFields.data ?? []
      const row = fields.find(f => f.publicId + '@' + f.activeVersion === key)
      if (!row?.active || !row.activeVersion) throw new Error('Выберите опубликованное поле из каталога.')
      const current = activeFields(fields, '')
      const missing = row.active.kind === 'list' && row.active.level === 3 ? await client.fetchQuery({
        queryKey: ['field-dependencies', key],
        queryFn: ({ signal }) => resolvePinned(client, current, references(row.active!), signal),
      }) : []
      const next = bindField(draft, row.active, { publicId: row.publicId, version: row.activeVersion }, [...current, ...missing])
      return { next, field: row.active }
    },
    onSuccess: ({ next, field }) => {
      setPinned(next.ref)
      setBinding(next)
      setCode(original?.code ?? field.code)
      setLabel(field.name)
      setProperty({ ...newProperty(next.value.key), isRequired: !!field.required })
      setSelection(next.value.key)
      setEditorCode('')
      setConfiguration(null)
    },
  })
  const [binding, setBinding] = useState<Binding>()
  const [pinned, setPinned] = useState(original?.fieldRef)
  const [property, setProperty] = useState(() => before ?? newProperty())
  const [code, setCode] = useState(original?.code ?? '')
  const [label, setLabel] = useState(original?.label ?? '')
  const [target, setTarget] = useState(location)
  const [selection, setSelection] = useState(original?.areaType ? 'area:' + original.areaType : before?.typeKey ?? '')
  const [scalar, setScalar] = useState(() => newType())
  const [editorCode, setEditorCode] = useState(original?.editor ?? '')
  const [configuration, setConfiguration] = useState<FieldEditor | null>(null)
  const [areaCode, setAreaCode] = useState<string>()
  const creatingArea = selection === 'grid' || selection === 'list'
  const isArea = creatingArea || selection.startsWith('area:')
  const areaType = creatingArea ? areaCode ?? code : isArea ? selection.slice(5) : null
  const creatingScalar = selection.startsWith('scalar:')
  const valueType = binding ? binding.value : creatingScalar ? scalar : draft.types.find(item => item.key === selection)
  const kind = valueType?.kind
  const configured = designer.editors.find(item => item.code === editorCode)
  const scalarKind = kind && isScalar(kind) ? kind : null
  const targetGroup = form.tabs[target.tab].groups[target.group]
  const sameGroup = target.tab === location.tab && target.group === location.group
  const properties = type.properties.filter(item => item !== before)
  if (!isArea) properties.push({ ...property, code, typeKey: valueType?.key ?? '' })
  const field = { code, label, fieldRef: pinned, editor: isArea ? null : configuration?.code ?? (editorCode || null), areaType }
  const baseForm = setGroup(form, location, { ...group, fields: replace(group.fields, location.field, field) })
  const nextForm = moveField(baseForm, location, target)
  const nextDesigner = withForm(designer, nextForm)
  if (binding) nextDesigner.types = [...nextDesigner.types, ...binding.forms]
  if (creatingArea) nextDesigner.areas = [...designer.areas, createArea(areaType!, label, selection)]
  if (configuration) nextDesigner.editors = configured
    ? designer.editors.map(item => item.code === configured.code ? configuration : item)
    : [...designer.editors, configuration]
  const types = draft.types.map(item => item.key === type.key ? { ...type, properties } : item)
  if (binding) types.push(...binding.types)
  if (creatingScalar) types.push(scalar)
  const next = { ...draft, types, designer: nextDesigner }
  const path = '/types/' + type.key + '/properties/' + property.key
  const issues = validateSchemaDraft(next, catalog).filter(issue =>
    issue.path.startsWith(path + '/') || issue.path === '/types/' + type.key + '/properties'
    || issue.path.startsWith('/designer/types/') || issue.path.startsWith('/designer/editors/')
    || issue.path.startsWith('/types/' + scalar.key + '/') || issue.path === '/types')
  if (creatingArea && (!validCode(areaType!, catalog.limits.maxCodeLength) || designer.areas.some(area => area.code === areaType)))
    issues.push({ path, message: 'Укажите свободный код типа области или выберите существующую область.' })
  if (resolve.isError) issues.push({ path, message: 'Не удалось загрузить поле. Выберите его заново.' })
  if (resolve.isPending) issues.push({ path, message: 'Загрузка поля…' })
  if (!selection) issues.push({ path, message: 'Выберите тип значения.' })
  if (!validLabel(label)) issues.push({ path, message: 'Укажите название поля.' })
  function remove() {
    const updated = setGroup(form, location, { ...group, fields: group.fields.toSpliced(location.field, 1) })
    const types = draft.types.map(item => item === type ? { ...type, properties: type.properties.filter(item => item !== before) } : item)
    onApply({ ...draft, types, designer: withForm(designer, updated) }, location.tab)
  }
  function selectType(value: string) {
    setSelection(value)
    setEditorCode('')
    setConfiguration(null)
    setProperty({ ...property, constraints: [] })
    if (value.startsWith('scalar:')) {
      const kind = value.slice(7) as ScalarKind
      setScalar({ ...newType(kind), code: draft.types.some(item => item.code === kind) ? '' : kind })
    }
  }
  const typeOptions = draft.types.filter(item => !designer.types.some(form => form.code === item.code && form.role === 'composition'))
    .map(item => ({ value: item.key, label: designer.types.find(form => form.code === item.code)?.label ?? item.code + ' · ' + kindLabels[item.kind] }))
  const fieldChoices = (catalogFields.data ?? []).flatMap(row => row.active && row.activeVersion
    ? [{ label: row.active.name + ' (v' + row.activeVersion + ')', value: row.publicId + '@' + row.activeVersion }] : [])
  function chooseCatalogValue(key: string) {
    if (key) {
      resolve.mutate(key)
      return
    }
    resolve.reset()
    setPinned(undefined)
    if (binding) setSelection('')
    setBinding(undefined)
  }
  const options = [
    ...typeOptions,
    ...(form.role === 'document' ? [
      ...designer.areas.map(item => ({ value: 'area:' + item.code, label: 'Область · ' + item.label })),
      { value: 'grid', label: '+ Сетка блоков' }, { value: 'list', label: '+ Список блоков' },
    ] : []),
    ...catalog.kinds.filter(item => item.isScalar).map(item => ({ value: 'scalar:' + item.code, label: '+ ' + kindLabels[item.code] })),
  ]
  const groups = form.tabs.flatMap((tab, tabIndex) => tab.groups.map((group, groupIndex) => ({
    value: tabIndex + '/' + groupIndex, label: tab.label + ' / ' + group.label,
  })))
  const labels = scalarKind === 'text' ? 'Текстовая строка' : scalarKind ? kindLabels[scalarKind] : ''
  const editorKeys = scalarKind ? [
    { value: scalarKind, label: labels },
    ...(scalarKind === 'text' ? [{ value: 'multiline', label: 'Многострочный текст' }] : []),
    ...propertyEditors.filter(item => item.kinds.includes(scalarKind)).map(item => ({ value: item.key, label: item.label })),
  ] : []
  const editorOptions = [
    ...designer.editors.filter(item => item.kind === scalarKind).map(item => ({ value: item.code, label: item.label })),
    ...(scalarKind === 'text' && !designer.editors.some(item => item.key === 'multiline' && item.kind === 'text')
      ? [{ value: ':multiline', label: 'Многострочный текст' }] : []),
    { value: ':new', label: '+ Новый редактор' },
  ]
  return <Inspector title={original ? 'Свойство' : 'Новое поле'} issues={issues} onCancel={onCancel} onRemove={original ? remove : undefined}
    onApply={() => onApply(next, target.tab, creatingArea ? code : undefined)}>
    {catalogFields.isError ? <button className="designer-link" type="button" onClick={() => catalogFields.refetch()}>Загрузить каталог полей повторно</button>
      : <Select label="Поле из каталога" disabled={catalogFields.isPending || resolve.isPending} empty="Своё свойство" options={fieldChoices}
        missing={original?.label + ' (v' + pinned?.version + ')'} value={pinned ? pinned.publicId + '@' + pinned.version : ''}
        onChange={chooseCatalogValue} />}
    <TextField label="Название" value={label} maxLength={160} onChange={setLabel} />
    <TextField label="Код свойства" value={code} maxLength={catalog.limits.maxCodeLength} onChange={setCode} />
    {!pinned && <Select label="Тип значения" value={selection} options={options} empty="Выберите тип" onChange={selectType} />}
    {creatingScalar && <TextField label="Код нового типа" value={scalar.code} maxLength={catalog.limits.maxCodeLength}
      onChange={code => setScalar({ ...scalar, code })} />}
    {creatingArea && <TextField label="Код нового типа области" value={areaCode ?? code} maxLength={catalog.limits.maxCodeLength} onChange={setAreaCode} />}
    {scalarKind && <>
      <Select label="Редактор" value={editorCode} options={editorOptions} empty={labels} onChange={value => {
        setEditorCode(value)
        setConfiguration(value === ':new' ? { label: '', code: '', key: scalarKind, kind: scalarKind }
          : value === ':multiline' ? { label: 'Многострочный текст', code: 'multiline', key: 'multiline', kind: 'text' } : null)
      }} />
      {configured && !configuration && <button className="designer-link" type="button" onClick={() => setConfiguration(configured)}>Изменить общий редактор</button>}
      {configuration && <div className="designer-inset">
        <TextField label="Название редактора" maxLength={160} value={configuration.label} onChange={label => setConfiguration({ ...configuration, label })} />
        {!configured && <TextField label="Код редактора" maxLength={catalog.limits.maxCodeLength} value={configuration.code} onChange={code => setConfiguration({ ...configuration, code })} />}
        <Select label="Способ ввода" options={editorKeys} value={configuration.key} onChange={key => setConfiguration({ ...configuration, key })} />
      </div>}
      {valueType?.enumeration && <div className="designer-chips">{valueType.enumeration.map((value, index) =>
        <span key={index}>{String(value).slice(0, 40)}</span>)}</div>}
    </>}
    {!isArea && !pinned && <>
      <Toggle label="Обязательное поле" checked={property.isRequired} onChange={isRequired => setProperty({ ...property, isRequired })} />
      <Rules value={property.constraints} kind={kind} path={path + '/constraints'} catalog={catalog} disabled={false}
        issues={issues} onChange={constraints => setProperty({ ...property, constraints })} onFocus={focus} />
    </>}
    <Select label="Группа" value={target.tab + '/' + target.group} options={groups} onChange={value => {
      const [tab, group] = value.split('/').map(Number)
      setTarget({ tab, group, field: tab === location.tab && group === location.group ? location.field : form.tabs[tab].groups[group].fields.length })
    }} />
    <Position value={target.field} count={targetGroup.fields.length + (sameGroup && original ? 0 : 1)}
      onChange={field => setTarget({ ...target, field })} />
  </Inspector>
}
