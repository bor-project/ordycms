import { lazy, Suspense } from 'react'
import type { FieldDefinition } from '../fields/contracts.ts'

const MediaPicker = lazy(() => import('../../media/MediaPicker.tsx'))

export function MediaInput(props: {
  field: FieldDefinition
  values: string[]
  change: (values: string[]) => void
  disabled?: boolean
}) {
  return <Suspense fallback={<p role="status">Загрузка…</p>}><MediaPicker {...props} /></Suspense>
}
