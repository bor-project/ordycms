import { useEffect, useId, useRef, useState } from 'react'
import type { ReactNode } from 'react'
import { useQuery } from '@tanstack/react-query'
import { listSharedAreas } from '../api.ts'
import type { AreaSource, BlockType } from '../designer-contracts.ts'
import type { AreaEntry } from './model.ts'

export function Dialog({ title, children, close, wide }: { title: string; children: ReactNode; close: () => void; wide?: boolean }) {
  const ref = useRef<HTMLDialogElement>(null)
  const id = useId()
  useEffect(() => {
    const element = ref.current!
    element.showModal()
    return () => element.close()
  }, [])
  return <dialog ref={ref} aria-labelledby={id} className="layout-dialog" data-wide={wide}
    onKeyDown={event => {
      if (event.key === 'Enter' && event.target instanceof HTMLInputElement) event.preventDefault()
    }}
    onCancel={event => {
    event.preventDefault()
    close()
  }}>
    <header><h2 id={id}>{title}</h2><button type="button" className="content-editor-icon" aria-label="Закрыть" onClick={close}>×</button></header>
    {children}
  </dialog>
}

export function BlockChooser({ entries, onChoose }: { entries: BlockType[]; onChoose: (block: BlockType) => void }) {
  const [search, setSearch] = useState('')
  const visible = entries.filter(block => [block.label, block.group, block.code].some(value => value.toLowerCase().includes(search.trim().toLowerCase())))
  return <>
    <input type="search" autoFocus aria-label="Поиск блока" placeholder="Найти блок" className="content-search" value={search}
      onChange={event => setSearch(event.currentTarget.value)} />
    {Array.from(new Set(visible.map(block => block.group))).map(group => <section key={group} className="layout-catalog">
      <h3>{group}</h3>
      <div>{visible.filter(block => block.group === group).map(block =>
        <button type="button" key={block.code} onClick={() => onChoose(block)}>
          <span aria-hidden="true">{block.icon}</span>{block.label}
        </button>)}</div>
    </section>)}
    {!visible.length && <p className="content-empty-label">{entries.length ? 'Блоки не найдены' : 'Нет доступных блоков'}</p>}
  </>
}

interface SourceProps {
  modelVersionId: string
  publicId?: string
  entry: AreaEntry
  onChoose: (source?: AreaSource) => void
  close: () => void
}

export function SourceChooser({ modelVersionId, publicId, entry, onChoose, close }: SourceProps) {
  const current = entry.area.source
  const [item, setItem] = useState(current?.publicId ?? '')
  const [version, setVersion] = useState(current?.version ?? '')
  const query = useQuery({
    queryKey: ['content', 'shared-areas', modelVersionId], queryFn: ({ signal }) => listSharedAreas(modelVersionId, signal),
  })
  const matches = (query.data ?? []).filter(source => source.areaType === entry.area.areaType && source.publicId !== publicId)
    .sort((a, b) => BigInt(a.version) > BigInt(b.version) ? -1 : BigInt(a.version) < BigInt(b.version) ? 1 : 0)
  const sources = [...new Set(matches.map(row => row.publicId))]
  const revisions = matches.filter(source => source.publicId === item)
  const selected = revisions.find(source => source.version === version)
  const local = item === 'local'
  const unchanged = current?.publicId === item && current.version === version
  const hasBlocks = entry.area.blocks.length > 0
  return <div className="layout-source">
    {query.isError && <div className="content-alert" role="alert">Не удалось загрузить список областей.
      <button type="button" className="content-action" onClick={() => void query.refetch()}>Повторить</button></div>}
    <label className="content-select-label">Источник
      <select className="content-select" value={item} onChange={event => { setItem(event.currentTarget.value); setVersion('') }}>
        <option value="" disabled>{query.isPending ? 'Загрузка…' : 'Выберите область'}</option>
        {current && <option value="local">Новая локальная область</option>}
        {sources.map(id => <option key={id} value={id}>{matches.find(row => row.publicId === id)?.name} · {id.slice(0, 8)}</option>)}
      </select>
    </label>
    {!local && <label className="content-select-label">Версия области
      <select className="content-select" value={version} disabled={!item} onChange={event => setVersion(event.currentTarget.value)}>
        <option value="" disabled>Выберите версию</option>
        {revisions.map(row => <option key={row.version} value={row.version}>v{row.version} · {row.name}{row.active && ' · опубликована'}</option>)}
      </select>
    </label>}
    {!sources.length && query.isSuccess && <p className="content-empty-label">Общих областей этого типа пока нет.</p>}
    <div className="layout-actions">
      <button type="button" className="content-action" onClick={close}>Отмена</button>
      <button type="button" className="content-action primary" disabled={!local && (!selected || unchanged)}
        onClick={() => onChoose(local ? undefined : { publicId: item, version })}>
        {local ? 'Создать локальную' : hasBlocks ? 'Заменить блоки ссылкой' : 'Применить'}
      </button>
    </div>
  </div>
}
