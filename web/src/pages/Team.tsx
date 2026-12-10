import { useState, type FormEvent } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { api, apiJson } from '../lib/api'
import { useSession } from '../lib/session'
import type { Invite, Member, UserRole } from '../lib/types'
import Dialog from '../components/Dialog'
import ErrorNote from '../components/ErrorNote'
import ConfirmButton from '../components/ConfirmButton'

const field = 'mt-1 w-full rounded border border-line bg-white px-3 py-2'
const ROLES: UserRole[] = ['Driver', 'Dispatcher', 'Admin']

export function InviteForm({
  onDone,
  defaultRole = 'Driver',
  trucks,
}: {
  onDone: () => void
  defaultRole?: UserRole
  // when given, the admin can pick a truck and the new driver is assigned to it straight away
  trucks?: { id: number; plateNumber: string }[]
}) {
  const queryClient = useQueryClient()
  const [fullName, setFullName] = useState('')
  const [email, setEmail] = useState('')
  const [mode, setMode] = useState<'quick' | 'full'>('quick')
  const [phone, setPhone] = useState('')
  const [license, setLicense] = useState('')
  const [role, setRole] = useState<UserRole>(defaultRole)
  const [truckId, setTruckId] = useState('')
  const [assignedPlate, setAssignedPlate] = useState<string | null>(null)
  const [error, setError] = useState<unknown>(null)
  const [busy, setBusy] = useState(false)
  const [invite, setInvite] = useState<Invite | null>(null)
  const [copied, setCopied] = useState(false)

  async function submit(e: FormEvent) {
    e.preventDefault()
    setBusy(true)
    setError(null)
    try {
      const created = await apiJson<Invite>('POST', '/users', {
        fullName: fullName.trim(),
        email: email.trim(),
        role,
        phone: mode === 'full' ? phone.trim() : undefined,
        licenseNumber: mode === 'full' && role === 'Driver' ? license.trim() : undefined,
      })
      setInvite(created)
      await queryClient.invalidateQueries({ queryKey: ['users'] })
      if (truckId && role === 'Driver') {
        try {
          await apiJson('POST', '/assignments', { truckId: Number(truckId), membershipId: created.membershipId, isPrimary: true })
          setAssignedPlate(trucks?.find((t) => t.id === Number(truckId))?.plateNumber ?? null)
          await queryClient.invalidateQueries({ queryKey: ['assignments'] })
        } catch (err) {
          setError(err)
        }
      }
    } catch (err) {
      setError(err)
    }
    setBusy(false)
  }

  if (invite) {
    const link = `${window.location.origin}/accept-invite?token=${encodeURIComponent(invite.inviteToken)}`
    return (
      <div className="space-y-3">
        <p>
          We emailed <strong>{invite.email}</strong> a link to create their password and sign in. The link works for 7 days.
          {assignedPlate && (
            <>
              {' '}
              They are assigned to truck <strong>{assignedPlate}</strong> now and can sign in once they accept.
            </>
          )}
        </p>
        <ErrorNote error={error} />
        <p className="text-sm text-muted">
          If the email doesn&apos;t arrive, copy this link and send it yourself. It is shown only now.
        </p>
        <input readOnly aria-label="Setup link" value={link} onFocus={(e) => e.currentTarget.select()} className={field} />
        <div className="flex justify-end gap-2">
          <button
            type="button"
            onClick={async () => {
              try {
                await navigator.clipboard.writeText(link)
                setCopied(true)
              } catch {
                // the field is selectable, so the link can still be copied by hand
              }
            }}
            className="rounded border border-asphalt px-4 py-2 font-semibold hover:bg-concrete"
          >
            {copied ? 'Copied' : 'Copy link'}
          </button>
          <button type="button" onClick={onDone} className="rounded bg-asphalt px-4 py-2 font-semibold text-sheet">
            Done
          </button>
        </div>
      </div>
    )
  }

  return (
    <form onSubmit={submit} className="space-y-3">
      <fieldset className="space-y-2">
        <legend className="text-sm font-semibold">How should they get set up?</legend>
        {(
          [
            ['quick', 'They fill in their details', 'You enter name, email and role. They add the rest and choose a password.'],
            ['full', 'I fill in their details', 'You enter everything. They only choose a password.'],
          ] as const
        ).map(([value, title, hint]) => (
          <label
            key={value}
            className={`flex cursor-pointer gap-3 rounded border px-3 py-2 ${mode === value ? 'border-asphalt bg-concrete' : 'border-line'}`}
          >
            <input type="radio" name="mode" checked={mode === value} onChange={() => setMode(value)} className="mt-1" />
            <span>
              <span className="block font-semibold">{title}</span>
              <span className="block text-sm text-muted">{hint}</span>
            </span>
          </label>
        ))}
      </fieldset>

      <label className="block">
        <span className="text-sm font-semibold">Full name</span>
        <input required maxLength={100} value={fullName} onChange={(e) => setFullName(e.target.value)} className={field} />
      </label>

      <label className="block">
        <span className="text-sm font-semibold">Email</span>
        <input type="email" required maxLength={254} value={email} onChange={(e) => setEmail(e.target.value)} className={field} />
      </label>

      <label className="block">
        <span className="text-sm font-semibold">Role</span>
        <select value={role} onChange={(e) => setRole(e.target.value as UserRole)} className={field}>
          {ROLES.map((r) => (
            <option key={r} value={r}>
              {r}
            </option>
          ))}
        </select>
        <span className="mt-1 block text-sm text-muted">
          Drivers use the mobile app. Dispatchers manage trucks and deliveries. Only the owner can add admins.
        </span>
      </label>

      {mode === 'full' && (
        <>
          <label className="block">
            <span className="text-sm font-semibold">Phone number</span>
            <input type="tel" required maxLength={30} value={phone} onChange={(e) => setPhone(e.target.value)} className={field} />
          </label>
          {role === 'Driver' && (
            <label className="block">
              <span className="text-sm font-semibold">Driver&apos;s licence number</span>
              <input required maxLength={40} value={license} onChange={(e) => setLicense(e.target.value)} className={field} />
            </label>
          )}
        </>
      )}

      {trucks && role === 'Driver' && (
        <label className="block">
          <span className="text-sm font-semibold">Assign to truck (optional)</span>
          <select value={truckId} onChange={(e) => setTruckId(e.target.value)} className={field}>
            <option value="">Not yet</option>
            {trucks.map((t) => (
              <option key={t.id} value={t.id}>
                {t.plateNumber}
              </option>
            ))}
          </select>
        </label>
      )}

      <ErrorNote error={error} />

      <div className="flex justify-end gap-2 pt-1">
        <button type="button" onClick={onDone} className="rounded border border-line px-4 py-2 font-semibold hover:bg-concrete">
          Cancel
        </button>
        <button
          type="submit"
          disabled={busy}
          className="rounded bg-asphalt px-4 py-2 font-semibold text-sheet hover:bg-asphalt-soft disabled:opacity-60"
        >
          {busy ? 'Sending…' : 'Add and send email'}
        </button>
      </div>
    </form>
  )
}

