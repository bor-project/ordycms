import { queryOptions } from '@tanstack/react-query'
import type { QueryClient } from '@tanstack/react-query'
import { httpClient } from '../../../api/http-client.ts'
import { activeFields, asTarget, references } from '../fields/model.ts'
import { resolvePinned } from '../fields/use-targets.ts'
import type { FieldSummary } from '../fields/contracts.ts'
import { createSchema, createSchemaVersion, getSchemaCatalog, getSchemaVersion } from '../schema/api.ts'
import { toSchemaTypes, validateSchemaDraft } from '../schema/model.ts'
import { compileWidget, pinnedId, readWidget, widgetForm } from './model.ts'
import type { WidgetDraft, WidgetSummary } from './contracts.ts'

export const widgetCatalog = queryOptions({
  queryKey: ['widgets'],
  queryFn: async ({ signal }) => (await httpClient.get<WidgetSummary[]>('/content/widgets', { signal })).data,
})

export function widgetVersion(client: QueryClient, id: string, version: string, fields: FieldSummary[]) {
  return queryOptions({
    queryKey: ['widget-version', id, version],
    staleTime: Infinity,
    enabled: !!id && !!version,
    queryFn: async ({ signal }) => {
      const schema = await getSchemaVersion(id, version, signal)
      const pins = widgetForm(schema).fields.map(pinnedId)
      const current = activeFields(fields, '')
      const missing = await resolvePinned(client, current, pins, signal)
      return readWidget(schema, [...current, ...missing])
    },
  })
}

export async function saveWidget(client: QueryClient, draft: WidgetDraft, catalog: FieldSummary[],
  id: string, baseVersion: string, expectedLatestVersion: string) {
  const versions = new Map(activeFields(catalog, '').map(target => [target.id, target]))
  const ids = new Set<string>()
  for (const member of draft.members) {
    const field = member.definition
    const key = member.publicId + '@' + member.version
    versions.set(key, asTarget(key, field))
    if (field.kind === 'list' && field.level === 3) {
      for (const ref of references(field)) ids.add(ref)
    }
  }
  const current = [...versions.values()]
  const [missing, limits] = await Promise.all([
    client.fetchQuery({
      queryKey: ['widget-dependencies', [...ids], [...versions.keys()]],
      queryFn: ({ signal }) => resolvePinned(client, current, [...ids], signal),
      staleTime: Infinity,
    }),
    client.fetchQuery({ queryKey: ['schemas', 'catalog'], staleTime: Infinity, queryFn: ({ signal }) => getSchemaCatalog(signal) }),
  ])
  const schema = compileWidget(draft, [...current, ...missing])
  const issues = validateSchemaDraft(schema, limits, true)
  if (issues.length) throw new Error(issues[0].message)
  const types = toSchemaTypes(schema)
  return id ? createSchemaVersion(id, { baseVersion, expectedLatestVersion, types, designer: schema.designer })
    : createSchema({ code: schema.code, types, designer: schema.designer })
}
