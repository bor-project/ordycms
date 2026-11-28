import { useBlocker } from 'react-router'
import { useCallback, useEffect, useRef, useState } from 'react'

export function useSchemaGuard() {
  const dirtyRef = useRef(false)
  const pending = useRef(new Set<string>())
  const [dirty, setDirty] = useState(false)
  const [discardSequence, setDiscardSequence] = useState(0)
  const [busy, setBusy] = useState(false)
  const modal = useRef<HTMLDialogElement>(null)
  const blocker = useBlocker(useCallback(() => dirtyRef.current || pending.current.size > 0, []))
  const onDirty = useCallback((value: boolean) => { dirtyRef.current = value; setDirty(value) }, [])
  const onBusy = useCallback((key: string, value: boolean) => {
    if (value) pending.current.add(key)
    else pending.current.delete(key)
    setBusy(pending.current.size > 0)
  }, [])
  useEffect(() => {
    if (blocker.state === 'blocked' && modal.current && !modal.current.open) modal.current.showModal()
    else if (blocker.state !== 'blocked' && modal.current?.open) modal.current.close()
  }, [blocker.state])
  useEffect(() => {
    if (!dirty && !busy) return
    const prevent = (event: BeforeUnloadEvent) => { event.preventDefault(); event.returnValue = '' }
    window.addEventListener('beforeunload', prevent)
    return () => window.removeEventListener('beforeunload', prevent)
  }, [dirty, busy])
  const dialog = <dialog ref={modal} className="content-confirm" aria-labelledby="schema-confirm-title" onCancel={event => {
    event.preventDefault()
    if (blocker.state === 'blocked') blocker.reset()
  }}>
    <h2 id="schema-confirm-title">{busy ? 'Операция выполняется' : 'Несохранённые изменения'}</h2>
    <div className="content-confirm-actions">
      <button type="button" className="content-action" autoFocus onClick={() => { if (blocker.state === 'blocked') blocker.reset() }}>Продолжить редактирование</button>
      <button type="button" className="content-action danger" disabled={busy} onClick={() => {
        onDirty(false)
        if (blocker.state === 'blocked') { setDiscardSequence(value => value + 1); blocker.proceed() }
      }}>Отменить изменения</button>
    </div>
  </dialog>
  return { onDirty, onBusy, dialog, discardSequence }
}
