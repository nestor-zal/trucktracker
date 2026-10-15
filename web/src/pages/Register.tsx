import { useState, type FormEvent } from 'react'
import { Link } from 'react-router-dom'
import { useSession } from '../lib/session'

const input = 'mt-1 w-full rounded border border-line bg-white px-3 py-2'

export default function Register() {
  const { signUp } = useSession()
  const [companyName, setCompanyName] = useState('')
  const [fullName, setFullName] = useState('')
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  async function submit(e: FormEvent) {
    e.preventDefault()
    setBusy(true)
    setError(null)
    try {
      await signUp(companyName.trim(), fullName.trim(), email.trim(), password)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not create the account.')
      setBusy(false)
    }
  }

  return (
    <div className="grid h-full place-items-center overflow-y-auto bg-asphalt p-4">
      <form onSubmit={submit} className="w-full max-w-sm overflow-hidden rounded-lg bg-sheet shadow-xl">
        <div className="h-3 bg-paint" />
        <div className="space-y-4 p-6">
          <h1 className="font-display text-4xl font-bold">Create your account</h1>
          <p className="text-muted">You become the admin of your company. Invite dispatchers and drivers later.</p>

          <label className="block">
            <span className="text-sm font-semibold">Company name</span>
            <input required maxLength={100} value={companyName} onChange={(e) => setCompanyName(e.target.value)} className={input} />
          </label>

          <label className="block">
            <span className="text-sm font-semibold">Your name</span>
            <input autoComplete="name" required maxLength={100} value={fullName} onChange={(e) => setFullName(e.target.value)} className={input} />
          </label>

          <label className="block">
            <span className="text-sm font-semibold">Email</span>
            <input type="email" autoComplete="username" required maxLength={254} value={email} onChange={(e) => setEmail(e.target.value)} className={input} />
          </label>

          <label className="block">
            <span className="text-sm font-semibold">Password</span>
            <input
              type="password"
              autoComplete="new-password"
              required
              minLength={8}
              maxLength={128}
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              className={input}
            />
            <span className="mt-1 block text-sm text-muted">At least 8 characters.</span>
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
            {busy ? 'Creating account…' : 'Create account'}
          </button>

          <p className="text-center text-sm text-muted">
            Already have an account?{' '}
            <Link to="/login" className="font-semibold text-asphalt underline">
              Sign in
            </Link>
          </p>
        </div>
      </form>
    </div>
  )
}
