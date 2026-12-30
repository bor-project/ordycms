import type { DraftNode, ScalarDraft } from '../contracts.ts'
import { withDraftChanges } from '../draft.ts'

export function selectedMedia(node?: DraftNode): string[] {
  if (node?.kind === 'array') return node.items.flatMap(selectedMedia)
  return node?.kind === 'text' && node.value ? [String(node.value)] : []
}

export function assignMedia(node: DraftNode, ids: string[], itemTypeId?: string | null): DraftNode {
  if (node.kind === 'text') return withDraftChanges(node, { ...node, value: ids[0] ?? '' })
  if (node.kind !== 'array' || !itemTypeId) throw new Error('В схеме отсутствует тип файла.')
  const previous = new Map(node.items.filter((item): item is ScalarDraft => item.kind === 'text')
    .map(item => [String(item.value), item]))
  const items = ids.map((value): ScalarDraft => previous.get(value) ?? { kind: 'text', typeId: itemTypeId, value })
  return withDraftChanges(node, { ...node, items })
}
