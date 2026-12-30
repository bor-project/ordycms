import { useMemo, useState } from 'react'
import type { DraftNode, ModelSchemaDto } from '../contracts.ts'
import { bindBlueprint } from '../builder/structure.ts'
import { createDraft, validateDraft } from '../draft.ts'
import { InstanceEditor } from '../instances/InstanceEditor.tsx'

export default function WidgetSample({ schema }: { schema: ModelSchemaDto }) {
  const model = useMemo(() => bindBlueprint(schema), [schema])
  const [initial] = useState<DraftNode | undefined>(() => {
    const root = model.types.find(type => type.code === model.designer?.blueprint?.code)
    if (root) return createDraft(model, root.id)
  })
  const [node, setNode] = useState(initial)
  if (!node) return <p role="alert">Не удалось открыть виджет. Проверьте его версию.</p>
  const issues = node === initial ? [] : validateDraft(node, model)
  return <InstanceEditor schema={model} value={node} issues={issues} onChange={setNode} />
}
