import { queryOptions } from '@tanstack/react-query'
import { httpClient } from '../../../api/http-client.ts'
import type { ModelSchemaDto } from '../contracts.ts'
import { getSchemaVersion } from '../schema/api.ts'
import { pageInput } from './model.ts'
import type { PageDefinition, PageSummary } from './contracts.ts'

const path = '/content/pages'

export const pageCatalog = queryOptions({
  queryKey: ['pages'],
  queryFn: async ({ signal }) => (await httpClient.get<PageSummary[]>(path, { signal })).data,
})

export function pageVersion(id: string, version: string) {
  return queryOptions({
    queryKey: ['page-version', id, version],
    staleTime: Infinity,
    queryFn: async ({ signal }) => {
      const schema = await getSchemaVersion(id, version, signal)
      const page = schema.designer?.page
      if (!page) throw new Error('В этой версии нет страницы. Выберите другую версию.')
      return pageInput(page)
    },
  })
}

export async function savePage(draft: PageDefinition, id: string, baseVersion: string, expectedLatestVersion: string) {
  const page = pageInput(draft)
  const result = id
    ? await httpClient.post<ModelSchemaDto>(path + '/' + encodeURIComponent(id) + '/versions',
      { page, baseVersion, expectedLatestVersion })
    : await httpClient.post<ModelSchemaDto>(path, page)
  return result.data
}
