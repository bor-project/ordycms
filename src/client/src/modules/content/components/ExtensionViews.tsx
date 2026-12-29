import { Component, Suspense } from 'react'
import type { ReactNode } from 'react'
import { usePluginRegistry } from '../../../plugins/use-plugin-registry.ts'
import type { CmsBlockViewProps, CmsPreviewValue, CmsPropertyEditorProps } from '../../../plugins/types.ts'
import type { DraftNode } from '../contracts.ts'

class ExtensionBoundary extends Component<{ children: ReactNode; fallback: ReactNode }> {
  state = { failed: false }

  static getDerivedStateFromError() {
    return { failed: true }
  }

  render() {
    return this.state.failed ? this.props.fallback : this.props.children
  }
}

export function PropertyExtension({ editorKey, fallback, ...props }: CmsPropertyEditorProps & { editorKey?: string | null; fallback: ReactNode }) {
  const { propertyEditors } = usePluginRegistry()
  const entry = propertyEditors.find(editor => editor.key === editorKey && editor.kinds.includes(props.kind))
  const Editor = entry?.Component
  if (!Editor) return fallback
  return (
    <ExtensionBoundary key={editorKey} fallback={fallback}>
      <Suspense fallback={<span role="status">Загрузка поля…</span>}>
        <Editor {...props} />
      </Suspense>
    </ExtensionBoundary>
  )
}

function toPreview(node: DraftNode): CmsPreviewValue {
  if (node.kind === 'array') return node.items.map(toPreview)
  if (node.kind === 'object') return Object.fromEntries(Object.entries(node.properties).map(([code, value]) => [code, toPreview(value)]))
  return node.value
}

type BlockExtensionProps = Omit<CmsBlockViewProps, 'content' | 'settings'> & {
  viewKey?: string | null
  fallback: ReactNode
  content: DraftNode
  settings?: DraftNode
}

export function BlockExtension({ viewKey, fallback, content, settings, ...props }: BlockExtensionProps) {
  const { blockViews } = usePluginRegistry()
  const entry = blockViews.find(view => view.key === viewKey)
  const View = entry?.Component
  if (!View) return fallback
  return (
    <ExtensionBoundary key={viewKey} fallback={fallback}>
      <Suspense fallback={fallback}>
        <View {...props} content={toPreview(content)} settings={settings && toPreview(settings)} />
      </Suspense>
    </ExtensionBoundary>
  )
}
