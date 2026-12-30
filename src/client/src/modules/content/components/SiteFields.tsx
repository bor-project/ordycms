import { useId, useMemo, useState } from 'react'
import type { ReactNode } from 'react'
import type { DraftIssue, DraftNode, ObjectDraft } from '../contracts.ts'
import { withDraftChanges } from '../draft.ts'
import type { SiteDefinition, SiteNode } from '../site-builder/contracts.ts'
import { siteTree } from '../site-builder/model.ts'

interface SiteFieldsProps {
  site: SiteDefinition
  initialPage?: string
  value: ObjectDraft
  disabled: boolean
  issues: readonly DraftIssue[]
  change: (code: string, value: DraftNode) => void
  renderPage: (page: SiteNode) => ReactNode
}

function SiteInput({ code, value, disabled, issues, change }: Pick<SiteFieldsProps, 'value' | 'disabled' | 'issues' | 'change'> & {
  code: 'site_name' | 'domain'
}) {
  const id = useId()
  const [touched, setTouched] = useState(false)
  const field = value.properties[code]
  if (field?.kind !== 'text') return <p role="alert" className="content-field-error">Не удалось загрузить свойства сайта. Обновите страницу.</p>
  const domain = code === 'domain'
  const text = String(field.value)
  const issue = touched || text ? issues.find(item => item.path === '/' + code) : undefined
  function update(next: string) {
    if (field.kind === 'text' && next !== text) change(code, withDraftChanges(field, { ...field, value: next }))
  }
  return <div data-content-path={'/' + code}>
    <label htmlFor={id} className="content-field-label">{domain ? 'Домен' : 'Название сайта'}
      <span className="content-required" aria-hidden="true"> *</span>
    </label>
    <input id={id} name={code} type="text" className="content-editor-input" value={text} disabled={disabled}
      inputMode={domain ? 'url' : 'text'} autoCapitalize={domain ? 'none' : undefined} autoComplete="off"
      placeholder={domain ? 'example.org' : undefined} spellCheck={domain ? false : undefined}
      aria-required="true" aria-invalid={!!issue} aria-describedby={issue ? id + '-error' : undefined}
      onChange={event => update(domain ? event.target.value.toLowerCase().trim() : event.target.value)}
      onBlur={() => { setTouched(true); update(text.trim()) }} />
    {issue && <p id={id + '-error'} className="content-field-error" role="alert">{issue.message}</p>}
  </div>
}

export function SiteFields({ site, initialPage, value, disabled, issues, change, renderPage }: SiteFieldsProps) {
  const tree = useMemo(() => siteTree(site.nodes), [site.nodes])
  const [selected, setSelected] = useState(initialPage ?? '')
  const current = tree.find(row => row.node.code === selected) ?? tree[0]
  const problemCounts = new Map<string, number>()
  for (const issue of issues) {
    const code = issue.path.split('/', 2)[1]
    if (code) problemCounts.set(code, (problemCounts.get(code) ?? 0) + 1)
  }
  if (!current) return <p role="alert" className="content-field-error">В типе сайта нет страниц. Выберите другой тип.</p>
  const details = { value, disabled, issues, change }
  const domain = value.properties.domain
  const host = domain?.kind === 'text' && !problemCounts.has('domain') ? domain.value : ''
  return <div className="content-site">
    <div className="content-site-details">
      <SiteInput {...details} code="site_name" />
      <SiteInput {...details} code="domain" />
    </div>
    <div className="content-site-pages">
      <nav className="content-site-nav" aria-label="Страницы сайта">
        <h3>Страницы</h3>
        <ol>
          {tree.map(({ node, path, depth }) => {
            const count = problemCounts.get(node.code)
            return <li key={node.code}>
              <button type="button" disabled={disabled} aria-current={current.node.code === node.code ? 'page' : undefined}
                style={{ paddingInlineStart: 10 + Math.min(depth, 5) * 12 }} onClick={() => setSelected(node.code)}>
                <span>{node.label}<code>{path}</code></span>
                {count && <span className="content-site-errors" aria-label={'Ошибок ' + count}>{count}</span>}
              </button>
            </li>
          })}
        </ol>
      </nav>
      <section className="content-site-page" aria-label={current.node.label}
        data-content-path={'/' + current.node.code} tabIndex={-1}>
        <header>
          <h3>{current.node.label} <small>v{current.node.version}</small></h3>
          <code>{host}{current.path}</code>
        </header>
        {renderPage(current.node)}
      </section>
    </div>
  </div>
}
