import { useEffect, useRef, type ReactNode } from 'react'

// A modal built on the native <dialog> element: Esc closes it, focus stays inside, the page behind is inert.
// Render it only while it should be open; onClose runs when it closes by any route.
export default function Dialog({ title, onClose, children }: { title: string; onClose: () => void; children: ReactNode }) {
  const ref = useRef<HTMLDialogElement>(null)

  useEffect(() => {
    const dialog = ref.current
    if (dialog && !dialog.open) dialog.showModal()
  }, [])

  return (
    <dialog
      ref={ref}
      onClose={onClose}
      onClick={(e) => e.target === ref.current && ref.current?.close()}
      aria-labelledby="dialog-title"
      className="m-auto w-full max-w-md rounded-lg bg-sheet p-0 text-asphalt shadow-xl backdrop:bg-black/50"
    >
      <div className="h-3 rounded-t-lg bg-paint" />
      <div className="space-y-4 p-6">
        <h2 id="dialog-title" className="font-display text-3xl font-bold">
          {title}
        </h2>
        {children}
      </div>
    </dialog>
  )
}
