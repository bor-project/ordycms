import type { DragEvent } from 'react'

export function focus(key: string) {
  window.requestAnimationFrame(() => {
    const target = Array.from(document.querySelectorAll<HTMLElement>('[data-schema-focus]')).find(item => item.dataset.schemaFocus === key)
    if (target?.matches('input,select,button,textarea')) target.focus()
    else target?.querySelector<HTMLElement>('input,select,button,textarea')?.focus()
  })
}

export function dragProps(kind: string, key: string, move: (key: string) => void) {
  const format = 'application/x-ordycms-' + kind
  const clear = (event: DragEvent<HTMLElement>) => { delete event.currentTarget.dataset.dropTarget }
  return {
    draggable: true,
    onDragStart(event: DragEvent<HTMLElement>) {
      event.stopPropagation()
      event.dataTransfer.effectAllowed = 'move'
      event.dataTransfer.setData(format, key)
    },
    onDragOver(event: DragEvent<HTMLElement>) {
      if (!event.dataTransfer.types.includes(format)) return
      event.stopPropagation()
      event.preventDefault()
      event.dataTransfer.dropEffect = 'move'
      event.currentTarget.dataset.dropTarget = 'true'
    },
    onDragLeave: clear,
    onDrop(event: DragEvent<HTMLElement>) {
      const source = event.dataTransfer.getData(format)
      if (!source) return
      event.preventDefault()
      event.stopPropagation()
      clear(event)
      if (source !== key) move(source)
    },
  }
}
