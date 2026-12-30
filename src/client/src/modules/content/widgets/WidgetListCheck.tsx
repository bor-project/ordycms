import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { CloseIcon } from '../../../ui/icons.tsx'
import { blueprintCatalog } from '../builder/api.ts'
import type { ChildRule, RegionRule } from '../builder/contracts.ts'
import WidgetSample from './WidgetSample.tsx'
import { allowedChoices } from '../instances/model.ts'
import { getSchemaVersion } from '../schema/api.ts'
import { reorder } from '../schema/designer.ts'

function TrialWidget({ rule }: { rule: ChildRule }) {
  const schema = useQuery({
    queryKey: ['widget-sample', rule.publicId, rule.version],
    queryFn: ({ signal }) => getSchemaVersion(rule.publicId, rule.version, signal),
    staleTime: Infinity,
  })
  if (schema.isPending) return <p role="status">Загрузка…</p>
  if (schema.isError) return <p role="alert">Не удалось открыть виджет. <button type="button" onClick={() => schema.refetch()}>Повторить</button></p>
  return <WidgetSample schema={schema.data} />
}

export default function WidgetListCheck({ region }: { region: RegionRule }) {
  const [rows, setRows] = useState<{ id: number; rule: ChildRule }[]>([])
  const [nextId, setNextId] = useState(1)
  const [choosing, choose] = useState(false)
  const catalog = useQuery(blueprintCatalog('widget'))
  const selected = rows.map(row => row.rule.publicId)
  const options = allowedChoices(region.children, selected, region.max)
  const missing = region.children.filter(rule => rule.required && !selected.includes(rule.publicId))
  function name(rule: ChildRule) {
    return rule.target?.name ?? catalog.data?.find(row => row.publicId === rule.publicId)?.activeName ?? 'Виджет'
  }
  return <section className="field-stack widget-list-check" aria-label={region.name}>
    <div className="field-line">
      <h2>{region.name}</h2>
      {!!options.length && <button className="field-button" type="button" aria-expanded={choosing}
        onClick={() => choose(!choosing)}>{choosing ? 'Отмена' : 'Добавить'}</button>}
    </div>
    {choosing && <div className="region-options">
      {options.map(rule => <button key={rule.publicId} type="button" onClick={() => {
        setRows([...rows, { id: nextId, rule }])
        setNextId(nextId + 1)
        choose(false)
      }}>{name(rule)}</button>)}
    </div>}
    {rows.map(({ id, rule }, index) => <section key={id} className="field-stack widget-list-entry">
      <div className="field-line">
        <strong>{name(rule)}</strong>
        <div className="field-actions">
          <button type="button" className="field-icon" aria-label={'Переместить выше ' + name(rule)}
            disabled={!index} onClick={() => setRows(reorder(rows, index, index - 1))}>↑</button>
          <button type="button" className="field-icon" aria-label={'Переместить ниже ' + name(rule)}
            disabled={index === rows.length - 1} onClick={() => setRows(reorder(rows, index, index + 1))}>↓</button>
          <button type="button" className="field-icon" aria-label={'Убрать ' + name(rule)}
            onClick={() => setRows(rows.toSpliced(index, 1))}><CloseIcon /></button>
        </div>
      </div>
      <TrialWidget rule={rule} />
    </section>)}
    {missing.length ? <p className="field-error">Добавьте «{name(missing[0])}».</p>
      : rows.length < region.min && <p className="field-error">Добавьте ещё {region.min - rows.length}.</p>}
  </section>
}
