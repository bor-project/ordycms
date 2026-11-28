import { Link } from 'react-router'
import { usePluginRegistry } from '../../../plugins/index.ts'
import { ContentIcon, PluginsIcon } from '../../../ui/icons.tsx'

export default function OverviewPage() {
  const registry = usePluginRegistry()

  return (
    <section aria-label="Обзор" className="space-y-8">
      <div className="grid gap-4 sm:grid-cols-2">
        <div className="page-panel flex items-center gap-5 p-6">
          <span className="grid size-12 place-items-center rounded-xl bg-[var(--color-accent-soft)] text-[var(--color-accent)]"><PluginsIcon className="size-6" /></span>
          <div><div className="text-sm text-[var(--color-muted)]">Расширения</div><div className="mt-1 text-3xl font-semibold tracking-tight">{registry.plugins.length}</div></div>
        </div>
        <div className="page-panel flex items-center gap-5 p-6">
          <span className="grid size-12 place-items-center rounded-xl bg-[#f1f3f6] text-[#647184]"><ContentIcon className="size-6" /></span>
          <div><div className="text-sm text-[var(--color-muted)]">Разделы</div><div className="mt-1 text-3xl font-semibold tracking-tight">{registry.navigation.length}</div></div>
        </div>
      </div>
      <div>
        <h2 className="page-heading mb-4">Рабочее пространство</h2>
        <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
          {registry.navigation.map(item => {
            const Icon = item.icon ?? PluginsIcon
            return (
              <Link key={item.id} to={item.path} className="module-card group flex min-h-36 flex-col items-start justify-between gap-6 p-6">
                <Icon className="size-6 text-[var(--color-accent)]" />
                <span className="flex w-full items-center justify-between gap-4 font-medium"><span>{item.label}</span><span aria-hidden="true" className="text-[var(--color-muted)] transition-transform group-hover:translate-x-1">↗</span></span>
              </Link>
            )
          })}
        </div>
      </div>
    </section>
  )
}