function StatusLabel({ member }: { member: Member }) {
  if (!member.isActive) return <span className="font-semibold text-stop">Deactivated</span>
  if (member.isPending) return <span className="font-semibold text-muted">Invitation sent</span>
  return <span className="font-semibold text-go">Active</span>
}

export default function Team() {
  const { state } = useSession()
  const me = state.status === 'in' ? state.user : null
  const queryClient = useQueryClient()

  const members = useQuery({ queryKey: ['users'], queryFn: () => api<Member[]>('/users') })
  const [inviting, setInviting] = useState(false)
  const [pendingRole, setPendingRole] = useState<{ member: Member; role: UserRole } | null>(null)
  const [actionError, setActionError] = useState<unknown>(null)

  async function run(action: () => Promise<unknown>) {
    setActionError(null)
    try {
      await action()
      await queryClient.invalidateQueries({ queryKey: ['users'] })
    } catch (err) {
      setActionError(err)
    }
  }

  return (
    <div className="h-full overflow-y-auto p-4 md:p-6">
      <div className="mx-auto max-w-6xl">
        <div className="flex items-center justify-between gap-3">
          <h1 className="font-display text-3xl font-bold">Team</h1>
          <button
            onClick={() => setInviting(true)}
            className="rounded bg-asphalt px-4 py-2 font-semibold text-sheet hover:bg-asphalt-soft"
          >
            Add team member
          </button>
        </div>

        <div className="mt-3 space-y-3">
          <ErrorNote error={actionError} />
          <ErrorNote error={members.error} />
        </div>

        {members.isPending && <p className="mt-6 text-muted">Loading team…</p>}

        {members.data && (
          <div className="mt-4 overflow-x-auto rounded-lg border border-line bg-sheet">
            <table className="w-full min-w-[760px] text-left">
              <thead className="border-b border-line bg-concrete font-display text-lg">
                <tr>
                  <th className="px-4 py-2 font-semibold">Name</th>
                  <th className="px-4 py-2 font-semibold">Role</th>
                  <th className="px-4 py-2 font-semibold">Status</th>
                  <th className="px-4 py-2 font-semibold">
                    <span className="sr-only">Actions</span>
                  </th>
                </tr>
              </thead>
              <tbody>
                {members.data.map((m) => {
                  const isMe = m.userId === me?.userId
                  const locked = m.isOwner || isMe
                  return (
                    <tr key={m.membershipId} className="border-b border-line align-middle last:border-0">
                      <td className="px-4 py-3">
                        <div className="font-semibold">
                          {m.fullName || m.email}
                          {m.isOwner && <span className="ml-2 text-sm font-normal text-muted">Owner</span>}
                          {isMe && <span className="ml-2 text-sm font-normal text-muted">You</span>}
                        </div>
                        <div className="text-sm text-muted">{[m.email, m.phone, m.licenseNumber && `Licence ${m.licenseNumber}`].filter(Boolean).join(' · ')}</div>
                      </td>
                      <td className="px-4 py-3">
                        {locked || !m.isActive ? (
                          m.role
                        ) : (
                          <select
                            aria-label={`Role of ${m.fullName || m.email}`}
                            value={m.role}
                            onChange={(e) => setPendingRole({ member: m, role: e.target.value as UserRole })}
                            className="rounded border border-line bg-white px-2 py-1"
                          >
                            {ROLES.map((r) => (
                              <option key={r} value={r}>
                                {r}
                              </option>
                            ))}
                          </select>
                        )}
                      </td>
                      <td className="px-4 py-3">
                        <StatusLabel member={m} />
                      </td>
                      <td className="px-4 py-3 text-right whitespace-nowrap">
                        {!locked &&
                          (m.isActive ? (
                            <ConfirmButton
                              label="Deactivate"
                              onConfirm={() => run(() => apiJson('DELETE', `/users/${m.membershipId}`))}
                            />
                          ) : (
                            <button
                              onClick={() => run(() => apiJson('POST', `/users/${m.membershipId}/reactivate`))}
                              className="rounded border border-line px-2 py-1 text-sm font-semibold hover:bg-concrete"
                            >
                              Reactivate
                            </button>
                          ))}
                      </td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          </div>
        )}
      </div>

      {pendingRole && (
        <Dialog title="Change role?" onClose={() => setPendingRole(null)}>
          <div className="space-y-4">
            <p>
              Change <strong>{pendingRole.member.fullName || pendingRole.member.email}</strong> from{' '}
              <strong>{pendingRole.member.role}</strong> to <strong>{pendingRole.role}</strong>? What they can see and do
              in TruckTracker changes with the role.
            </p>
            <div className="flex justify-end gap-2">
              <button
                type="button"
                onClick={() => setPendingRole(null)}
                className="rounded border border-line px-4 py-2 font-semibold hover:bg-concrete"
              >
                Keep {pendingRole.member.role}
              </button>
              <button
                type="button"
                onClick={() => {
                  const { member, role } = pendingRole
                  setPendingRole(null)
                  run(() => apiJson('PUT', `/users/${member.membershipId}/role`, { role }))
                }}
                className="rounded bg-asphalt px-4 py-2 font-semibold text-sheet hover:bg-asphalt-soft"
              >
                Change to {pendingRole.role}
              </button>
            </div>
          </div>
        </Dialog>
      )}

      {inviting && (
        <Dialog title="Add team member" onClose={() => setInviting(false)}>
          <InviteForm onDone={() => setInviting(false)} />
        </Dialog>
      )}
    </div>
  )
}
