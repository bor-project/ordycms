import { Link } from 'react-router'
import { usePluginRegistry } from '../../../plugins/index.ts'
import { PluginsIcon } from '../../../ui/icons.tsx'

export default function PluginsPage() {
  const registry = usePluginRegistry()

  return (
    <section aria-label="Подключённые расширения" className="grid gap-4 lg:grid-cols-2">
      {registry.plugins.map(plugin => (
        <article key={plugin.id} className="page-panel p-6">
          <div className="flex items-start justify-between gap-4">
            <span className="grid size-12 place-items-center rounded-xl border border-[var(--color-border)] bg-[#f8faf8] text-[var(--color-accent)]"><PluginsIcon className="size-6" /></span>
            <span className="rounded-full bg-[var(--color-accent-soft)] px-3 py-1 text-xs font-medium text-[var(--color-accent)]">Подключено</span>
          </div>
          <div className="mt-5 flex items-baseline justify-between gap-4"><h2 className="text-base font-semibold">{plugin.name}</h2><span className="text-sm tabular-nums text-[var(--color-muted)]">v{plugin.version}</span></div>
          <div className="mt-5 flex flex-wrap gap-2 border-t border-[var(--color-border)] pt-4">
            {plugin.routes.map(route => (
              !/[:*?]/.test(route.path) && <Link key={route.id} to={route.path} className="rounded-md bg-[#f4f6f4] px-3 py-1.5 text-sm text-[var(--color-text)] transition-colors hover:bg-[var(--color-accent-soft)] hover:text-[var(--color-accent)]">{route.title}</Link>
            ))}
          </div>
        </article>
      ))}
    </section>
  )
}
