import { useEffect, useRef } from 'react'

export function TransferProgress({ steps, active }: { steps: readonly string[]; active: number }) {
  const current = useRef<HTMLLIElement>(null)
  useEffect(() => {
    const item = current.current
    item?.closest('dialog')?.querySelector('.task-dialog-body')?.scrollTo?.({ top: 0 })
    item?.focus({ preventScroll: true })
  }, [active])
  return <ol className="transfer-progress" aria-label="Pasos de la transferencia">
    {steps.map((step, index) => <li key={step} ref={index === active ? current : undefined} tabIndex={index === active ? -1 : undefined}
      aria-current={index === active ? 'step' : undefined}>
      <span aria-hidden="true">{index + 1}</span>{step}
    </li>)}
  </ol>
}
