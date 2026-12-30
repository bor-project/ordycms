import { InstanceEditor } from '../instances/InstanceEditor.tsx'
import { useMemo } from 'react'
import { useInRouterContext, useSearchParams } from 'react-router'
import { instanceFocusPath } from '../widgets/runtime.ts'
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

export function ContentEditor(props: ContentEditorProps) {
  const routed = useInRouterContext()
  const { designer } = props.schema
  if (designer?.blueprint) return <InstanceEditor {...props} />
  if (routed && !props.preview && (designer?.site || designer?.page)) return <PageEditor {...props} />
  return <EditorBody {...props} />
}

function PageEditor(props: ContentEditorProps) {
  const [params] = useSearchParams()
  const focus = useMemo(() => instanceFocusPath(props.schema, params.get('page'), params.get('slot')), [props.schema, params])
  return <EditorBody {...props} allowInstanceLinks instanceFocus={focus} />
}

function EditorBody({ layout, onLayoutChange, publicId, preview, ...fields }: ContentEditorProps) {
  if (layout && fields.schema.designer && onLayoutChange) {
    return <LayoutEditor {...fields} key={fields.sessionKey} designer={fields.schema.designer} layout={layout}
      onLayoutChange={onLayoutChange} publicId={publicId} preview={preview} />
  }
  return <ContentFields {...fields} />
}
