import { useQuery, useQueryClient } from '@tanstack/react-query'
import type { QueryClient } from '@tanstack/react-query'
import type { FieldDefinition, FieldSummary, FieldTarget } from './contracts.ts'
import { fieldHistory, typeTargets } from './api.ts'
import { activeFields, asTarget, references } from './model.ts'
import { getSchemaVersion } from '../schema/api.ts'

async function resolveTarget(client: QueryClient, id: string, signal: AbortSignal): Promise<FieldTarget> {
  const [publicId, version, typeCode] = id.split(/[@:]/)
  if (typeCode) {
    const schema = await getSchemaVersion(publicId, version, signal)
    const form = schema.designer?.types.find(item => item.code === typeCode)
    if (form) return { id, level: form.role === 'element' ? 2 : 1, code: form.code, name: form.label, inactive: true }
  } else {
    const history = await client.fetchQuery({ ...fieldHistory(publicId), staleTime: 30000 })
    const found = history.find(item => item.version === version)
    if (found) return asTarget(id, found.definition, true)
  }
  throw new Error('Не удалось найти закреплённую версию. Обновите страницу.')
}

export function useTargets(catalog: FieldSummary[], owner: string, field: FieldDefinition) {
  const client = useQueryClient()
  const enabled = ['computed', 'slug', 'join', 'relationship', 'list'].includes(field.kind)
  const types = useQuery({ ...typeTargets, enabled })
  const current = [...activeFields(catalog, owner), ...types.data ?? []]
  const ids = references(field)
  const pinned = useQuery({
    queryKey: ['field-references', ids, current.map(t => t.id)],
    enabled: enabled && types.isSuccess && ids.length > 0,
    staleTime: Infinity,
    queryFn: async ({ signal }) => {
      return resolvePinned(client, current, ids, signal)
    },
  })
  return {
    targets: [...current, ...pinned.data ?? []],
    loading: types.isLoading || pinned.isLoading,
    error: types.error ?? pinned.error,
    retry: () => types.error ? types.refetch() : pinned.refetch(),
  }
}

export async function resolvePinned(client: QueryClient, current: FieldTarget[], ids: string[], signal: AbortSignal) {
  const byId = new Map(current.map(t => [t.id, t]))
  const extra: FieldTarget[] = []
  const visited = new Set<string>()
  let pending = ids
  while (pending.length) {
    const batch = [...new Set(pending)].filter(id => !visited.has(id))
    pending = []
    const found = await Promise.all(batch.map(id => byId.get(id) ?? resolveTarget(client, id, signal)))
    for (const target of found) {
      visited.add(target.id)
      if (!byId.has(target.id)) extra.push(target)
      if (target.definition?.kind === 'list') pending.push(...references(target.definition))
    }
  }
  return extra
}
