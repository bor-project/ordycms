import { useState } from 'react'
import type { AreaType, AreaRule, BlockType, Designer, AreaSlot } from '../designer-contracts.ts'
import { Inspector, Position, Select, TextField } from './DesignerControls.tsx'
import { createArea, getDesigner, getFields, reorder, replace } from './designer.ts'
import { validateDesigner } from './validate-designer.ts'
import type { EditProps } from './TypeInspector.tsx'

export function NumberField({ label, value, min = 0, max = 1000, onChange }: {
  label: string
  value: number
  min?: number
  max?: number
  onChange: (value: number) => void
}) {
  return <label className="schema-field">{label}
    <input className="schema-input" type="number" inputMode="numeric" min={min} max={max} value={Number.isFinite(value) ? value : ''}
      onChange={event => onChange(event.target.valueAsNumber)} />
  </label>
}

function Limits({ value, onChange }: {
  value: { min: number; max: number }
  onChange: (next: { min: number; max: number }) => void
}) {
  return <div className="designer-pair">
    <NumberField label="Минимум" value={value.min} onChange={min => onChange({ min, max: value.max })} />
    <NumberField label="Максимум" value={value.max} onChange={max => onChange({ min: value.min, max })} />
  </div>
}

function AreaSettings({ area, designer, onChange }: {
  area: AreaType; designer: Designer; onChange: (area: AreaType) => void
}) {
  const groups = [...new Set(designer.blocks.map(block => block.group))]
  const options = [
    ...designer.blocks.map(block => ({ value: 'block:' + block.code, label: block.icon + ' ' + block.label })),
    ...groups.map(group => ({ value: 'group:' + group, label: 'Группа · ' + group })),
  ]
  const ruleKey = (rule: AreaRule) => rule.block ? 'block:' + rule.block : 'group:' + rule.group
  const allowed = options.filter(item => !area.rules.some(rule => ruleKey(rule) === item.value))
  function updateRule(key: string) {
    return key.startsWith('block:') ? { block: key.slice(6), group: null } : { group: key.slice(6), block: null }
  }
  return <>
    <Select label="Расположение" value={area.mode} options={[{ value: 'grid', label: 'Сетка блоков' }, { value: 'list', label: 'Список блоков' }]}
      onChange={mode => onChange({ ...area, mode: mode as AreaType['mode'], columns: mode === 'grid' ? 12 : 1 })} />
    {area.mode === 'grid' && <NumberField label="Колонки внутренней сетки" min={1} max={48} value={area.columns}
      onChange={columns => onChange({ ...area, columns })} />}
    <h4>Количество блоков</h4>
    <Limits value={area} onChange={limits => onChange({ ...area, ...limits })} />
    <h4>Доступные блоки</h4>
    {area.rules.map((rule, index) => {
      const update = (next: AreaRule) => onChange({ ...area, rules: replace(area.rules, index, next) })
      return <div className="designer-inset" key={index}>
        <div className="designer-rule">
          <Select label="Вид блока или группа" value={ruleKey(rule)} options={options.filter(item => item.value === ruleKey(rule) || allowed.includes(item))}
            missing="Выберите другой блок" onChange={value => update({ ...rule, ...updateRule(value) })} />
          <button type="button" className="schema-remove" aria-label="Убрать правило" onClick={() =>
            onChange({ ...area, rules: area.rules.toSpliced(index, 1) })}>×</button>
        </div>
        <Limits value={rule} onChange={limits => update({ ...rule, ...limits })} />
      </div>
    })}
    {allowed.length > 0 && <Select label="Вид блока или группа" value="" options={allowed} empty="Добавить"
      onChange={value => value && onChange({ ...area, rules: [...area.rules, { ...updateRule(value), min: 0, max: 1000 }] })} />}
  </>
}

