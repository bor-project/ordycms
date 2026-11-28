import { Link } from 'react-router'

export default function NotFoundPage() {
  return (
    <section className="page-panel grid min-h-80 place-content-center justify-items-center gap-5 p-8 text-center">
      <span aria-hidden="true" className="text-6xl font-semibold tracking-tight text-[#d5ded7]">404</span>
      <p className="text-base font-medium">Страница не найдена</p>
      <Link to="/" className="rounded-lg bg-[var(--color-accent)] px-5 py-2.5 text-sm font-medium text-white">На главную</Link>
    </section>
  )
}
