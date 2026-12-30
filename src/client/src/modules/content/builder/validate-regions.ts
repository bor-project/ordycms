import type { Blueprint } from './contracts.ts'
import type { ObjectDraft } from '../contracts.ts'
import { pagePathIssue } from '../instances/path.ts'
import { regionRows, regionsOf } from './structure.ts'

export function validateRegions(
  definition: Blueprint, node: ObjectDraft, path: string[], add: (path: string[], message: string) => void,
) {
  if (definition.kind === 'widget') return
  const layout = node.properties.skeleton
  const regions = regionsOf(definition)
  const rows = layout?.kind === 'array' ? regionRows(definition, layout) : []
  if (rows.length !== regions.length || new Set(rows.map(row => row.code)).size !== regions.length ||
    rows.some((row, i) => row.width < 1 || row.width > 12 || !Number.isInteger(row.width) ||
      (definition.allowLayout === false && (row.code !== regions[i].code || row.width !== regions[i].width)))) {
    add([...path, 'skeleton'], 'Проверьте порядок и ширину областей.')
  }

  for (const region of regions) {
    const list = node.properties[region.code]
    if (list?.kind !== 'array') continue
    const location = [...path, region.code]
    const counts = new Map<string, number>()
    const pages = definition.kind === 'site' && region.code === 'children'
    const paths = new Set<string>()
    for (const row of list.items) {
      if (row.kind !== 'object') continue
      const selected = region.children.filter(rule => rule.target && Object.hasOwn(row.properties, rule.target.code))
      const code = selected[0]?.target?.code
      if (selected.length !== 1 || !code) {
        add(location, 'Выберите один разрешённый тип.')
        continue
      }
      counts.set(code, (counts.get(code) ?? 0) + 1)
      if (pages) {
        const part = row.properties.path
        const url = part?.kind === 'text' ? String(part.value) : ''
        const problem = pagePathIssue(url)
        if (problem) add(location, problem)
        else if (paths.has(url)) add(location, 'Укажите разные адреса страниц.')
        paths.add(url)
      }
    }
    if (pages && list.items.length && !paths.has('/')) add(location, 'Укажите адрес / для главной страницы.')
    for (const rule of region.children) {
      if (!rule.target) continue
      const count = counts.get(rule.target.code) ?? 0
      if (rule.required && !count) add(location, 'Добавьте «' + rule.target.name + '».')
      if (rule.unique && count > 1) add(location, 'Оставьте один экземпляр «' + rule.target.name + '».')
    }
  }
}
