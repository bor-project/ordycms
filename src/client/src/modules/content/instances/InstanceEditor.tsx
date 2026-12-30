import { useId, useLayoutEffect, useRef, useState } from 'react'
import { createPortal } from 'react-dom'
import { useInRouterContext, useSearchParams } from 'react-router'
import { ChevronRightIcon } from '../../../ui/icons.tsx'
import type { Blueprint, RegionRule } from '../builder/contracts.ts'
import { regionsOf } from '../builder/structure.ts'
import type { ContentFieldsProps } from '../components/ContentFields.tsx'
import type { InstanceTab } from '../components/InstanceTabs.tsx'
import { InstanceTabs } from '../components/InstanceTabs.tsx'
import { StaticProperty } from '../components/InstanceUsages.tsx'
import { InstanceChoices } from '../components/StaticInstanceSlot.tsx'
import type { ModelSchemaDto, ObjectDraft, StaticInstanceDto } from '../contracts.ts'
import { linkInstance, unlinkInstance, validateDraft, withDraftChanges } from '../draft.ts'
import { InstanceForm } from './InstanceForm.tsx'
import type { UsageFocus } from './InstanceForm.tsx'
import { availableTypes, newPlacement, placements, savePlacement } from './model.ts'
import type { ChildType, Placement } from './model.ts'
import { pagePathIssue } from './path.ts'
import './instances.css'

interface Step {
  region: RegionRule
  index: number
  entry?: Placement
  tab: InstanceTab
  selected?: StaticInstanceDto
  attempted?: boolean
  error?: string
  focus?: UsageFocus
}

interface EditorProps extends ContentFieldsProps {
  value: ObjectDraft
  blueprint: Blueprint
  trail?: UsageFocus[]
}

function openStep(region: RegionRule, index: number, entry?: Placement): Step {
  const ref = entry?.child.instanceRef
  return { region, index, entry, tab: ref ? 'static' : 'new', selected: ref?.published ?? undefined }
}

function initialSteps({ trail = [], value, blueprint }: EditorProps): Step[] {
  const steps: Step[] = []
  for (const [level, focus] of trail.entries()) {
    if (!trail[level + 1]) break
    const region = regionsOf(blueprint).find(item => item.code === focus.region)
    if (!region) break
    const entry = placements(value, region)[focus.index]
    if (!entry || entry.child.instanceRef) break
    steps.push({ ...openStep(region, focus.index, entry), focus: trail[level + 1] })
    value = entry.child
    blueprint = entry.rule.target
  }
  return steps
}

export function InstanceEditor(props: ContentFieldsProps) {
  const routed = useInRouterContext()
  const blueprint = props.schema.designer?.blueprint
  if (props.value.kind !== 'object' || !blueprint) return null
  const editor = { ...props, value: props.value, blueprint }
  return routed ? <RoutedEditor {...editor} /> : <Editor {...editor} />
}

function RoutedEditor(props: EditorProps) {
  const [params] = useSearchParams()
  const page = params.get('page')
  const slot = params.get('slot')
  const trail: UsageFocus[] = []
  if (page && /^\d+$/.test(page)) trail.push({ region: 'children', index: Number(page) })
  for (const segment of slot?.split('/') ?? []) {
    const part = segment.match(/^([a-z][a-z0-9_]*):(\d+)$/)
    if (!part) break
    trail.push({ region: part[1], index: Number(part[2]) })
  }
  return <Editor {...props} key={JSON.stringify([props.sessionKey, page, slot])} trail={trail} />
}

function Editor(props: EditorProps) {
  const { schema, blueprint, value, issues = [], disabled = false, sessionKey = 'instance', onChange, onBusyChange, trail } = props
  const [steps, setSteps] = useState<Step[]>(() => initialSteps(props))
  const step = steps.at(-1)
  const previous = steps.at(-2)?.entry
  const parent = previous?.child ?? value
  const focus = trail?.[0]

  function open(region: RegionRule, index: number, entry?: Placement) {
    setSteps([...steps, openStep(region, index, entry)])
  }

  function replace(next: Step) {
    setSteps([...steps.slice(0, -1), next])
  }

  function apply(entry: Placement) {
    if (!step || disabled) return
    const next = savePlacement(parent, step.region, step.index, entry)
    if (previous) {
      const focus = { region: step.region.code, index: step.index }
      setSteps([...steps.slice(0, -2), { ...steps[steps.length - 2], entry: { ...previous, child: next }, focus }])
    } else {
      onChange(next)
      setSteps([])
    }
  }

  return <>
    <InstanceForm node={value} schema={schema} blueprint={blueprint} sessionKey={sessionKey}
      issues={issues} disabled={disabled} onChange={onChange} onBusyChange={onBusyChange} onOpen={open} focus={focus} />
    {step && typeof document !== 'undefined' && createPortal(
      <InstanceDialog step={step} schema={schema} parent={parent} disabled={disabled}
        sessionKey={sessionKey + ':' + steps.length + ':' + step.region.code + ':' + step.index}
        update={replace} onOpen={open} apply={apply} cancel={() => setSteps(steps.slice(0, -1))} />,
      document.body,
    )}
  </>
}

interface DialogProps {
  step: Step
  parent: ObjectDraft
  schema: ModelSchemaDto
  disabled: boolean
  sessionKey: string
  onOpen: (region: RegionRule, index: number, entry?: Placement) => void
  update: (next: Step) => void
  apply: (entry: Placement) => void
  cancel: () => void
}

