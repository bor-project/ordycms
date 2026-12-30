import { useId, useRef, useState } from 'react'
import { Link, useNavigate } from 'react-router'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { httpClient } from '../../../api/http-client.ts'
import { ChevronRightIcon } from '../../../ui/icons.tsx'
import { contentErrorMessage, listStaticInstances } from '../api.ts'
import type { ContentItemDto, ModelSchemaDto } from '../contracts.ts'
import { InstanceList } from './InstanceTabs.tsx'
import './instance-usages.css'

interface Usage {
  publicId: string
  name: string
  version: string
  page: string | null
  slot: string | null
  pageLabel: string | null
  slotLabel: string | null
  isPublished: boolean
}

export function StaticProperty({ value, onChange, disabled }: {
  value: boolean
  onChange: (value: boolean) => void
  disabled: boolean
}) {
  return <label className="instance-property">
    <input type="checkbox" checked={value} disabled={disabled}
      onChange={event => onChange(event.target.checked)} />
    Статический
  </label>
}

function usagesQuery(id: string) {
  return {
    queryKey: ['instance-usages', id],
    queryFn: async ({ signal }: { signal: AbortSignal }) => {
      const url = '/content/items/' + encodeURIComponent(id) + '/usages'
      return (await httpClient.get<Usage[]>(url, { signal })).data
    },
  }
}

function usageLink(usage: Usage) {
  const { publicId: item, page, version, slot } = usage
  return '/content?' + new URLSearchParams({ item, version, ...(page && { page }), ...(slot && { slot }) })
}

export function InstanceUsages({ id }: { id: string }) {
  const [limit, setLimit] = useState(8)
  const [open, setOpen] = useState(false)
  const usages = useQuery({ ...usagesQuery(id), enabled: open })
  return <details className="instance-usages" onToggle={event => setOpen(event.currentTarget.open)}>
    <summary>Где используется</summary>
    {open && (usages.isPending ? <p role="status">Загрузка…</p>
      : usages.isError ? <p role="alert">Не удалось загрузить список. <button type="button" onClick={() => usages.refetch()}>Повторить</button></p>
      : !usages.data.length ? <p>Пока нигде не используется</p>
      : <>
        {usages.data.slice(0, limit).map(usage => {
          const link = usageLink(usage)
          return <Link key={link} to={link}>
            <span>
              <strong>{usage.name} <small>v{usage.version}</small></strong>
              <small>{[usage.pageLabel, usage.slotLabel, !usage.isPublished && 'Черновик'].filter(Boolean).join(' / ')}</small>
            </span>
            <ChevronRightIcon />
          </Link>
        })}
        {limit < usages.data.length && <button className="content-action compact" type="button"
          onClick={() => setLimit(limit + 8)}>Показать ещё</button>}
      </>)}
  </details>
}

export function StaticInstances({ schema, code }: { schema: ModelSchemaDto; code: string }) {
  const navigate = useNavigate()
  const { modelPublicId, version } = schema
  const rows = useQuery({
    queryKey: ['static-instances', modelPublicId, version, code, true],
    queryFn: ({ signal }) => listStaticInstances(modelPublicId, version, code, signal, true),
    staleTime: 0,
  })
  if (rows.isPending) return <p role="status">Загрузка экземпляров…</p>
  if (rows.isError) return <p role="alert">Не удалось загрузить экземпляры. <button type="button" onClick={() => rows.refetch()}>Повторить</button></p>
  return <InstanceList items={rows.data} empty="Нет статических экземпляров этого типа"
    onSelect={row => navigate('/content?' + new URLSearchParams({ item: row.publicId, version: row.version }))}
    renderUsage={row => <InstanceUsages id={row.publicId} />} />
}

export function RemoveInstance({ item, disabled, onBusy }: {
  item: ContentItemDto
  disabled: boolean
  onBusy: (source: string, value: boolean) => void
}) {
  const id = item.publicId
  const key = 'remove:' + id
  const confirm = useRef<HTMLDialogElement>(null)
  const title = useId()
  const navigate = useNavigate()
  const client = useQueryClient()
  const usages = useQuery(usagesQuery(id))
  const remove = useMutation({
    mutationFn: () => httpClient.post('/content/items/' + encodeURIComponent(id) + '/removals',
      { expectedLatestVersion: item.latestVersion, expectedSequence: item.activeSequence }),
    onMutate: () => onBusy(key, true),
    onSuccess: () => {
      onBusy(key, false)
      confirm.current?.close()
      navigate('/content', { replace: true })
      for (const queryKey of [['content', 'items'], ['site-instances'], ['static-instances'], ['instance-usages'], ['field-static-items'], ['content', 'shared-areas']]) {
        void client.invalidateQueries({ queryKey })
      }
    },
    onError: () => { void usages.refetch() },
    onSettled: () => onBusy(key, false),
  })
  const attached = !!usages.data?.length
  const blocked = disabled || !usages.isSuccess || attached
  return <>
    <button type="button" className="content-action danger" disabled={blocked || remove.isPending}
      title={attached ? 'Сначала отвяжите экземпляр во всех объектах' : undefined}
      onClick={() => { remove.reset(); confirm.current?.showModal() }}>Удалить</button>
    <dialog ref={confirm} aria-labelledby={title} className="content-confirm" onCancel={event => {
      if (remove.isPending) event.preventDefault()
    }}>
      <h2 id={title}>Удалить экземпляр со всеми версиями из каталога?</h2>
      {remove.isError && <p className="content-alert" role="alert">{contentErrorMessage(remove.error)}</p>}
      <div className="content-confirm-actions">
        <button type="button" className="content-action" autoFocus disabled={remove.isPending}
          onClick={() => confirm.current?.close()}>Отмена</button>
        <button type="button" className="content-action danger" disabled={blocked || remove.isPending}
          onClick={() => remove.mutate()}>Удалить</button>
      </div>
    </dialog>
  </>
}