export function AreaInspector({ draft, catalog, onChange, onCancel, initial }: EditProps & { initial: AreaType }) {
  const [area, setArea] = useState(initial)
  const designer = getDesigner(draft)
  const next = { ...draft, designer: { ...designer, areas: designer.areas.map(item => item === initial ? area : item) } }
  const issues = validateDesigner(next, catalog.limits.maxCodeLength).filter(issue => issue.path === '/designer/areas/' + area.code)
  const uses = [
    ...designer.types.flatMap(type => getFields(type).filter(field => field.areaType === area.code).map(field => type.label + ' / ' + field.label)),
    ...designer.blocks.flatMap(block => block.areas.filter(slot => slot.areaType === area.code).map(slot => block.label + ' / ' + slot.label)),
  ]
  function remove() {
    onChange({ ...draft, designer: { ...designer, areas: designer.areas.filter(item => item !== initial) } })
  }
  return <Inspector title="Тип области" issues={issues} onCancel={onCancel} onApply={() => onChange(next)} onRemove={!uses.length ? remove : undefined}>
    <TextField label="Название" maxLength={160} value={area.label} onChange={label => setArea({ ...area, label })} />
    <div className="designer-caption"><small>{area.code}</small></div>
    <AreaSettings area={area} onChange={setArea} designer={designer} />
    {!!uses.length && <>
      <h4>Места использования</h4>
      <div className="designer-chips">{uses.map((item, index) => <span key={index}>{item}</span>)}</div>
    </>}
  </Inspector>
}

export function SlotInspector({ draft, catalog, onChange, onCancel, block, index }: EditProps & { block: BlockType; index: number }) {
  const designer = getDesigner(draft)
  const initial = block.areas[index]
  const [slot, setSlot] = useState<AreaSlot>(() => initial ?? { code: '', label: '', width: block.columns ?? 12, rows: 1, areaType: '' })
  const [position, setPosition] = useState(index)
  const [custom, setCustom] = useState(() => createArea('', '', 'grid'))
  const [name, setName] = useState<string>()
  const [code, setCode] = useState<string>()
  const [changes, setChanges] = useState<AreaType>()
  const existing = designer.areas.find(item => item.code === slot.areaType)
  const definition = existing ? changes ?? existing : { ...custom, label: name ?? slot.label, code: code ?? slot.code }
  const slots = reorder(replace(block.areas, index, { ...slot, areaType: definition.code }), index, position)
  function updated(areas: AreaSlot[]) {
    return designer.blocks.map(item => item === block ? { ...block, areas } : item)
  }
  const areas = existing ? designer.areas.map(item => item === existing ? definition : item) : [...designer.areas, definition]
  const next = { ...draft, designer: { ...designer, areas, blocks: updated(slots) } }
  const issues = validateDesigner(next, catalog.limits.maxCodeLength).filter(issue =>
    issue.path.startsWith('/designer/blocks/' + block.code + '/') || issue.path === '/designer/blocks/' + block.code
      || issue.path === '/designer/areas/' + definition.code)
  function remove() {
    onChange({ ...draft, designer: { ...designer, blocks: updated(block.areas.toSpliced(index, 1)) } })
  }
  return <Inspector title="Область" onApply={() => onChange(next)} onCancel={onCancel} onRemove={initial ? remove : undefined} issues={issues}>
    <TextField label="Название" maxLength={160} value={slot.label} onChange={label => setSlot({ ...slot, label })} />
    <TextField label="Код области" maxLength={catalog.limits.maxCodeLength} value={slot.code} onChange={code => setSlot({ ...slot, code })} />
    <div className="designer-pair">
      <NumberField label="Колонки" min={1} max={block.columns ?? 12} value={slot.width} onChange={width => setSlot({ ...slot, width })} />
      <NumberField label="Ряды" min={1} max={100} value={slot.rows} onChange={rows => setSlot({ ...slot, rows })} />
    </div>
    <Position count={block.areas.length + (initial ? 0 : 1)} value={position} onChange={setPosition} />
    <Select label="Тип области" value={slot.areaType} empty="+ Создать тип области"
      options={designer.areas.map(item => ({ value: item.code, label: item.label + ' · ' + item.code }))}
      onChange={areaType => { setSlot({ ...slot, areaType }); setChanges(undefined) }} />
    {!existing && <div className="designer-inset">
      <TextField label="Название типа области" maxLength={160} value={definition.label} onChange={setName} />
      <TextField label="Код типа области" maxLength={catalog.limits.maxCodeLength} value={definition.code} onChange={setCode} />
    </div>}
    {!existing || changes ? <AreaSettings area={definition} designer={designer} onChange={existing ? setChanges : setCustom} />
      : <>
        <div className="designer-chips">
          <span>{definition.mode === 'grid' ? 'Сетка · ' + definition.columns : 'Список'}</span>
          <span>Блоков · {definition.min}-{definition.max}</span>
        </div>
        <button type="button" className="designer-link" onClick={() => setChanges(existing)}>Изменить общий тип области</button>
      </>}
  </Inspector>
}
