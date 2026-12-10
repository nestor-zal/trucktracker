import type { ReactNode } from 'react'

// The dark page with the white card used by every signed-out screen.
export default function AuthCard({ children }: { children: ReactNode }) {
  return (
    <div className="grid h-full place-items-center overflow-y-auto bg-asphalt p-4">
      <div className="w-full max-w-sm overflow-hidden rounded-lg bg-sheet shadow-xl">
        <div className="h-3 bg-paint" />
        <div className="space-y-4 p-6">{children}</div>
      </div>
    </div>
  )
}
