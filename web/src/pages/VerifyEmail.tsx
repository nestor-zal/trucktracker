import { useEffect, useRef, useState, type FormEvent } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { verifyEmail } from '../lib/api'
import AuthCard from '../components/AuthCard'
import ResendVerification from '../components/ResendVerification'

type State = { status: 'checking' } | { status: 'done' } | { status: 'failed'; message: string }

// The page behind the link in the confirmation email. A link works once, so the request is sent once only
// (React runs effects twice in development).
export default function VerifyEmail() {
  const [params] = useSearchParams()
  const token = params.get('token')
  const [state, setState] = useState<State>(
    token ? { status: 'checking' } : { status: 'failed', message: 'This link is missing its code.' },
  )
  const sent = useRef(false)
  const [email, setEmail] = useState('')
  const [askedFor, setAskedFor] = useState<string | null>(null)

  useEffect(() => {
    if (!token || sent.current) return
    sent.current = true
    verifyEmail(token)
      .then(() => setState({ status: 'done' }))
      .catch((err) =>
        setState({ status: 'failed', message: err instanceof Error ? err.message : 'Could not confirm your email.' }),
      )
  }, [token])

  function ask(e: FormEvent) {
    e.preventDefault()
    setAskedFor(email.trim())
  }

  return (
    <AuthCard>
      {state.status === 'checking' && (
        <p role="status" className="font-display text-2xl">
          Confirming your email…
        </p>
      )}

      {state.status === 'done' && (
        <>
          <h1 className="font-display text-4xl font-bold">Email confirmed</h1>
          <p>Your account is ready.</p>
          <Link
            to="/login"
            className="block rounded bg-asphalt py-2.5 text-center font-display text-lg font-semibold tracking-wide text-sheet hover:bg-asphalt-soft"
          >
            Sign in
          </Link>
        </>
      )}

      {state.status === 'failed' && (
        <>
          <h1 className="font-display text-4xl font-bold">Link not working</h1>
          <p role="alert" className="text-stop">
            {state.message}
          </p>
          <p className="text-sm text-muted">Enter your email and we will send a new link.</p>
          {askedFor ? (
            <ResendVerification email={askedFor} />
          ) : (
            <form onSubmit={ask} className="space-y-3">
              <input
                type="email"
                required
                maxLength={254}
                autoComplete="username"
                aria-label="Email"
                value={email}
                onChange={(e) => setEmail(e.target.value)}
                className="w-full rounded border border-line bg-white px-3 py-2"
              />
              <button
                type="submit"
                className="rounded border border-asphalt px-3 py-1.5 text-sm font-semibold hover:bg-concrete"
              >
                Continue
              </button>
            </form>
          )}
          <Link to="/login" className="block text-center text-sm font-semibold underline">
            Go to sign in
          </Link>
        </>
      )}
    </AuthCard>
  )
}
