import { queryOptions } from '@tanstack/react-query'
import { httpClient } from '../../../api/http-client.ts'
import type { ModelSchemaDto } from '../contracts.ts'
import { getSchemaVersion } from '../schema/api.ts'
import type { Blueprint, BlueprintKind, BlueprintSummary, FieldType } from './contracts.ts'

export const fieldTypes = queryOptions({
  queryKey: ['field-types'],
  queryFn: async ({ signal }) => (await httpClient.get<FieldType[]>('/content/field-types', { signal })).data,
})

export function blueprintCatalog(kind: BlueprintKind) {
  return queryOptions({
    queryKey: [kind + 's', 'blueprints'],
    queryFn: async ({ signal }) =>
      (await httpClient.get<BlueprintSummary[]>('/content/blueprints', { params: { kind }, signal })).data,
  })
}

export function blueprintVersion(kind: BlueprintKind, id: string, version: string) {
  return queryOptions({
    queryKey: ['blueprint', kind, id, version],
    staleTime: Infinity,
    enabled: !!id && !!version,
    queryFn: async ({ signal }) => {
      const result = await getSchemaVersion(id, version, signal)
      const blueprint = result.designer?.blueprint
      if (blueprint?.kind !== kind) throw new Error('В этой версии нет выбранного типа. Откройте другую версию.')
      return blueprint
    },
  })
}

export async function saveBlueprint(blueprint: Blueprint, id: string, baseVersion: string, expectedLatestVersion: string) {
  if (!id) return (await httpClient.post<ModelSchemaDto>('/content/blueprints', blueprint)).data
  const path = '/content/blueprints/' + encodeURIComponent(id) + '/versions'
  return (await httpClient.post<ModelSchemaDto>(path, { baseVersion, expectedLatestVersion, blueprint })).data
}
