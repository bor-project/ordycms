import type { PropsWithChildren } from 'react'

export interface IconProps {
  className?: string
}

function Icon({ className, children }: PropsWithChildren<IconProps>) {
  return (
    <svg
      aria-hidden="true"
      className={className}
      fill="none"
      focusable="false"
      stroke="currentColor"
      strokeLinecap="round"
      strokeLinejoin="round"
      strokeWidth="1.7"
      viewBox="0 0 24 24"
    >
      {children}
    </svg>
  )
}

export function HomeIcon(props: IconProps) {
  return <Icon {...props}><path d="m3.5 10 8.5-7 8.5 7v10a1 1 0 0 1-1 1h-15a1 1 0 0 1-1-1Z" /><path d="M9 21v-8h6v8" /></Icon>
}

export function ContentIcon(props: IconProps) {
  return <Icon {...props}><rect x="4" y="3" width="16" height="18" rx="2" /><path d="M8 8h8M8 12h8M8 16h5" /></Icon>
}

export function PluginsIcon(props: IconProps) {
  return <Icon {...props}><path d="M9 3h6v4a3 3 0 1 1 0 6v4h-4a3 3 0 1 0-6 0H2V9h4a3 3 0 1 1 3-6Z" /><path d="M15 17h6v4h-6" /></Icon>
}

export function ModelIcon(props: IconProps) {
  return <Icon {...props}><rect x="8" y="3" width="8" height="6" rx="1" /><rect x="2" y="16" width="8" height="5" rx="1" /><rect x="14" y="16" width="8" height="5" rx="1" /><path d="M12 9v4M6 16v-3h12v3" /></Icon>
}

export function MenuIcon(props: IconProps) {
  return <Icon {...props}><path d="M4 6h16M4 12h16M4 18h16" /></Icon>
}

export function CloseIcon(props: IconProps) {
  return <Icon {...props}><path d="m6 6 12 12M6 18 18 6" /></Icon>
}

export function PanelIcon(props: IconProps) {
  return <Icon {...props}><rect x="3" y="4" width="18" height="16" rx="2" /><path d="M9 4v16m7-11-3 3 3 3" /></Icon>
}

export function ChevronRightIcon(props: IconProps) {
  return <Icon {...props}><path d="m9 5 7 7-7 7" /></Icon>
}

export function LogoMark({ className }: IconProps) {
  return (
    <svg aria-hidden="true" className={className} fill="none" focusable="false" viewBox="0 0 32 32">
      <rect x="2" y="2" width="13" height="13" rx="3.5" fill="currentColor" />
      <rect x="17" y="2" width="13" height="13" rx="3.5" fill="currentColor" opacity=".46" />
      <rect x="2" y="17" width="13" height="13" rx="3.5" fill="currentColor" opacity=".72" />
      <rect x="17" y="17" width="13" height="13" rx="3.5" fill="currentColor" opacity=".22" />
    </svg>
  )
}

export function SearchIcon(props: IconProps) {
  return <Icon {...props}><circle cx="10.5" cy="10.5" r="6.8" /><path d="m16 16 5 5" /></Icon>
}

export function UploadIcon(props: IconProps) {
  return <Icon {...props}>
    <path d="M12 15V3m-5 5 5-5 5 5" />
    <path d="M4 14v4a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2v-4" />
  </Icon>
}

export function FolderIcon(props: IconProps) {
  return <Icon {...props}><path d="M3 19V5a1 1 0 0 1 1-1h5l2 3h9a1 1 0 0 1 1 1v11a1 1 0 0 1-1 1H4a1 1 0 0 1-1-1ZM3 10h18" /></Icon>
}

export function MediaIcon(props: IconProps) {
  return <Icon {...props}><rect x="3" y="3" width="18" height="18" rx="3" /><circle cx="9" cy="9" r="2" /><path d="m3 18 5-5 3 3 5-6 5 6" /></Icon>
}

export function PulseIcon(props: IconProps) {
  return <Icon {...props}><path d="M2 12h5l3-9 4 18 3-9h5" /></Icon>
}
