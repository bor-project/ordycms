import { Link } from 'react-router'
import { AppShell } from '../app/layout/AppShell.tsx'

export function PageRouteError() {
  return (
    <section role="alert" className="page-panel grid min-h-80 place-content-center justify-items-center gap-5 p-8 text-center">
      <p className="text-base font-medium">Не удалось открыть страницу</p>
      <div className="flex flex-wrap justify-center gap-3">
        <button type="button" onClick={() => window.location.reload()} className="rounded-lg bg-[var(--color-accent)] px-5 py-2.5 text-sm font-medium text-white">Повторить</button>
        <Link to="/" className="rounded-lg border border-[var(--color-border)] px-5 py-2.5 text-sm font-medium">На главную</Link>
      </div>
    </section>
  )
}

export function InitialLoadingShell() {
  return <AppShell initialLoading />
}
