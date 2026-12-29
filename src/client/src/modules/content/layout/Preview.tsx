import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import type { DraftNode, ModelSchemaDto } from '../contracts.ts'
import type { AreaSource } from '../designer-contracts.ts'
import { getContentRevision, loadContentGraph } from '../api.ts'
import { BlockExtension } from '../components/ExtensionViews.tsx'
import type { AreaDraft, LayoutDraft } from './model.ts'
import { areaDepthLimit, blockTitle, formTabs, layoutFromGraph } from './model.ts'

function Value({ node, schema }: { node: DraftNode; schema: ModelSchemaDto }) {
  if (node.kind === 'array') return <ol>{node.items.map((item, index) => <li key={index}><Value node={item} schema={schema} /></li>)}</ol>
  if (node.kind === 'object') {
    const labels = formTabs(schema, node.typeId).flatMap(tab => tab.groups.flatMap(group => group.fields))
    return <dl>{Object.entries(node.properties).map(([code, value]) => <div key={code}>
      <dt>{labels.find(field => field.code === code)?.label ?? code}</dt>
      <dd><Value node={value} schema={schema} /></dd>
    </div>)}</dl>
  }
  if (node.kind === 'binary') return <>Файл</>
  if (node.kind === 'boolean') return <>{node.value ? 'Да' : 'Нет'}</>
  return <>{node.value || '-'}</>
}

interface LinkedProps {
  source: AreaSource
  schema: ModelSchemaDto
  areaType: string
  depth?: number
  compact?: boolean
}

export function LinkedArea({ source, schema, areaType, depth = 1, compact }: LinkedProps) {
  const { publicId, version } = source
  const shared = useQuery({
    queryKey: ['content', 'pinned', publicId, version, schema.id, areaType], staleTime: Infinity,
    queryFn: async ({ signal }) => {
      const row = await getContentRevision(publicId, version, signal)
      if (row.modelVersionId !== schema.id || row.layout?.sharedType !== areaType) throw new Error('Область не подходит для этой схемы.')
      const values = await loadContentGraph(publicId, row.rootValueId, signal, row.layout)
      return layoutFromGraph(row.layout, values, schema)!
    },
  })
  if (shared.isPending) return <span role="status">Загрузка области…</span>
  if (shared.isError || !shared.data.areas[0]) return <div className="content-alert" role="alert">
    Не удалось показать содержимое области. Ссылка сохранена.
    <button className="content-action" type="button" onClick={() => void shared.refetch()}>Повторить</button>
  </div>
  const link = '/content?' + new URLSearchParams({ item: publicId, version })
  return <div className="layout-pinned">
    {compact && <a href={link} target="_blank" rel="noopener noreferrer" title={publicId}>{shared.data.name} · v{version} ↗</a>}
    <AreaPreview area={shared.data.areas[0]} schema={schema} depth={depth} compact={compact} />
  </div>
}

function AreaPreview({ area, schema, depth = 1, compact }: { area: AreaDraft; schema: ModelSchemaDto; depth?: number; compact?: boolean }) {
  if (depth > areaDepthLimit) return <span role="alert">Слишком много вложенных областей. Откройте источник отдельно.</span>
  if (area.source) return <LinkedArea schema={schema} source={area.source} areaType={area.areaType} depth={depth + 1} compact={compact} />
  const designer = schema.designer!
  const type = designer.areas.find(item => item.code === area.areaType)!
  return <div className="layout-grid" style={{ gridTemplateColumns: `repeat(${type.mode === 'list' ? 1 : type.columns}, minmax(0, 1fr))` }}>
    {area.blocks.map(item => {
      const block = designer.blocks.find(type => type.code === item.block)!
      return <section key={item.occurrenceId} className="layout-preview-block" style={{ gridColumn: 'span ' + item.width, gridRow: 'span ' + item.rows, minHeight: 28 * item.rows }}>
        <BlockExtension viewKey={block.view} mode="preview" label={block.label} content={item.content} settings={item.settings}
          columns={item.width} rows={item.rows}
          fallback={compact ? <strong>{blockTitle(item, block.label)}</strong> :
            <><h4>{block.label}</h4><Value node={item.content} schema={schema} /></>} />
        {item.areas.length > 0 && <div className="layout-grid" style={{ gridTemplateColumns: `repeat(${block.columns ?? 12}, minmax(0, 1fr))` }}>
          {item.areas.map(child => {
            const slot = block.areas.find(slot => slot.code === child.code)!
            return <div key={child.code} style={{ gridColumn: 'span ' + slot.width, gridRow: 'span ' + slot.rows }}>
              <AreaPreview schema={schema} area={child} depth={depth + 1} compact={compact} />
            </div>
          })}
        </div>}
      </section>
    })}
  </div>
}

export function LayoutPreview({ layout, schema, value }: { layout: LayoutDraft; schema: ModelSchemaDto; value: DraftNode }) {
  const fields = formTabs(schema, value.typeId).flatMap(tab => tab.groups.flatMap(group => group.fields))
  const [mobile, setMobile] = useState(false)
  return <>
    <div className="layout-actions layout-preview-size">
      <button className="content-action" type="button" aria-pressed={!mobile} onClick={() => setMobile(false)}>Компьютер</button>
      <button className="content-action" type="button" aria-pressed={mobile} onClick={() => setMobile(true)}>Телефон</button>
    </div>
    <article className="layout-preview" data-mobile={mobile}>
    {layout.sharedType ? <AreaPreview schema={schema} area={layout.areas[0]} /> : fields.map(field => {
      const area = layout.areas.find(item => item.code === field.code)
      const node = value.kind === 'object' && Object.hasOwn(value.properties, field.code) && value.properties[field.code]
      if (area) return <AreaPreview key={field.code} schema={schema} area={area} />
      return node && <section key={field.code}><h3>{field.label}</h3><Value node={node} schema={schema} /></section>
    })}
    </article>
  </>
}
