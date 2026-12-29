interface PublishButtonProps {
  version: string | null
  publishedVersion: string | null
  onChange: (version: string | null) => void
  disabled?: boolean
  dirty?: boolean
  className?: string
}

export function PublishButton({ version, publishedVersion, onChange, disabled, dirty, className = 'content-action' }: PublishButtonProps) {
  const published = version !== null && version === publishedVersion
  return <button type="button" className={className} disabled={!version || !!disabled || !!dirty}
    title={dirty ? 'Сохраните изменения' : undefined}
    onClick={() => onChange(published ? null : version)}>
    {published ? 'Снять с публикации' : 'Опубликовать'}
  </button>
}
