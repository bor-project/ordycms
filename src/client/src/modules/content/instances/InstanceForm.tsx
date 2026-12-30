import { useMemo } from 'react'
import { ContentFields } from '../components/ContentFields.tsx'
import { InstanceSkeleton, Skeleton } from '../builder/Skeleton.tsx'
import type { Blueprint, RegionRule } from '../builder/contracts.ts'
import type { DraftIssue, ModelSchemaDto, ObjectDraft } from '../contracts.ts'
import { RegionList } from './RegionList.tsx'
import type { Placement } from './model.ts'

export interface UsageFocus {
  region: string
  index: number
}

interface Props {
  schema: ModelSchemaDto
  blueprint: Blueprint
  node: ObjectDraft
  issues: readonly DraftIssue[]
  disabled: boolean
  sessionKey: string
  focus?: UsageFocus
  onChange: (value: ObjectDraft) => void
  onOpen: (region: RegionRule, index: number, entry?: Placement) => void
  onBusyChange?: (busy: boolean) => void
}

function visibleSchema(schema: ModelSchemaDto, typeId: string, blueprint: Blueprint) {
  const keys = new Set(blueprint.fields.map(field => field.code))
  if (blueprint.kind === 'site') {
    keys.add('site_name')
    keys.add('domain')
  }
  if (keys.size === 0) return null
  const types = schema.types.map(type => {
    if (type.id !== typeId) return type
    return { ...type, properties: type.properties.filter(property => keys.has(property.code)) }
  })
  return { ...schema, types }
}

export function InstanceForm({ schema, blueprint, node, issues, disabled, sessionKey, focus, onChange, onOpen, onBusyChange }: Props) {
  const fields = useMemo(() => visibleSchema(schema, node.typeId, blueprint), [schema, node.typeId, blueprint])
  function render(region: RegionRule) {
    return <RegionList node={node} region={region} issues={issues} disabled={disabled}
      focusIndex={region.code === focus?.region ? focus.index : undefined}
      onChange={onChange} onOpen={(index, entry) => onOpen(region, index, entry)} />
  }
  return <div className="instance-form">
    {fields && <ContentFields value={node} schema={fields} issues={issues} disabled={disabled}
      onBusyChange={onBusyChange} sessionKey={sessionKey}
      onChange={next => { if (next.kind === 'object') onChange(next) }} />}
    {blueprint.kind === 'widget'
      ? !!blueprint.regions?.length && <Skeleton regions={blueprint.regions} render={render} />
      : <InstanceSkeleton blueprint={blueprint} node={node} onChange={onChange} disabled={disabled} render={render} />}
  </div>
}
