import { useState, type FormEvent } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { api, apiJson } from '../lib/api'
import { useSession } from '../lib/session'
import { TRUCK_STATUSES, type Assignment, type Member, type Truck, type TruckInput, type TruckStatus } from '../lib/types'
import { TRUCK_STATUS_LABEL } from '../lib/format'
import Dialog from '../components/Dialog'
import ErrorNote from '../components/ErrorNote'
import ConfirmButton from '../components/ConfirmButton'
import { InviteForm } from './Team'

const field = 'mt-1 w-full rounded border border-line bg-white px-3 py-2'

const toNumber = (value: string) => (value.trim() === '' ? null : Number(value))
const show = (value: number | null) => (value == null ? '' : String(value))

function TruckForm({ truck, onDone }: { truck: Truck | null; onDone: () => void }) {
  const queryClient = useQueryClient()
  const [plate, setPlate] = useState(truck?.plateNumber ?? '')
  const [vin, setVin] = useState(truck?.vin ?? '')
  const [capacity, setCapacity] = useState(show(truck?.capacityKg ?? null))
  const [height, setHeight] = useState(show(truck?.heightCm ?? null))
  const [length, setLength] = useState(show(truck?.lengthCm ?? null))
  const [width, setWidth] = useState(show(truck?.widthCm ?? null))
  const [status, setStatus] = useState<TruckStatus>(truck?.status ?? 'Available')
  const [error, setError] = useState<unknown>(null)
  const [busy, setBusy] = useState(false)

  async function submit(e: FormEvent) {
    e.preventDefault()
    setBusy(true)
    setError(null)
    const body: TruckInput = {
      plateNumber: plate.trim(),
      vin: vin.trim() === '' ? null : vin.trim(),
      capacityKg: toNumber(capacity),
      heightCm: toNumber(height),
      lengthCm: toNumber(length),
      widthCm: toNumber(width),
      // the API replaces the whole truck, so the custom fields it already has are sent back unchanged
      customFields: truck?.customFields ?? {},
      status,
    }
    try {
      if (truck) await apiJson('PUT', `/trucks/${truck.id}`, body)
      else await apiJson('POST', '/trucks', body)
      await queryClient.invalidateQueries({ queryKey: ['trucks'] })
      onDone()
    } catch (err) {
      setError(err)
      setBusy(false)
    }
  }

  const number = { type: 'number', min: 1, step: 1, className: field } as const

  return (
    <form onSubmit={submit} className="space-y-3">
      <label className="block">
        <span className="text-sm font-semibold">Plate number</span>
        <input required maxLength={20} value={plate} onChange={(e) => setPlate(e.target.value)} className={field} />
      </label>

      <label className="block">
        <span className="text-sm font-semibold">VIN (optional)</span>
        <input maxLength={17} value={vin} onChange={(e) => setVin(e.target.value)} className={field} />
      </label>

      <div className="grid grid-cols-2 gap-3">
        <label className="block">
          <span className="text-sm font-semibold">Capacity (kg)</span>
          <input {...number} value={capacity} onChange={(e) => setCapacity(e.target.value)} />
        </label>
        <label className="block">
          <span className="text-sm font-semibold">Height (cm)</span>
          <input {...number} value={height} onChange={(e) => setHeight(e.target.value)} />
        </label>
        <label className="block">
          <span className="text-sm font-semibold">Length (cm)</span>
          <input {...number} value={length} onChange={(e) => setLength(e.target.value)} />
        </label>
        <label className="block">
          <span className="text-sm font-semibold">Width (cm)</span>
          <input {...number} value={width} onChange={(e) => setWidth(e.target.value)} />
        </label>
      </div>

      <label className="block">
        <span className="text-sm font-semibold">Status</span>
        <select value={status} onChange={(e) => setStatus(e.target.value as TruckStatus)} className={field}>
          {TRUCK_STATUSES.map((s) => (
            <option key={s} value={s}>
              {TRUCK_STATUS_LABEL[s]}
            </option>
          ))}
        </select>
      </label>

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
          {busy ? 'Saving…' : truck ? 'Save changes' : 'Add truck'}
        </button>
      </div>
    </form>
  )
}

function AssignDriver({ drivers, onAssign }: { drivers: Member[]; onAssign: (membershipId: number) => void }) {
  const [selected, setSelected] = useState('')

  if (drivers.length === 0) return <span className="text-sm text-muted">No free drivers</span>

  return (
    <span className="inline-flex items-center gap-2">
      <select
        aria-label="Driver"
        value={selected}
        onChange={(e) => setSelected(e.target.value)}
        className="rounded border border-line bg-white px-2 py-1 text-sm"
      >
        <option value="">Choose a driver</option>
        {drivers.map((d) => (
          <option key={d.membershipId} value={d.membershipId}>
            {d.fullName || d.email}
            {d.isPending ? ' (invited)' : ''}
          </option>
        ))}
      </select>
      <button
        type="button"
        disabled={!selected}
        onClick={() => onAssign(Number(selected))}
        className="rounded border border-asphalt px-2 py-1 text-sm font-semibold hover:bg-concrete disabled:opacity-40"
      >
        Assign
      </button>
    </span>
  )
}

