import type { LayoutDraft } from '../layout/model.ts'
import { LayoutEditor } from '../layout/LayoutEditor.tsx'
import { ContentFields } from './ContentFields.tsx'
import type { ContentFieldsProps } from './ContentFields.tsx'
import '../layout/layout.css'

export interface ContentEditorProps extends ContentFieldsProps {
  layout?: LayoutDraft | null
  onLayoutChange?: (next: LayoutDraft) => void
  publicId?: string
  preview?: boolean
}

export function ContentEditor({ layout, onLayoutChange, publicId, preview, ...fields }: ContentEditorProps) {
  if (layout && fields.schema.designer && onLayoutChange) {
    return <LayoutEditor {...fields} key={fields.sessionKey} designer={fields.schema.designer} layout={layout}
      onLayoutChange={onLayoutChange} publicId={publicId} preview={preview} />
  }
  return <ContentFields {...fields} />
}
