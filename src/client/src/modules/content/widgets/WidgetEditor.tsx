import { useQueryClient } from '@tanstack/react-query'
import { VersionEditor } from '../components/VersionEditor.tsx'
import type { FieldSummary } from '../fields/contracts.ts'
import { saveWidget } from './api.ts'
import { conditionIssue } from './conditions.ts'
import type { WidgetDraft, WidgetSummary } from './contracts.ts'
import { widgetIssue } from './model.ts'
import { WidgetComposition } from './WidgetComposition.tsx'
import { WidgetConditions } from './WidgetConditions.tsx'
import { WidgetUsages } from './WidgetLinks.tsx'
import { WidgetPreview } from './WidgetPreview.tsx'

interface EditorProps {
  row?: WidgetSummary
  version: string
  basis?: WidgetDraft
  catalog: WidgetSummary[]
  fields: FieldSummary[]
}

const empty: WidgetDraft = { code: '', name: '', members: [], conditions: [] }
const tabs = [['fields', 'Состав'], ['conditions', 'Условия'], ['preview', 'Проверка']]

export function WidgetEditor({ row, version, basis = empty, catalog, fields }: EditorProps) {
  const client = useQueryClient()
  const id = row?.publicId ?? ''
  return <VersionEditor kind="widget" row={row} version={version} basis={basis} tabs={tabs}
    validate={draft => widgetIssue(draft, catalog, id)}
    checkConditions={draft => conditionIssue(draft.members, draft.conditions)}
    persist={(draft, expected) => saveWidget(client, draft, fields, id, version, expected)}
    usages={back => row && <WidgetUsages row={row} fields={fields} back={back} />}>
    {({ tab, draft, change, focus, address }) => <>
      {tab === 'fields' && <WidgetComposition draft={draft} fields={fields} creating={!row}
        focus={focus} change={change} back={address} />}
      {tab === 'conditions' && <WidgetConditions members={draft.members} conditions={draft.conditions}
        change={conditions => change({ ...draft, conditions })} />}
      {tab === 'preview' && <WidgetPreview members={draft.members} conditions={draft.conditions} />}
    </>}
  </VersionEditor>
}
