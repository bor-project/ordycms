import type { FieldControl, FieldType } from '../src/modules/content/builder/contracts.ts'

export function fieldType(kind: string, controls: FieldControl[] = []): FieldType {
  return {
    kind, name: kind, settings: controls.map(control => control.key),
    controls: [
      { key: 'name', label: 'Название поля', tab: 'basic', order: 10, editor: 'text' },
      { key: 'code', label: 'Код поля', tab: 'basic', order: 20, editor: 'text' },
      ...controls,
    ],
  }
}
