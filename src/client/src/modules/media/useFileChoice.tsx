import { useRef, useState } from 'react'
import { accepts, uploadIssue } from './model.ts'
import type { MediaLimits } from './model.ts'

export function useFileChoice(change: (file: File) => void, limits: MediaLimits = {}) {
  const input = useRef<HTMLInputElement>(null)
  const [issue, setIssue] = useState('')
  function select(files: FileList) {
    const problem = uploadIssue(files, limits)
    setIssue(problem)
    if (!problem) change(files[0])
  }
  const control = <input type="file" ref={input} hidden accept={accepts(limits)}
    onChange={event => {
      const files = event.currentTarget.files
      if (files?.length) select(files)
      event.currentTarget.value = ''
    }} />
  const error = issue && <p role="alert" className="media-file-issue">{issue}</p>
  return { control, error, select, clear: () => setIssue(''), open: () => input.current?.click() }
}
