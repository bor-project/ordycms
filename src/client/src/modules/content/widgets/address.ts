import { typeAddress } from '../components/type-directory.ts'

export const widgetPrefix = 'ordy_widget_'
export const widgetCodeLength = 128 - widgetPrefix.length

export function widgetAddress(values: Record<string, string>) {
  return typeAddress('widget', values)
}