function InstanceDialog({ step, parent, schema, sessionKey, disabled, update, onOpen, apply, cancel }: DialogProps) {
  const { region, index, entry, tab, selected, attempted, error } = step
  const [busy, setBusy] = useState(false)
  const dialog = useRef<HTMLDialogElement>(null)
  const heading = useRef<HTMLHeadingElement>(null)
  const title = useId()
  const blocked = disabled || busy
  const entries = placements(parent, region)
  const editing = index < entries.length
  const path = entry?.path
  const target = entry?.rule.target

  useLayoutEffect(() => {
    const element = dialog.current!
    element.showModal()
    return () => element.close()
  }, [])

  useLayoutEffect(() => {
    heading.current?.focus()
    dialog.current?.scrollTo(0, 0)
  }, [sessionKey, target])

  function choose(rule: ChildType) {
    try {
      const next = newPlacement(schema, parent, region, rule)
      update(openStep(region, index, next))
    } catch (problem) {
      update({ ...step, error: problem instanceof Error ? problem.message : 'Не удалось создать экземпляр. Выберите тип ещё раз.' })
    }
  }

  function switchTab(next: InstanceTab) {
    if (!entry || blocked) return
    if (next === 'new' && entry.child.instanceRef) {
      const child = unlinkInstance(entry.child, schema, 0)
      if (child.kind === 'object') update({ ...step, tab: next, entry: { ...entry, child } })
    } else {
      update({ ...step, tab: next })
    }
  }

  function addressProblem() {
    if (!path) return null
    const issue = pagePathIssue(String(path.value))
    if (issue) return issue
    return entries.some((item, position) => position !== index && item.path?.value === path.value)
      ? 'Этот адрес уже используется. Укажите другой.' : null
  }

  const addressError = attempted && addressProblem()
  const issues = attempted && tab === 'new' && entry ? validateDraft(entry.child, schema) : []
  const generalIssue = issues.find(issue => !issue.path || issue.path === '/skeleton')

  function submit() {
    if (blocked || !entry) return
    if (addressProblem() || (tab === 'new' && (attempted ? issues : validateDraft(entry.child, schema)).length)) {
      update({ ...step, attempted: true })
      window.requestAnimationFrame(() => {
        const firstIssue = dialog.current?.querySelector<HTMLElement>('[aria-invalid="true"], [role="alert"]')
        firstIssue?.scrollIntoView({ block: 'center' })
        firstIssue?.focus({ preventScroll: true })
      })
      return
    }
    if (tab === 'new') apply(entry)
    else if (selected) apply({ ...entry, child: linkInstance(entry.child, selected) })
  }

  return <dialog ref={dialog} className="instance-dialog" aria-labelledby={title}
    onCancel={event => {
      event.preventDefault()
      if (!blocked) cancel()
    }}>
    <div className="instance-body">
      <h2 ref={heading} id={title} tabIndex={-1}>{target?.name ?? 'Выберите тип'}</h2>
      {entry && target ? <>
        {path && <label className="instance-path">
          Адрес страницы
          <input className="content-editor-input" type="text" value={String(path.value)} disabled={blocked}
            onChange={event => update({ ...step, entry: { ...entry, path: withDraftChanges(path, { ...path, value: event.target.value }) } })}
            placeholder="/novosti" spellCheck={false} aria-invalid={!!addressError} />
          {addressError && <span role="alert" className="content-field-error">{addressError}</span>}
        </label>}
        <InstanceTabs active={tab} onChange={switchTab} label={target.name} disabled={blocked}
          newPanel={!entry.child.instanceRef && <>
            <StaticProperty value={!!entry.child.makeStatic} disabled={blocked}
              onChange={flag => update({ ...step, entry: { ...entry, child: withDraftChanges(entry.child, { ...entry.child, makeStatic: flag }) } })} />
            <InstanceForm key={sessionKey} node={entry.child} schema={schema} blueprint={target} disabled={blocked}
              sessionKey={sessionKey} issues={issues} focus={step.focus} onOpen={onOpen} onBusyChange={setBusy}
              onChange={child => update({ ...step, entry: { ...entry, child } })} />
            {generalIssue && <p className="content-field-error" role="alert">{generalIssue.message}</p>}
          </>}>
          <InstanceChoices slot={{ ...entry.rule, label: target.name }} selectedId={selected?.publicId} disabled={blocked}
            select={item => update({ ...step, selected: item })} />
        </InstanceTabs>
      </> : <div className="region-options">
        {availableTypes(region, entries).map(rule => <button key={rule.publicId} type="button" disabled={blocked}
          onClick={() => choose(rule)}>
          <span>{rule.target.name}{rule.required && <span className="content-required" aria-label="Обязательный"> *</span>}</span>
          <ChevronRightIcon />
        </button>)}
      </div>}
      {error && <p role="alert" className="content-field-error">{error}</p>}
    </div>
    <div className="instance-actions-row">
      <button type="button" className="content-action" disabled={blocked} onClick={cancel}>Отмена</button>
      {entry && <button type="button" className="content-action primary" disabled={blocked || tab === 'static' && !selected}
        onClick={submit}>{editing ? 'Применить' : 'Добавить'}</button>}
    </div>
  </dialog>
}
