import { queryOptions } from '@tanstack/react-query'
import { httpClient } from '../../../api/http-client.ts'
import type { ModelSchemaDto } from '../contracts.ts'
import { getSchemaVersion } from '../schema/api.ts'
import { siteInput } from './model.ts'
import type { SiteDefinition, SiteSummary, SiteInstance } from './contracts.ts'

const path = '/content/sites'
const sitePath = (id: string) => path + '/' + encodeURIComponent(id)

export const siteCatalog = queryOptions({
  queryKey: ['sites'],
  queryFn: async ({ signal }) => (await httpClient.get<SiteSummary[]>(path, { signal })).data,
})

export function siteInstances(id: string) {
  return queryOptions({
    queryKey: ['site-instances', id],
    queryFn: async ({ signal }) => (await httpClient.get<SiteInstance[]>(sitePath(id) + '/instances', { signal })).data,
  })
}

export function siteVersion(id: string, version: string) {
  return queryOptions({
    queryKey: ['site-version', id, version],
    staleTime: Infinity,
    queryFn: async ({ signal }) => {
      const schema = await getSchemaVersion(id, version, signal)
      const site = schema.designer?.site
      if (!site) throw new Error('В этой версии нет типа сайта. Выберите другую версию.')
      return siteInput(site)
    },
  })
}

export async function saveSite(draft: SiteDefinition, id: string, baseVersion: string, expectedLatestVersion: string) {
  const site = siteInput(draft)
  const result = id
    ? await httpClient.post<ModelSchemaDto>(sitePath(id) + '/versions', { site, baseVersion, expectedLatestVersion })
    : await httpClient.post<ModelSchemaDto>(path, site)
  return result.data
}
