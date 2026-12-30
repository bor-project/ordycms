import { useEffect, useRef } from 'react'
import { Link } from 'react-router'
import { ChevronRightIcon, CloseIcon } from '../../../ui/icons.tsx'
import type { RegionRule } from '../builder/contracts.ts'
import type { DraftIssue, ObjectDraft } from '../contracts.ts'
import type { Placement } from './model.ts'
import { availableTypes, movePlacement, placements, removePlacement } from './model.ts'

interface Props {
  region: RegionRule
  node: ObjectDraft
  issues: readonly DraftIssue[]
  disabled: boolean
  focusIndex?: number
  onChange: (value: ObjectDraft) => void
  onOpen: (index: number, entry?: Placement) => void
}

function titleOf({ rule, child }: Placement) {
  if (child.instanceRef) return child.instanceRef.published?.name ?? 'Открыть экземпляр'
  for (const field of rule.target.fields) {
    if (field.hidden || field.hideEditor || !['text', 'email', 'slug'].includes(field.kind)) continue
    const node = child.properties[field.code]
    if (node?.kind === 'text' && String(node.value).trim()) return String(node.value).trim()
  }
  return rule.target.name
}

export function RegionList({ region, node, issues, disabled, focusIndex, onChange, onOpen }: Props) {
  const focus = useRef<HTMLButtonElement>(null)
  const entries = placements(node, region)
  const available = availableTypes(region, entries)
  const prefix = '/' + region.code
  const warnings = issues.filter(issue => issue.path === prefix)
  const singleRequired = !entries.length && region.min === 1 && region.children.length === 1 && region.children[0].required
  const messages = singleRequired ? warnings.slice(0, 1) : warnings
  useEffect(() => {
    if (focusIndex === undefined || !focus.current) return
    focus.current.scrollIntoView({ block: 'center' })
    focus.current.focus({ preventScroll: true })
  }, [focusIndex])

  return <div className="region-list">
    {entries.map((entry, index) => {
      const { child, rule, path } = entry
      const title = titleOf(entry)
      const reference = child.instanceRef
      const location = prefix + '/' + index
      const issue = issues.find(issue => issue.path === location || issue.path.startsWith(location + '/'))
      const label = rule.target.name + ' ' + (index + 1)
      const remove = reference ? 'Открепить' : 'Удалить'
      const selected = index === focusIndex
      return <div key={index} className="region-row" data-selected={selected || undefined}>
        <button type="button" className="region-edit" ref={selected ? focus : undefined} disabled={disabled}
          onClick={() => onOpen(index, entry)}>
          <span>
            <strong>{title}</strong>
            <span className="region-details">
              {title !== rule.target.name && <span>{rule.target.name}</span>}
              {path && <span>{String(path.value)}</span>}
              {(reference || child.makeStatic) && <span>Статический</span>}
            </span>
          </span>
          <ChevronRightIcon />
        </button>
        <div className="region-controls">
          {reference && <Link to={'/content?' + new URLSearchParams({ item: reference.publicId })}>Открыть</Link>}
          <button type="button" aria-label={'Переместить вверх ' + label} title="Переместить вверх"
            disabled={disabled || index === 0} onClick={() => onChange(movePlacement(node, region, index, index - 1))}>
            <ChevronRightIcon className="region-up" />
          </button>
          <button type="button" aria-label={'Переместить вниз ' + label} title="Переместить вниз"
            disabled={disabled || index === entries.length - 1} onClick={() => onChange(movePlacement(node, region, index, index + 1))}>
            <ChevronRightIcon className="region-down" />
          </button>
          <button type="button" aria-label={remove + ' ' + label} title={remove}
            disabled={disabled} onClick={() => onChange(removePlacement(node, region, index))}>
            <CloseIcon />
          </button>
        </div>
        {issue && <p className="content-field-error" role="alert">{issue.message}</p>}
      </div>
    })}
    {messages.map(issue => <p role="alert" key={issue.message} className="content-field-error">{issue.message}</p>)}
    {available.length > 0 && <button type="button" className="content-editor-button" disabled={disabled}
      aria-label={'Добавить в область ' + region.name} onClick={() => onOpen(entries.length)}>Добавить</button>}
  </div>
}
