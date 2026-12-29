import { useInfiniteQuery } from '@tanstack/react-query'
import { ChevronRightIcon } from '../../../ui/icons.tsx'
import { contentErrorMessage, listModelVersions } from '../api.ts'
import type { VersionSummary } from './type-directory.ts'

interface HistoryProps {
  row: VersionSummary
  version: string
  open: (version: string) => void
  disabled: boolean
}

export function VersionHistory({ row, version, open, disabled }: HistoryProps) {
  const versions = useInfiniteQuery({
    queryKey: ['content', 'model-versions', row.publicId],
    initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam, signal }) => listModelVersions(row.publicId, pageParam, signal),
    getNextPageParam: page => page.nextCursor ?? undefined,
  })
  if (versions.isPending) return <p role="status">Загрузка версий…</p>
  return <div className="field-stack">
    {versions.isError && <p role="alert">{contentErrorMessage(versions.error)} <button type="button" onClick={() => versions.refetch()}>Повторить</button></p>}
    <div className="field-table">
      {versions.data?.pages.flatMap(page => page.items).map(item =>
        <button className="field-open field-version" key={item.id} type="button"
          disabled={disabled} onClick={() => open(item.version)} aria-current={version === item.version ? 'true' : undefined}>
          <strong>v{item.version}</strong>
          {item.version === row.activeVersion && <span className="field-success">Опубликована</span>}
          {item.version === row.latestVersion && item.version !== row.activeVersion && <span>Последний черновик</span>}
          <small>{new Date(item.createdAt).toLocaleString('ru-RU')}</small><ChevronRightIcon />
        </button>)}
    </div>
    {versions.hasNextPage && <button className="field-button" type="button"
      disabled={versions.isFetchingNextPage} onClick={() => versions.fetchNextPage()}>Ещё версии</button>}
  </div>
}
