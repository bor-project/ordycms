import { Link } from 'react-router'
import { usePluginRegistry } from '../../../plugins/index.ts'
import { ChevronRightIcon, PluginsIcon } from '../../../ui/icons.tsx'

export default function OverviewPage() {
  const registry = usePluginRegistry()

  return (
    <section className="space-y-5">
      <h1 className="page-heading">Рабочее пространство</h1>
      <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-3">
        {registry.navigation.map(item => {
          const Icon = item.icon ?? PluginsIcon
          return (
            <Link key={item.id} to={item.path} className="module-card flex items-center gap-4 p-5">
              <Icon className="size-5 shrink-0 text-[var(--color-accent)]" />
              <span className="grow font-medium">{item.label}</span>
              <ChevronRightIcon className="size-4 shrink-0 text-[var(--color-muted)]" />
            </Link>
          )
        })}
      </div>
    </section>
  )
}
