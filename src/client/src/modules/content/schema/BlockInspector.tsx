import { useId, useState } from 'react'
import { usePluginRegistry } from '../../../plugins/index.ts'
import type { AreaType, BlockType, FormType } from '../designer-contracts.ts'
import type { EditProps } from './TypeInspector.tsx'
import { Inspector, Select, TextField, Toggle } from './DesignerControls.tsx'
import { NumberField } from './AreaInspector.tsx'
import { createForm, getDesigner } from './designer.ts'
import { newType, validateSchemaDraft } from './model.ts'

export function BlockInspector({ draft, catalog, onChange, onCancel, initial, root }: EditProps & {
  initial?: BlockType
  root: AreaType
}) {
  const designer = getDesigner(draft)
  const { blockViews } = usePluginRegistry()
  const elements = designer.types.filter(item => item.role === 'element')
  const groups = [...new Set(designer.blocks.map(block => block.group))]
  const id = useId()
  const [block, setBlock] = useState<BlockType>(() => initial ?? {
    code: '', label: '', group: groups[0] ?? 'Блоки', icon: '◫', contentType: elements[0]?.code ?? '',
    widths: [root.mode === 'list' ? 1 : root.columns], minRows: 1, maxRows: 1, columns: 12, areas: [],
  })
  const [sizes, setSizes] = useState(() => block.widths.join(', '))
  const [inRoot, setInRoot] = useState(() => initial ? root.rules.some(rule => rule.block === initial.code) : !root.rules.length)
  const [content] = useState(() => newType('object'))
  const [typeCode, setTypeCode] = useState<string>()
  const existingType = block.contentType
  const created = { ...content, code: typeCode ?? block.code }
  const createdForm: FormType = { ...createForm(created), role: 'element', label: block.label }
  const selected = { ...block, contentType: existingType || created.code }
  const blocks = initial ? designer.blocks.map(item => item === initial ? selected : item) : [...designer.blocks, selected]
  const types = existingType ? draft.types : [...draft.types, created]
  const areas = designer.areas.map(area => {
    if (area !== root) return area
    const hasRule = area.rules.some(rule => rule.block === selected.code)
    if (hasRule === inRoot) return area
    return { ...area, rules: inRoot ? [...area.rules, { block: selected.code, min: 0, max: 1000 }]
      : area.rules.filter(rule => rule.block !== selected.code) }
  })
  const forms = existingType ? designer.types : [...designer.types, createdForm]
  const next = { ...draft, types, designer: { ...designer, types: forms, blocks, areas } }
  const issues = validateSchemaDraft(next, catalog).filter(issue =>
    issue.path === '/designer/blocks/' + block.code || issue.path === '/types'
    || (!existingType && (issue.path.startsWith('/types/' + created.key + '/') || issue.path === '/designer/types/' + created.code)))
  const options = elements.map(item => ({ value: item.code, label: item.label }))
  function remove() {
    onChange({ ...draft, designer: {
      ...designer, blocks: designer.blocks.filter(item => item !== initial),
      areas: designer.areas.map(area => ({ ...area, rules: area.rules.filter(rule => rule.block !== block.code) })),
    } })
  }
  return <Inspector title={initial ? 'Вид блока' : 'Новый вид блока'} onCancel={onCancel} onApply={() => onChange(next)}
    onRemove={initial ? remove : undefined} issues={issues}>
    <TextField label="Название" maxLength={160} value={block.label} onChange={label => setBlock({ ...block, label })} />
    {initial ? <div className="designer-caption"><small>{block.code}</small></div>
      : <TextField label="Код блока" maxLength={catalog.limits.maxCodeLength} value={block.code} onChange={code => setBlock({ ...block, code })} />}
    <div className="designer-pair">
      <label className="schema-field">Группа каталога
        <input className="schema-input" list={id} value={block.group} maxLength={160} onChange={event => setBlock({ ...block, group: event.target.value })} />
        <datalist id={id}>{groups.map(item => <option value={item} key={item} />)}</datalist>
      </label>
      <Select label="Значок" options={['◧', '◫', '▤', '◰', 'T', '◉', '◆'].map(value => ({ value, label: value }))}
        value={block.icon} onChange={icon => setBlock({ ...block, icon })} />
    </div>
    <Select label="Тип содержимого" value={existingType} options={options} empty="+ Новый вложенный элемент"
      onChange={contentType => setBlock({ ...block, contentType })} />
    {!existingType && <TextField label="Код нового элемента" value={created.code} maxLength={catalog.limits.maxCodeLength} onChange={setTypeCode} />}
    <Select label="Тип настроек" value={block.settingsType ?? ''} options={options} empty="Без настроек"
      onChange={value => setBlock({ ...block, settingsType: value || null })} />
    <Select label="Представление" value={block.view ?? ''} empty="Стандартное"
      options={blockViews.map(item => ({ value: item.key, label: item.label }))} onChange={value => setBlock({ ...block, view: value || null })} />
    <Toggle label="Разрешить в корне" checked={inRoot} onChange={setInRoot} />
    <h4>Размеры</h4>
    <TextField label="Варианты ширины в колонках" value={sizes} placeholder="4, 8, 12" onChange={next => {
      setSizes(next)
      const widths = next.trim().split(/[,\s]+/).map(value => /^\d+$/.test(value) ? Number(value) : 0)
      setBlock({ ...block, widths })
    }} />
    <div className="designer-pair">
      <NumberField label="Минимум рядов" min={1} max={100} value={block.minRows} onChange={minRows => setBlock({ ...block, minRows })} />
      <NumberField label="Максимум рядов" min={1} max={100} value={block.maxRows} onChange={maxRows => setBlock({ ...block, maxRows })} />
    </div>
    <NumberField label="Колонки внутренней сетки" min={1} max={48} value={block.columns ?? 12} onChange={columns => setBlock({ ...block, columns })} />
  </Inspector>
}
