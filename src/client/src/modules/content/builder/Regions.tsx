import { slug } from '../fields/contracts.ts'
import type { Blueprint, BlueprintSummary, RegionRule } from './contracts.ts'
import { appendRegion, editableRegions, isMain, moveRegion, removeRegion, updateRegion } from './region-editor.ts'
import { RulesEditor } from './RulesEditor.tsx'
import './skeleton.css'

interface Editor {
  draft: Blueprint
  change: (draft: Blueprint) => void
  select: (index: number) => void
}

export function Regions({ draft, selected, select, change }: Editor & { selected: number | null }) {
  const regions = editableRegions(draft)
  return <section className="field-stack builder-regions">
    <div className="field-line">
      <h2>Области</h2>
      <button className="field-button" type="button" aria-label="Добавить область" aria-controls="type-inspector"
        disabled={regions.length >= 64} onClick={() => {
          change(appendRegion(draft))
          select(regions.length)
        }}>Добавить</button>
    </div>
    <div className="region-grid">
      {regions.map((region, index) => <button key={index} type="button" className="region-cell builder-area"
        style={{ gridColumn: 'span ' + region.width }} aria-pressed={index === selected} aria-controls="type-inspector"
        aria-label={'Настроить область «' + region.name + '»'} onClick={() => select(index)}>
        <strong>{region.name || 'Область'}</strong>
        <span><small>{isMain(region) && draft.kind === 'site' ? 'Страницы' : 'Виджеты'}</small>
          <small>{region.width}/12</small></span>
      </button>)}
    </div>
    <label className="field-check">
      <input type="checkbox" checked={!!draft.allowLayout} onChange={event => change({ ...draft, allowLayout: event.target.checked })} />
      Разрешить менять ширину и порядок в экземпляре
    </label>
  </section>
}

interface SettingsProps extends Editor {
  id: string
  pages: BlueprintSummary[]
  widgets: BlueprintSummary[]
  back: string
  focus: string
  index: number
}

export function RegionSettings({ id, draft, widgets, pages, back, focus, change, index, select }: SettingsProps) {
  const regions = editableRegions(draft)
  const current = regions[index]
  const widget = draft.kind === 'widget'
  const main = !widget && isMain(current)
  const pageList = main && draft.kind === 'site'
  const update = (patch: Partial<RegionRule>) => change(updateRegion(draft, index, patch))
  function move(to: number) {
    change(moveRegion(draft, index, to))
    select(to)
  }
  return <div className="field-stack builder-region builder-form">
    <label>{widget ? 'Название поля' : 'Название области'}<input value={current.name} maxLength={160} onChange={event => {
      const name = event.target.value
      const auto = !main && (!current.code || current.code === slug(current.name))
      update({ name, code: auto ? slug(name) : current.code })
    }} /></label>
    <label>{widget ? 'Код поля' : 'Код области'}<input value={current.code} readOnly={main} maxLength={117} spellCheck={false}
      onChange={event => update({ code: event.target.value })} /></label>
    {!widget && <div className="field-pair">
      <label>Ширина<select value={current.width} onChange={event => update({ width: Number(event.target.value) })}>
        {Array.from({ length: 12 }, (_, i) => <option key={i} value={i + 1}>{i + 1}/12</option>)}
      </select></label>
      <label>Порядок<select value={index} disabled={regions.length === 1} onChange={event => move(Number(event.target.value))}>
        {regions.map((_, i) => <option key={i} value={i}>{i + 1}</option>)}
      </select></label>
    </div>}
    <RulesEditor parentId={widget ? id : undefined} pages={pageList} values={main ? draft : current} catalog={pageList ? pages : widgets}
      back={back} focus={focus} change={update} />
    {!widget && !main && <button className="field-link" type="button" onClick={() => {
      change(removeRegion(draft, index))
      select(Math.min(index, regions.length - 2))
    }}>Убрать область</button>}
  </div>
}
