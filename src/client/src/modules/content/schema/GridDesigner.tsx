import { dragProps } from './interactions.ts'
import { useState } from 'react'
import type { BlockType, Designer, FormField, FormType } from '../designer-contracts.ts'
import type { SchemaCatalogDto, SchemaDraft } from './contracts.ts'
import { AreaInspector, SlotInspector } from './AreaInspector.tsx'
import { BlockInspector } from './BlockInspector.tsx'
import { Errors } from './DesignerControls.tsx'
import { allows, getDesigner, reorder } from './designer.ts'
import { validateDesigner } from './validate-designer.ts'

type Panel = 'block' | 'new' | 'area' | number
type Section = 'block' | 'areas' | 'sizes'

export function GridDesigner({ draft, catalog, field, form, disabled, onChange, onClose, onPendingChange }: {
  draft: SchemaDraft
  catalog: SchemaCatalogDto
  field: FormField
  form: FormType
  disabled: boolean
  onChange: (draft: SchemaDraft) => void
  onClose: () => void
  onPendingChange?: (editing: boolean) => void
}) {
  const designer = getDesigner(draft)
  const [selected, setSelected] = useState('')
  const [type, setType] = useState(field.areaType)
  const [section, setSection] = useState<Section>('areas')
  const [panel, setPanel] = useState<Panel>()
  const block = designer.blocks.find(item => item.code === selected)
  const root = designer.areas.find(item => item.code === field.areaType)!
  const area = designer.areas.find(item => item.code === type) ?? root
  const groups = [...new Set(designer.blocks.map(item => item.group))]
  const locked = panel !== undefined || disabled
  const issues = validateDesigner(draft, catalog.limits.maxCodeLength)
  function open(next?: Panel) {
    setPanel(next)
    onPendingChange?.(next !== undefined)
  }
  function selectBlock(code: string) {
    setSelected(code)
    setSection('areas')
  }
  function selectArea(code: string) {
    setType(code)
    setSelected('')
  }
  function apply(next: SchemaDraft) {
    if (panel === 'new') selectBlock(next.designer!.blocks.at(-1)!.code)
    if (panel === 'block' && !next.designer?.blocks.some(item => item.code === selected)) selectArea(root.code)
    open()
    onChange(next)
  }
  function updateBlock(next: BlockType) {
    const blocks = designer.blocks.map(item => item === block ? next : item)
    onChange({ ...draft, designer: { ...designer, blocks } })
  }
  const editing = { draft, catalog, onChange: apply, onCancel: () => open() }
  const title = root.mode === 'grid' ? 'Сетка блоков' : 'Список блоков'
  return <div className="schema-editor">
    <div className="designer-bar">
      <button className="designer-link" type="button" disabled={locked} onClick={onClose}>‹ {form.label} / {field.label}</button>
      <span className="designer-pill">{title}</span>
    </div>
    <Errors issues={issues} />
    <div className={'designer-layout' + (panel !== undefined ? ' inspecting' : '')}>
      <fieldset className="designer-card designer-tree" disabled={locked}>
        <h3>{title}</h3>
        <div className="designer-branch">
          <h5>Свойство</h5>
          <button type="button" aria-pressed={!block && area === root} onClick={() => selectArea(root.code)}>{field.label} · корень</button>
        </div>
        <div className="designer-branch">
          <h5>Виды блоков</h5>
          {designer.blocks.map(item => <div key={item.code}>
            <button type="button" aria-pressed={item === block} onClick={() => selectBlock(item.code)}>{item.icon} {item.label}</button>
            {item === block && !!item.areas.length && <div className="designer-nested">
              {item.areas.map((slot, index) => <button key={slot.code} type="button" aria-pressed={panel === index}
                onClick={() => { setSection('areas'); open(index) }}>{slot.label}</button>)}
            </div>}
          </div>)}
        </div>
        <button type="button" className="schema-button" aria-label="Добавить вид блока" onClick={() => open('new')}>Добавить</button>
        <div className="designer-branch">
          <h5>Типы областей</h5>
          {designer.areas.map(item => <button key={item.code} type="button" aria-pressed={!block && item === area}
            onClick={() => selectArea(item.code)}>{item.label}</button>)}
        </div>
        {!!groups.length && <div className="designer-branch"><h5>Группы каталога</h5>
          {groups.map(name => <details key={name}>
            <summary>{name}</summary>
            {designer.blocks.filter(item => item.group === name).map(item =>
              <button type="button" key={item.code} onClick={() => selectBlock(item.code)}>{item.label}</button>)}
          </details>)}
        </div>}
      </fieldset>
      <fieldset className="designer-card designer-canvas" disabled={locked}>
        {block ? <>
          <div className="designer-bar">
            <div className="designer-caption"><h3>{block.icon} {block.label}</h3><small>{block.code} · {block.group}</small></div>
            <button className="schema-button" type="button" onClick={() => open('block')}>Настроить блок</button>
          </div>
          <div className="designer-nav">
            <button type="button" aria-pressed={section === 'block'} onClick={() => setSection('block')}>Блок</button>
            <button type="button" aria-pressed={section === 'areas'} onClick={() => setSection('areas')}>Области</button>
            <button type="button" aria-pressed={section === 'sizes'} onClick={() => setSection('sizes')}>Размеры</button>
          </div>
          {section === 'areas' ? <GridCanvas designer={designer} block={block} onChange={updateBlock} open={open}
            active={typeof panel === 'number' ? panel : undefined} locked={locked} />
            : section === 'block' ? <div className="designer-group">
              <h4>Содержимое</h4>
              <p>{designer.types.find(item => item.code === block.contentType)?.label}</p>
              <h4>Настройки вхождения</h4>
              <p>{designer.types.find(item => item.code === block.settingsType)?.label ?? 'Без настроек'}</p>
              <h4>Представление</h4>
              <p>{block.view ?? 'Стандартное'}</p>
            </div> : <div className="designer-group">
              <h4>Ширина в колонках</h4>
              <div className="designer-chips">{block.widths.map(size => <span key={size}>{size}</span>)}</div>
              <h4>Высота в рядах</h4>
              <span>{range(block.minRows, block.maxRows)}</span>
              <button type="button" className="designer-link" onClick={() => open('block')}>Изменить размеры</button>
            </div>}
          <div className="designer-group">
            <h4>Разрешённые размещения</h4>
            <div className="designer-chips">
              {designer.areas.filter(item => allows(item, block)).map(item =>
                <button key={item.code} type="button" onClick={() => selectArea(item.code)}>{item === root ? 'В корне' : item.label}</button>)}
              <span>Ширина · {block.widths.join(', ')}</span>
              <span>Ряды · {range(block.minRows, block.maxRows)}</span>
            </div>
          </div>
        </> : <>
          <div className="designer-bar">
            <div className="designer-caption"><h3>{area.label}</h3><small>{area.code} · {area === root ? 'Корень' : 'Тип области'}</small></div>
            <button className="schema-button" type="button" onClick={() => open('area')}>Настроить область</button>
          </div>
          <div className="designer-chips">
            <span>{area.mode === 'grid' ? 'Сетка · ' + area.columns : 'Список'}</span><span>Блоков · {range(area.min, area.max)}</span>
          </div>
          <h4>Разрешённые блоки и группы</h4>
          {area.rules.map((rule, index) => <div key={index} className="designer-group">
            <div className="designer-bar">
              <h4>{designer.blocks.find(item => item.code === rule.block)?.label ?? rule.group}</h4>
              <span className="designer-pill">{range(rule.min, rule.max)}</span>
            </div>
            {designer.blocks.filter(item => item.code === rule.block || item.group === rule.group).map(item =>
              <button key={item.code} className="designer-link" type="button" onClick={() => selectBlock(item.code)}>{item.icon} {item.label} ›</button>)}
          </div>)}
          <div className="designer-bar">
            <button type="button" className="schema-button" aria-label="Добавить вид блока" onClick={() => open('new')}>Добавить</button>
            <button type="button" className="schema-button" disabled={!designer.blocks.length} onClick={() => open('area')}>Выбрать разрешения</button>
          </div>
        </>}
      </fieldset>
      {panel === 'area' && <AreaInspector {...editing} initial={area} />}
      {(panel === 'block' || panel === 'new') && <BlockInspector {...editing} root={root} initial={panel === 'new' ? undefined : block} />}
      {typeof panel === 'number' && block && <SlotInspector {...editing} block={block} index={panel} />}
    </div>
  </div>
}

