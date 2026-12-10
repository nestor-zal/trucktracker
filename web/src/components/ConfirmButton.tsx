import { useState } from 'react'

// A button that asks "Sure?" before doing something that is hard to undo.
export default function ConfirmButton({
  label,
  onConfirm,
  disabled,
}: {
  label: string
  onConfirm: () => void
  disabled?: boolean
}) {
  const [asking, setAsking] = useState(false)

  if (!asking) {
    return (
      <button
        type="button"
        disabled={disabled}
        onClick={() => setAsking(true)}
        className="rounded border border-stop/50 px-2 py-1 text-sm font-semibold text-stop hover:bg-stop/10 disabled:opacity-50"
      >
        {label}
      </button>
    )
  }

  return (
    <span className="inline-flex items-center gap-1 text-sm">
      <span className="text-muted">Sure?</span>
      <button
        type="button"
        onClick={() => {
          setAsking(false)
          onConfirm()
        }}
        className="rounded bg-stop px-2 py-1 font-semibold text-white"
      >
        Yes
      </button>
      <button type="button" onClick={() => setAsking(false)} className="rounded border border-line px-2 py-1 font-semibold">
        No
      </button>
    </span>
  )
}
