import { useEffect, useState, type FormEvent } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { useSession } from '../lib/session'
import { inviteInfo, type InviteInfo } from '../lib/api'
import AuthCard from '../components/AuthCard'

export default function AcceptInvite() {
  const { acceptInvite } = useSession()
  const [params] = useSearchParams()
  const token = params.get('token')
  const [password, setPassword] = useState('')
  const [fullName, setFullName] = useState('')
  const [phone, setPhone] = useState('')
  const [license, setLicense] = useState('')
  const [info, setInfo] = useState<InviteInfo | null>(null)
  const [infoError, setInfoError] = useState<string | null>(null)

  useEffect(() => {
    if (!token) return
    inviteInfo(token).then(
      (i) => {
        setInfo(i)
        setFullName(i.fullName)
        setPhone(i.phone ?? '')
        setLicense(i.licenseNumber ?? '')
      },
      (err) => setInfoError(err instanceof Error ? err.message : 'Could not open the invitation.'),
    )
  }, [token])
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  if (!token) {
    return (
      <AuthCard>
        <h1 className="font-display text-4xl font-bold">Invitation not working</h1>
        <p className="text-stop">This link is missing its code. Open the link from your invitation email again.</p>
        <Link to="/login" className="block text-center text-sm font-semibold underline">
          Go to sign in
        </Link>
      </AuthCard>
    )
  }

  if (infoError) {
    return (
      <AuthCard>
        <h1 className="font-display text-4xl font-bold">Invitation not working</h1>
        <p className="text-stop">{infoError} Ask your administrator to send a new invitation.</p>
        <Link to="/login" className="block text-center text-sm font-semibold underline">
          Go to sign in
        </Link>
      </AuthCard>
    )
  }

  if (!info) {
    return (
      <AuthCard>
        <p className="text-muted">Opening your invitation…</p>
      </AuthCard>
    )
  }

  async function submit(e: FormEvent) {
    e.preventDefault()
    setBusy(true)
    setError(null)
    try {
      await acceptInvite(
        token!,
        password,
        info!.needsProfile ? { fullName: fullName.trim(), phone: phone.trim(), licenseNumber: license.trim() } : undefined,
      )
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not accept the invitation.')
      setBusy(false)
    }
  }

  return (
    <AuthCard>
      <form onSubmit={submit} className="space-y-4">
        <h1 className="font-display text-4xl font-bold">Join {info.companyName}</h1>
        <p className="text-muted">
          Set up your account for <strong>{info.email}</strong>.
        </p>

        {info.needsProfile ? (
          <>
            <label className="block">
              <span className="text-sm font-semibold">Full name</span>
              <input
                autoComplete="name"
                required
                maxLength={100}
                value={fullName}
                onChange={(e) => setFullName(e.target.value)}
                className="mt-1 w-full rounded border border-line bg-white px-3 py-2"
              />
            </label>

            <label className="block">
              <span className="text-sm font-semibold">Phone number</span>
              <input
                type="tel"
                autoComplete="tel"
                required
                maxLength={30}
                value={phone}
                onChange={(e) => setPhone(e.target.value)}
                className="mt-1 w-full rounded border border-line bg-white px-3 py-2"
              />
            </label>

            {info.role === 'Driver' && (
              <label className="block">
                <span className="text-sm font-semibold">Driver&apos;s licence number</span>
                <input
                  required
                  maxLength={40}
                  value={license}
                  onChange={(e) => setLicense(e.target.value)}
                  className="mt-1 w-full rounded border border-line bg-white px-3 py-2"
                />
              </label>
            )}
          </>
        ) : (
          <p className="rounded border border-line bg-concrete px-3 py-2">
            {info.fullName} &middot; {info.role}
          </p>
        )}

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
            className="mt-1 w-full rounded border border-line bg-white px-3 py-2"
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
          {busy ? 'Saving…' : 'Create account and sign in'}
        </button>
      </form>
    </AuthCard>
  )
}
