import { Link, useLocation } from 'react-router'
import { usePluginRegistry } from '../../../plugins/index.ts'

export default function PluginsPage() {
  const registry = usePluginRegistry()
  const { pathname } = useLocation()
  return (
    <section aria-label="Подключённые расширения" className="grid gap-4 lg:grid-cols-2">
      {registry.plugins.map(plugin => {
        const links = registry.navigation.filter(item => item.pluginId === plugin.id && item.path !== pathname)
        return (
          <article key={plugin.id} className="page-panel p-6">
            <div className="flex items-baseline justify-between gap-4">
              <h2 className="text-base font-semibold">{plugin.name}</h2>
              <span className="text-sm tabular-nums text-[var(--color-muted)]">v{plugin.version}</span>
            </div>
            {!!links.length && <div className="mt-5 flex flex-wrap gap-2 border-t border-[var(--color-border)] pt-4">
              {links.map(item => (
                <Link key={item.id} to={item.path}
                  className="rounded-md bg-[#f4f6f4] px-3 py-1.5 text-sm transition-colors hover:bg-[var(--color-accent-soft)] hover:text-[var(--color-accent)]">
                  {item.label}
                </Link>
              ))}
            </div>}
          </article>
        )
      })}
    </section>
  )
}
