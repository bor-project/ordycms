import { useLayoutEffect, useRef, useState } from 'react'
import type { ReactNode } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router'
import { listStaticInstances } from '../api.ts'
import type { DraftNode, ModelSchemaDto, ObjectDraft, StaticInstanceDto } from '../contracts.ts'
import { linkInstance, unlinkInstance } from '../draft.ts'
import { InstanceList, InstanceTabs } from './InstanceTabs.tsx'
import { InstanceUsages } from './InstanceUsages.tsx'

interface Props {
  slot: { publicId: string; version: string; label: string }
  node: ObjectDraft
  schema: ModelSchemaDto
  depth: number
  disabled: boolean
  onChange: (value: DraftNode) => void
  children: ReactNode
}

export function InstanceChoices({ slot, disabled, selectedId, select }: Pick<Props, 'slot' | 'disabled'> & {
  selectedId?: string
  select: (item: StaticInstanceDto) => void
}) {
  const choices = useQuery({
    queryKey: ['static-instances', slot.publicId, slot.version, null, false],
    queryFn: ({ signal }) => listStaticInstances(slot.publicId, slot.version, undefined, signal),
    staleTime: 0,
  })
  if (choices.isPending) return <p role="status">Загрузка экземпляров…</p>
  if (choices.isError) return <p role="alert" className="content-field-error">
    Не удалось загрузить экземпляры. <button type="button" className="content-editor-button" disabled={disabled}
      onClick={() => void choices.refetch()}>Повторить</button>
  </p>
  return <InstanceList items={choices.data} onSelect={select} disabled={disabled || choices.isFetching} selectedId={selectedId}
    empty="Нет опубликованных статических экземпляров этого типа и версии"
    renderUsage={item => <InstanceUsages id={item.publicId} />} />
}

type Intent = 'browse' | 'replace' | 'detach'

export function StaticInstanceSlot({ slot, node, schema, depth, disabled, onChange, children }: Props) {
  const [intent, setIntent] = useState<Intent | null>(null)
  const [error, setError] = useState('')
  const root = useRef<HTMLDivElement>(null)
  const restoreFocus = useRef(false)
  const reference = node.instanceRef
  const item = reference?.published
  const active = (reference ? intent !== 'detach' : intent === 'browse') ? 'static' : 'new'
  const choosing = active === 'static' && (!reference || intent === 'replace')

  useLayoutEffect(() => {
    if (!restoreFocus.current) return
    restoreFocus.current = false
    root.current?.querySelector<HTMLButtonElement>('[role="tab"][aria-selected="true"]')?.focus()
  })

  function finish() {
    restoreFocus.current = true
    setIntent(null)
    setError('')
  }

  function change(selected?: StaticInstanceDto) {
    try {
      const next = selected ? linkInstance(node, selected) : unlinkInstance(node, schema, depth)
      onChange(next)
      finish()
    } catch (problem) {
      setError(problem instanceof Error ? problem.message : 'Не удалось изменить привязку. Повторите выбор.')
    }
  }

  const binding = <div className="instance-binding">
    {reference
      ? <Link to={'/content?' + new URLSearchParams({ item: reference.publicId, ...(item && { version: item.version }) })}>
          {item ? <>{item.name} <small>v{item.version}</small></> : 'Открыть экземпляр'}
        </Link>
      : <span>Без привязки</span>}
    <div className="instance-binding-actions">
      {reference && !choosing && <button type="button" className="content-editor-button" disabled={disabled}
        aria-label={'Отвязать · ' + slot.label} onClick={() => change()}>Отвязать</button>}
      {choosing || active === 'new'
        ? <button type="button" className="content-editor-button" disabled={disabled}
            aria-label={'Отмена · ' + slot.label} onClick={finish}>Отмена</button>
        : <button type="button" className="content-editor-button" disabled={disabled}
            aria-label={'Заменить · ' + slot.label} onClick={() => setIntent('replace')}>Заменить</button>}
    </div>
  </div>

  return <div ref={root} className="static-instance-slot">
    <InstanceTabs label={slot.label} active={active} disabled={disabled} onChange={tab => {
      setError('')
      setIntent(tab === 'new' ? (reference ? 'detach' : null) : (reference ? null : 'browse'))
    }} newPanel={reference ? active === 'new' && binding : children}>
      {binding}
      {choosing && <InstanceChoices slot={slot} disabled={disabled} selectedId={reference?.publicId} select={change} />}
    </InstanceTabs>
    {error && <p role="alert" className="content-field-error">{error}</p>}
  </div>
}