function range(min: number, max: number) {
  return min === max ? String(min) : min + '-' + max
}

function GridCanvas({ designer, block, active, open, onChange, locked }: {
  designer: Designer
  block: BlockType
  active?: number
  open: (panel: Panel) => void
  onChange: (block: BlockType) => void
  locked: boolean
}) {
  const columns = block.columns ?? 12
  const tracks = { gridTemplateColumns: 'repeat(' + columns + ', minmax(0, 1fr))' }
  return <>
    <div className="designer-bar">
      <h3>Расположение областей</h3>
      <button type="button" className="schema-button" onClick={() => open('block')}>Колонки · {columns}</button>
    </div>
    <div className="designer-area-scroll">
      <div className="designer-area-stage" style={{ minWidth: columns * 26 }}>
        <div className="designer-ruler" style={tracks}>
          {Array.from({ length: columns }, (_, index) => <span key={index}>{index + 1}</span>)}
        </div>
        <div className="designer-area-grid" style={tracks}>
          {block.areas.map((slot, index) => {
            const area = designer.areas.find(item => item.code === slot.areaType)!
            return <button type="button" key={slot.code} aria-pressed={index === active}
              style={{ gridColumn: 'span ' + slot.width, gridRow: 'span ' + slot.rows }}
              {...(!locked ? dragProps('slot', String(index), source =>
                onChange({ ...block, areas: reorder(block.areas, Number(source), index) })) : {})}
              onClick={() => open(index)}>
              <span className="designer-bar"><span className="designer-grip" /><strong>{slot.label}</strong><b>{slot.width} / {columns}</b></span>
              <small>{slot.code} · {area.label}</small>
              <span className="designer-chips">
                {designer.blocks.filter(item => allows(area, item)).map(item => <span key={item.code}>{item.label}</span>)}
              </span>
              <small>Блоков · {range(area.min, area.max)}</small>
            </button>
          })}
        </div>
      </div>
    </div>
    <div className="designer-bar">
      <button type="button" className="schema-button" aria-label="Добавить область" onClick={() => open(block.areas.length)}>Добавить</button>
    </div>
  </>
}
