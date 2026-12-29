import { validCode, validLabel } from '../schema/validate-designer.ts'
import { reorder } from '../schema/designer.ts'
import type { WidgetSummary } from '../widgets/contracts.ts'
import type { PageDefinition, PageSlot, PageSummary } from './contracts.ts'

export const pageCodeLength = 128 - 'ordy_page_'.length
export const slotLimit = 64
export const columns = 12

export function pageInput(page: PageDefinition): PageDefinition {
  const slots = page.slots.map(({ code, label, publicId, version, width }) =>
    ({ code, label: label.trim(), publicId, version, width }))
  return { code: page.code, name: page.name.trim(), slots }
}

export function newSlot(page: PageDefinition, widget: WidgetSummary): PageSlot {
  if (!widget.activeVersion) throw new Error('Сначала опубликуйте виджет.')
  const names = new Set(page.slots.map(slot => slot.code))
  let code = widget.code
  let number = 1
  while (names.has(code)) code = widget.code + '_' + ++number
  const name = widget.activeName ?? widget.name
  const label = number === 1 ? name : name.slice(0, 156).trimEnd() + ' ' + number
  return { code, label, publicId: widget.publicId, version: widget.activeVersion, width: columns }
}

export function moveSlot(page: PageDefinition, from: number, to: number) {
  if (to < 0 || to >= page.slots.length) return page
  return { ...page, slots: reorder(page.slots, from, to) }
}

export function pageIssue(page: PageDefinition, catalog: PageSummary[], owner: string) {
  if (!validLabel(page.name.trim())) return 'Укажите название страницы до 160 символов.'
  if (!validCode(page.code, pageCodeLength)) return 'Начните код API страницы со строчной латинской буквы. Используйте строчные латинские буквы, цифры и подчёркивание.'
  if (catalog.some(item => item.code === page.code && item.publicId !== owner)) return 'Код страницы занят. Укажите другой код API.'
  if (!page.slots.length) return 'Добавьте виджет из каталога.'
  if (page.slots.length > slotLimit) return 'Оставьте не более ' + slotLimit + ' виджетов.'
  const codes = new Set<string>()
  for (const [index, slot] of page.slots.entries()) {
    const prefix = 'Место ' + (index + 1) + '. '
    if (!validLabel(slot.label.trim())) return prefix + 'Укажите название до 160 символов.'
    if (!validCode(slot.code, 128)) return prefix + 'Начните код со строчной латинской буквы. Допускаются строчные латинские буквы, цифры и подчёркивание.'
    if (codes.has(slot.code)) return prefix + 'Код «' + slot.code + '» уже используется на странице. Укажите другой код.'
    if (!slot.publicId || !slot.version) return prefix + 'Выберите опубликованный виджет.'
    if (!Number.isInteger(slot.width) || slot.width < 1 || slot.width > columns) return prefix + 'Выберите ширину от 1 до 12.'
    codes.add(slot.code)
  }
  return ''
}

export function pagePlacements(pages: PageSummary[], widgetId: string) {
  return pages.flatMap(row => {
    const versions = [{ name: row.name, version: row.latestVersion, slots: row.slots }]
    if (row.activeSlots && row.activeVersion && row.activeVersion !== row.latestVersion) {
      versions.push({ name: row.activeName ?? row.name, version: row.activeVersion, slots: row.activeSlots })
    }
    return versions.flatMap(({ name, version, slots }) => slots.filter(slot => slot.publicId === widgetId)
      .map(slot => ({ page: row.publicId, name, version, slot })))
  })
}
