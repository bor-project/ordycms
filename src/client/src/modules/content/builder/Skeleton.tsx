import type { ReactNode } from 'react'
import type { ObjectDraft } from '../contracts.ts'
import type { Blueprint, RegionRule } from './contracts.ts'
import { regionRows, reorderSkeleton } from './structure.ts'
import './skeleton.css'

interface SkeletonProps {
  regions: RegionRule[]
  onChange?: (next: RegionRule[]) => void
  render?: (region: RegionRule) => ReactNode
}

export function Skeleton({ regions, onChange, render }: SkeletonProps) {
  function move(index: number, step: number) {
    const next = [...regions]
    const [region] = next.splice(index, 1)
    next.splice(index + step, 0, region)
    onChange?.(next)
  }
  return <div className="region-grid">
    {regions.map((region, index) => <section key={region.code} className="region-cell"
      style={{ gridColumn: 'span ' + region.width }} aria-label={region.name}>
      <div className="region-bar">
        <strong>{region.name}</strong>
        {onChange && <div className="region-tools">
          <select aria-label={'Ширина области ' + region.name} value={region.width} onChange={event => {
            const width = Number(event.target.value)
            onChange(regions.map(row => row === region ? { ...row, width } : row))
          }}>
            {Array.from({ length: 12 }, (_, i) => <option key={i} value={i + 1}>{i + 1}/12</option>)}
          </select>
          <button type="button" aria-label={'Переместить выше ' + region.name}
            disabled={index === 0} onClick={() => move(index, -1)}>↑</button>
          <button type="button" aria-label={'Переместить ниже ' + region.name}
            disabled={index === regions.length - 1} onClick={() => move(index, 1)}>↓</button>
        </div>}
      </div>
      {render?.(region)}
    </section>)}
  </div>
}

interface InstanceSkeletonProps {
  blueprint: Blueprint
  node: ObjectDraft
  onChange: (next: ObjectDraft) => void
  disabled?: boolean
  render: (region: RegionRule) => ReactNode
}

export function InstanceSkeleton({ blueprint, node, onChange, disabled, render }: InstanceSkeletonProps) {
  const skeleton = node.properties.skeleton
  if (skeleton?.kind !== 'array') return null
  const regions = regionRows(blueprint, skeleton)
  const update = (rows: RegionRule[]) => onChange({
    ...node, origin: node.origin ?? node, properties: { ...node.properties, skeleton: reorderSkeleton(skeleton, rows) },
  })
  return <Skeleton regions={regions} render={render}
    onChange={disabled || blueprint.allowLayout === false ? undefined : update} />
}