export default function Trucks() {
  const { state } = useSession()
  const isAdmin = state.status === 'in' && state.user.role === 'Admin'
  const queryClient = useQueryClient()

  const trucks = useQuery({ queryKey: ['trucks'], queryFn: () => api<Truck[]>('/trucks') })
  const assignments = useQuery({ queryKey: ['assignments'], queryFn: () => api<Assignment[]>('/assignments') })
  // only admins can list the team, so only they can pick a driver here
  const members = useQuery({ queryKey: ['users'], queryFn: () => api<Member[]>('/users'), enabled: isAdmin })

  const [editing, setEditing] = useState<Truck | 'new' | null>(null)
  const [inviting, setInviting] = useState(false)
  const [actionError, setActionError] = useState<unknown>(null)

  async function run(action: () => Promise<unknown>, refresh: string[]) {
    setActionError(null)
    try {
      await action()
      await Promise.all(refresh.map((key) => queryClient.invalidateQueries({ queryKey: [key] })))
    } catch (err) {
      setActionError(err)
    }
  }

  const active = assignments.data ?? []
  const busyDrivers = new Set(active.map((a) => a.membershipId))
  const freeDrivers = (members.data ?? []).filter(
    (m) => m.role === 'Driver' && m.isActive && !busyDrivers.has(m.membershipId),
  )

  return (
    <div className="h-full overflow-y-auto p-4 md:p-6">
      <div className="mx-auto max-w-6xl">
        <div className="flex items-center justify-between gap-3">
          <h1 className="font-display text-3xl font-bold">Trucks</h1>
          <div className="flex gap-2">
            {isAdmin && (
              <button
                onClick={() => setInviting(true)}
                className="rounded border border-asphalt px-4 py-2 font-semibold hover:bg-concrete"
              >
                Add driver
              </button>
            )}
            <button
              onClick={() => setEditing('new')}
              className="rounded bg-asphalt px-4 py-2 font-semibold text-sheet hover:bg-asphalt-soft"
            >
              Add truck
            </button>
          </div>
        </div>

        <div className="mt-3 space-y-3">
          <ErrorNote error={actionError} />
          <ErrorNote error={trucks.error} />
        </div>

        {trucks.isPending && <p className="mt-6 text-muted">Loading trucks…</p>}

        {trucks.data && trucks.data.length === 0 && (
          <p className="mt-6 text-muted">No trucks yet. Add your first truck to start assigning drivers.</p>
        )}

        {trucks.data && trucks.data.length > 0 && (
          <div className="mt-4 overflow-x-auto rounded-lg border border-line bg-sheet">
            <table className="w-full min-w-[820px] text-left">
              <thead className="border-b border-line bg-concrete font-display text-lg">
                <tr>
                  <th className="px-4 py-2 font-semibold">Plate</th>
                  <th className="px-4 py-2 font-semibold">Status</th>
                  <th className="px-4 py-2 font-semibold">Capacity</th>
                  <th className="px-4 py-2 font-semibold">Driver</th>
                  <th className="px-4 py-2 font-semibold">
                    <span className="sr-only">Actions</span>
                  </th>
                </tr>
              </thead>
              <tbody>
                {trucks.data.map((t) => {
                  const assignment = active.find((a) => a.truckId === t.id && a.isPrimary)
                  return (
                    <tr key={t.id} className="border-b border-line align-middle last:border-0">
                      <td className="px-4 py-3">
                        <div className="font-display text-xl font-bold tracking-wide">{t.plateNumber}</div>
                        {t.vin && <div className="text-sm text-muted">{t.vin}</div>}
                      </td>
                      <td className="px-4 py-3">{TRUCK_STATUS_LABEL[t.status]}</td>
                      <td className="px-4 py-3 whitespace-nowrap">{t.capacityKg ? `${t.capacityKg.toLocaleString()} kg` : '—'}</td>
                      <td className="px-4 py-3">
                        {assignment ? (
                          <span className="inline-flex items-center gap-2">
                            {assignment.driverName}
                            <ConfirmButton
                              label="Unassign"
                              onConfirm={() =>
                                run(() => apiJson('POST', `/assignments/${assignment.id}/end`), ['assignments'])
                              }
                            />
                          </span>
                        ) : isAdmin ? (
                          <AssignDriver
                            drivers={freeDrivers}
                            onAssign={(membershipId) =>
                              run(
                                () => apiJson('POST', '/assignments', { truckId: t.id, membershipId, isPrimary: true }),
                                ['assignments'],
                              )
                            }
                          />
                        ) : (
                          <span className="text-muted">No driver</span>
                        )}
                      </td>
                      <td className="px-4 py-3 text-right whitespace-nowrap">
                        <button
                          onClick={() => setEditing(t)}
                          className="mr-2 rounded border border-line px-2 py-1 text-sm font-semibold hover:bg-concrete"
                        >
                          Edit
                        </button>
                        {isAdmin && (
                          <ConfirmButton
                            label="Delete"
                            onConfirm={() => run(() => apiJson('DELETE', `/trucks/${t.id}`), ['trucks', 'assignments'])}
                          />
                        )}
                      </td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          </div>
        )}

        {!isAdmin && (
          <p className="mt-3 text-sm text-muted">Only an admin can pick a driver for a truck or delete a truck.</p>
        )}
      </div>

      {inviting && (
        <Dialog title="Add driver" onClose={() => setInviting(false)}>
          <InviteForm
            defaultRole="Driver"
            onDone={() => setInviting(false)}
            trucks={(trucks.data ?? []).filter((t) => !active.some((a) => a.truckId === t.id && a.isPrimary))}
          />
        </Dialog>
      )}

      {editing && (
        <Dialog title={editing === 'new' ? 'Add truck' : 'Edit truck'} onClose={() => setEditing(null)}>
          <TruckForm truck={editing === 'new' ? null : editing} onDone={() => setEditing(null)} />
        </Dialog>
      )}
    </div>
  )
}
