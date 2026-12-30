import type { Blueprint, RegionRule } from './contracts.ts'
import { newRegion } from './model.ts'

export function editableRegions(draft: Blueprint): RegionRule[] {
  if (draft.kind === 'widget') return draft.regions ?? []
  return draft.regions?.length ? draft.regions : [newRegion(draft.kind)]
}

export function isMain(region: RegionRule) {
  return region.code === 'children' && region.max === 0
}

export function initialRegion(draft: Blueprint, focus: string) {
  const regions = editableRegions(draft)
  if (focus) {
    const linked = regions.findIndex(region => {
      const rules = draft.kind !== 'widget' && isMain(region) ? draft.children : region.children
      return rules.some(rule => rule.publicId === focus)
    })
    if (linked >= 0) return linked
  }
  if (draft.kind === 'widget') return !draft.fields.length && regions.length ? 0 : -1
  return regions.findIndex(isMain)
}

export function appendRegion(draft: Blueprint): Blueprint {
  const regions = editableRegions(draft)
  if (draft.kind === 'widget') {
    const list = { name: '', code: '', width: 12, children: [], min: 0, max: 64 }
    return { ...draft, regions: [...regions, list] }
  }
  const used = new Set([...draft.fields, ...regions].map(row => row.code))
  let i = 1
  while (used.has('oblast_' + i)) i++
  const region = { name: 'Область ' + i, code: 'oblast_' + i, width: 12, children: [], min: 0, max: 64 }
  return { ...draft, regions: [...regions, region] }
}

export function updateRegion(draft: Blueprint, index: number, patch: Partial<RegionRule>): Blueprint {
  const regions = editableRegions(draft)
  const current = regions[index]
  if (draft.kind === 'widget' || !isMain(current)) {
    return { ...draft, regions: regions.toSpliced(index, 1, { ...current, ...patch }) }
  }
  const { name = current.name, width = current.width, children = draft.children, min = draft.min, max = draft.max } = patch
  return { ...draft, children, min, max, regions: regions.toSpliced(index, 1, { ...current, name, width }) }
}

export function moveRegion(draft: Blueprint, from: number, to: number): Blueprint {
  const regions = editableRegions(draft)
  if (from === to || !regions[from] || !regions[to]) return draft
  return { ...draft, regions: regions.toSpliced(from, 1).toSpliced(to, 0, regions[from]) }
}

export function removeRegion(draft: Blueprint, index: number): Blueprint {
  const regions = editableRegions(draft)
  if (!regions[index] || (draft.kind !== 'widget' && isMain(regions[index]))) return draft
  return { ...draft, regions: regions.toSpliced(index, 1) }
}
