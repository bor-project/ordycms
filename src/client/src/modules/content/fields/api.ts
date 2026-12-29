import { queryOptions } from '@tanstack/react-query'
import { httpClient } from '../../../api/http-client.ts'
import type { FieldDefinition, FieldSummary, FieldTarget, FieldUsage, FieldVersion } from './contracts.ts'

const path = '/content/fields'
const itemPath = (id: string) => path + '/' + encodeURIComponent(id)

function normalize(field: FieldDefinition): FieldDefinition {
  return Object.fromEntries(Object.entries(field).filter(([, value]) => value != null)) as FieldDefinition
}

function summary(row: FieldSummary): FieldSummary {
  return { ...row, latest: normalize(row.latest), active: row.active && normalize(row.active) }
}

export const fieldCatalog = queryOptions({
  queryKey: ['fields'],
  queryFn: async ({ signal }) => (await httpClient.get<FieldSummary[]>(path, { signal })).data.map(summary),
})

export const typeTargets = queryOptions({
  queryKey: ['field-targets'],
  queryFn: async ({ signal }) => (await httpClient.get<FieldTarget[]>(path + '/targets', { signal })).data,
})

export const fieldHistory = (id: string) => queryOptions({
  queryKey: ['field-history', id], enabled: !!id,
  queryFn: async ({ signal }) => (await httpClient.get<FieldVersion[]>(itemPath(id) + '/versions', { signal }))
    .data.map(row => ({ ...row, definition: normalize(row.definition) })),
})

export const fieldUsages = (id: string) => queryOptions({
  queryKey: ['field-usages', id], enabled: !!id,
  queryFn: async ({ signal }) => (await httpClient.get<FieldUsage[]>(itemPath(id) + '/usages', { signal })).data,
})

export async function saveField(definition: FieldDefinition, row?: FieldSummary, baseVersion?: string) {
  const response = row
    ? await httpClient.post<FieldSummary>(itemPath(row.publicId) + '/versions',
      { definition, baseVersion, expectedLatestVersion: row.latestVersion })
    : await httpClient.post<FieldSummary>(path, definition)
  return summary(response.data)
}

export async function activateField(row: FieldSummary, version: string | null) {
  const result = await httpClient.post<FieldSummary>(itemPath(row.publicId) + '/activations',
    { version, expectedSequence: row.activeSequence })
  return summary(result.data)
}

export const staticItems = (target: string) => queryOptions({
  queryKey: ['field-static-items', target],
  queryFn: async ({ signal }) => (await httpClient.get<{ publicId: string; name: string }[]>(path + '/static-items',
    { params: { target }, signal })).data,
})
