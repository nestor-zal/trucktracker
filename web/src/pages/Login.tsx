import { useState, type FormEvent } from 'react'
import { useSession } from '../lib/session'

export default function Login() {
  const { signIn } = useSession()
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  async function submit(e: FormEvent) {
    e.preventDefault()
    setBusy(true)
    setError(null)
    try {
      await signIn(email.trim(), password)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not sign in.')
      setBusy(false)
    }
  }

  return (
    <div className="grid h-full place-items-center bg-asphalt p-4">
      <form onSubmit={submit} className="w-full max-w-sm overflow-hidden rounded-lg bg-sheet shadow-xl">
        <div className="h-3 bg-paint" />
        <div className="space-y-4 p-6">
          <h1 className="font-display text-4xl font-bold">TruckTracker</h1>
          <p className="text-muted">Sign in to see your fleet.</p>

          <label className="block">
            <span className="text-sm font-semibold">Email</span>
            <input
              type="email"
              autoComplete="username"
              required
              maxLength={254}
              value={email}
              onChange={(e) => setEmail(e.target.value)}
              className="mt-1 w-full rounded border border-line bg-white px-3 py-2"
            />
          </label>

          <label className="block">
            <span className="text-sm font-semibold">Password</span>
            <input
              type="password"
              autoComplete="current-password"
              required
              maxLength={128}
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              className="mt-1 w-full rounded border border-line bg-white px-3 py-2"
            />
          </label>

          {error && (
            <p role="alert" className="rounded border border-stop/40 bg-stop/10 px-3 py-2 text-sm text-stop">
              {error}
            </p>
          )}

          <button
            type="submit"
            disabled={busy}
            className="w-full rounded bg-asphalt py-2.5 font-display text-lg font-semibold tracking-wide text-sheet hover:bg-asphalt-soft disabled:opacity-60"
          >
            {busy ? 'Signing in…' : 'Sign in'}
          </button>
        </div>
      </form>
    </div>
  )
}
