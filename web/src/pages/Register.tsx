import { useState, type FormEvent } from 'react'
import { Link } from 'react-router-dom'
import { register, type RegisterResult } from '../lib/api'
import AuthCard from '../components/AuthCard'
import ResendVerification from '../components/ResendVerification'

const input = 'mt-1 w-full rounded border border-line bg-white px-3 py-2'

export default function Register() {
  const [companyName, setCompanyName] = useState('')
  const [fullName, setFullName] = useState('')
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [done, setDone] = useState<RegisterResult | null>(null)

  async function submit(e: FormEvent) {
    e.preventDefault()
    setBusy(true)
    setError(null)
    try {
      setDone(await register(companyName.trim(), fullName.trim(), email.trim(), password))
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not create the account.')
      setBusy(false)
    }
  }

  if (done) {
    return (
      <AuthCard>
        {done.verificationRequired ? (
          <>
            <h1 className="font-display text-4xl font-bold">Check your email</h1>
            <p>
              We sent a confirmation link to <strong>{done.email}</strong>. Open it to finish creating your account.
              The link works for 24 hours.
            </p>
            <p className="text-sm text-muted">Nothing there? Check your spam folder, or send it again.</p>
            <ResendVerification email={done.email} />
          </>
        ) : (
          <>
            <h1 className="font-display text-4xl font-bold">Account created</h1>
            <p>You can sign in now.</p>
          </>
        )}
        <Link to="/login" className="block text-center text-sm font-semibold underline">
          Go to sign in
        </Link>
      </AuthCard>
    )
  }

  return (
    <AuthCard>
      <form onSubmit={submit} className="space-y-4">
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
      </form>
    </AuthCard>
  )
}
