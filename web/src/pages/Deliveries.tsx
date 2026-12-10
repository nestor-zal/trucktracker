import { useState, type FormEvent } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useSearchParams } from 'react-router-dom'
import { api, apiJson } from '../lib/api'
import { DELIVERY_STATUSES, type Assignment, type Delivery, type DeliveryStatus } from '../lib/types'
import { STATUS_LABEL, formatDate } from '../lib/format'
import StatusBadge from '../components/StatusBadge'
import Dialog from '../components/Dialog'
import ErrorNote from '../components/ErrorNote'
import ConfirmButton from '../components/ConfirmButton'

const field = 'mt-1 w-full rounded border border-line bg-white px-3 py-2'
const FINISHED: DeliveryStatus[] = ['Delivered', 'Failed', 'Cancelled']

// <input type="datetime-local"> works with local time without a zone: "2026-10-16T09:30"
function toLocalInput(iso: string | null) {
  if (!iso) return ''
  const d = new Date(iso)
  const pad = (n: number) => String(n).padStart(2, '0')
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`
}
const fromLocalInput = (value: string) => (value ? new Date(value).toISOString() : null)

// the drivers who can take a delivery: the ones with a truck, because a delivery travels on a truck
function useDriverChoices() {
  const assignments = useQuery({ queryKey: ['assignments'], queryFn: () => api<Assignment[]>('/assignments') })
  return (assignments.data ?? [])
    .filter((a) => a.isPrimary)
    .map((a) => ({
      membershipId: a.membershipId,
      truckId: a.truckId,
      label: `${a.driverName || 'New driver'} · ${a.plateNumber}`,
    }))
}

function DriverSelect({
  value,
  onChange,
  required,
}: {
  value: string
  onChange: (value: string) => void
  required?: boolean
}) {
  const choices = useDriverChoices()
  return (
    <label className="block">
      <span className="text-sm font-semibold">{required ? 'Driver' : 'Driver (optional)'}</span>
      <select required={required} value={value} onChange={(e) => onChange(e.target.value)} className={field}>
        <option value="">{required ? 'Choose a driver' : 'Not yet'}</option>
        {choices.map((c) => (
          <option key={c.membershipId} value={c.membershipId}>
            {c.label}
          </option>
        ))}
      </select>
      {choices.length === 0 && (
        <span className="mt-1 block text-sm text-muted">
          No driver has a truck yet. Add a driver and assign a truck on the Trucks page first.
        </span>
      )}
    </label>
  )
}

async function assignDriver(deliveryId: number, membershipId: string, choices: ReturnType<typeof useDriverChoices>) {
  const choice = choices.find((c) => c.membershipId === Number(membershipId))
  if (!choice) throw new Error('That driver has no truck.')
  await apiJson('POST', `/deliveries/${deliveryId}/assign`, { driverMembershipId: choice.membershipId, truckId: choice.truckId })
}

function DeliveryForm({ delivery, onDone }: { delivery: Delivery | null; onDone: () => void }) {
  const queryClient = useQueryClient()
  const choices = useDriverChoices()
  const [pickup, setPickup] = useState(delivery?.pickupAddress ?? '')
  const [dropoff, setDropoff] = useState(delivery?.dropoffAddress ?? '')
  const [reference, setReference] = useState(delivery?.reference ?? '')
  const [weight, setWeight] = useState(delivery?.weightKg ? String(delivery.weightKg) : '')
  const [pickupAt, setPickupAt] = useState(toLocalInput(delivery?.pickupAt ?? null))
  const [dropoffAt, setDropoffAt] = useState(toLocalInput(delivery?.dropoffAt ?? null))
  const [notes, setNotes] = useState(delivery?.notes ?? '')
  const [driver, setDriver] = useState('')
  const [error, setError] = useState<unknown>(null)
  const [busy, setBusy] = useState(false)

  async function submit(e: FormEvent) {
    e.preventDefault()
    setBusy(true)
    setError(null)
    const body = {
      pickupAddress: pickup.trim(),
      dropoffAddress: dropoff.trim(),
      pickupAt: fromLocalInput(pickupAt),
      dropoffAt: fromLocalInput(dropoffAt),
      reference: reference.trim() || null,
      notes: notes.trim() || null,
      weightKg: weight.trim() ? Number(weight) : null,
    }
    try {
      if (delivery) {
        await apiJson('PUT', `/deliveries/${delivery.id}`, body)
      } else {
        const created = await apiJson<Delivery>('POST', '/deliveries', body)
        // the delivery exists now; if assigning fails the dispatcher can retry from the list
        if (driver) await assignDriver(created.id, driver, choices)
      }
      await queryClient.invalidateQueries({ queryKey: ['deliveries'] })
      onDone()
    } catch (err) {
      setError(err)
      setBusy(false)
      // a created delivery shows in the list even when the assignment step failed
      await queryClient.invalidateQueries({ queryKey: ['deliveries'] })
    }
  }

  return (
    <form onSubmit={submit} className="space-y-3">
      <label className="block">
        <span className="text-sm font-semibold">Pickup address</span>
        <input required maxLength={300} value={pickup} onChange={(e) => setPickup(e.target.value)} className={field} />
      </label>

      <label className="block">
        <span className="text-sm font-semibold">Drop-off address</span>
        <input required maxLength={300} value={dropoff} onChange={(e) => setDropoff(e.target.value)} className={field} />
      </label>

      <div className="grid grid-cols-2 gap-3">
        <label className="block">
          <span className="text-sm font-semibold">Reference (optional)</span>
          <input maxLength={50} value={reference} onChange={(e) => setReference(e.target.value)} className={field} />
        </label>
        <label className="block">
          <span className="text-sm font-semibold">Weight in kg (optional)</span>
          <input type="number" min={1} step={1} value={weight} onChange={(e) => setWeight(e.target.value)} className={field} />
        </label>
        <label className="block">
          <span className="text-sm font-semibold">Pickup time (optional)</span>
          <input type="datetime-local" value={pickupAt} onChange={(e) => setPickupAt(e.target.value)} className={field} />
        </label>
        <label className="block">
          <span className="text-sm font-semibold">Drop-off time (optional)</span>
          <input type="datetime-local" min={pickupAt || undefined} value={dropoffAt} onChange={(e) => setDropoffAt(e.target.value)} className={field} />
        </label>
      </div>

      <label className="block">
        <span className="text-sm font-semibold">Notes (optional)</span>
        <textarea maxLength={1000} rows={2} value={notes} onChange={(e) => setNotes(e.target.value)} className={field} />
      </label>

      {!delivery && <DriverSelect value={driver} onChange={setDriver} />}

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
          {busy ? 'Saving…' : delivery ? 'Save changes' : driver ? 'Create and assign' : 'Create delivery'}
        </button>
      </div>
    </form>
  )
}

function AssignForm({ delivery, onDone }: { delivery: Delivery; onDone: () => void }) {
  const queryClient = useQueryClient()
  const choices = useDriverChoices()
  const [driver, setDriver] = useState(delivery.driverMembershipId ? String(delivery.driverMembershipId) : '')
  const [error, setError] = useState<unknown>(null)
  const [busy, setBusy] = useState(false)

  async function submit(e: FormEvent) {
    e.preventDefault()
    setBusy(true)
    setError(null)
    try {
      await assignDriver(delivery.id, driver, choices)
      await queryClient.invalidateQueries({ queryKey: ['deliveries'] })
      onDone()
    } catch (err) {
      setError(err)
      setBusy(false)
    }
  }

  return (
    <form onSubmit={submit} className="space-y-3">
      <p className="text-muted">
        {delivery.pickupAddress} to {delivery.dropoffAddress}
      </p>
      <DriverSelect required value={driver} onChange={setDriver} />
      <ErrorNote error={error} />
      <div className="flex justify-end gap-2 pt-1">
        <button type="button" onClick={onDone} className="rounded border border-line px-4 py-2 font-semibold hover:bg-concrete">
          Cancel
        </button>
        <button
          type="submit"
          disabled={busy || !driver}
          className="rounded bg-asphalt px-4 py-2 font-semibold text-sheet hover:bg-asphalt-soft disabled:opacity-60"
        >
          {busy ? 'Assigning…' : 'Assign driver'}
        </button>
      </div>
    </form>
  )
}

export default function Deliveries() {
  const [params, setParams] = useSearchParams()
  const raw = params.get('status')
  const status = DELIVERY_STATUSES.find((s) => s === raw) as DeliveryStatus | undefined
  const queryClient = useQueryClient()

  const { data, error, isPending } = useQuery({
    queryKey: ['deliveries', status ?? 'all'],
    queryFn: () => api<Delivery[]>(status ? `/deliveries?status=${status}` : '/deliveries'),
    refetchInterval: 15_000,
  })

  const [editing, setEditing] = useState<Delivery | 'new' | null>(null)
  const [assigning, setAssigning] = useState<Delivery | null>(null)
  const [actionError, setActionError] = useState<unknown>(null)

  async function cancel(d: Delivery) {
    setActionError(null)
    try {
      await apiJson('POST', `/deliveries/${d.id}/status`, { status: 'Cancelled' })
      await queryClient.invalidateQueries({ queryKey: ['deliveries'] })
    } catch (err) {
      setActionError(err)
    }
  }

  function pick(next: DeliveryStatus | undefined) {
    setParams(next ? { status: next } : {})
  }

  const chip = (active: boolean) =>
    `rounded-full border px-3 py-1 text-sm font-semibold ${
      active ? 'border-asphalt bg-asphalt text-sheet' : 'border-line bg-sheet hover:border-asphalt'
    }`

  return (
    <div className="h-full overflow-y-auto p-4 md:p-6">
      <div className="mx-auto max-w-6xl">
        <div className="flex items-center justify-between gap-3">
          <h1 className="font-display text-3xl font-bold">Deliveries</h1>
          <button
            onClick={() => setEditing('new')}
            className="rounded bg-asphalt px-4 py-2 font-semibold text-sheet hover:bg-asphalt-soft"
          >
            New delivery
          </button>
        </div>

        <div className="mt-3 flex flex-wrap gap-2" role="group" aria-label="Filter by status">
          <button className={chip(!status)} aria-pressed={!status} onClick={() => pick(undefined)}>
            All
          </button>
          {DELIVERY_STATUSES.map((s) => (
            <button key={s} className={chip(status === s)} aria-pressed={status === s} onClick={() => pick(s)}>
              {STATUS_LABEL[s]}
            </button>
          ))}
        </div>

        <div className="mt-3 space-y-3">
          <ErrorNote error={actionError} />
          <ErrorNote error={error} />
        </div>

        {isPending && <p className="mt-6 text-muted">Loading deliveries…</p>}

        {data && data.length === 0 && (
          <p className="mt-6 text-muted">
            {status ? `No ${STATUS_LABEL[status].toLowerCase()} deliveries.` : 'No deliveries yet. Create the first one with New delivery.'}
          </p>
        )}

        {data && data.length > 0 && (
          <div className="mt-4 overflow-x-auto rounded-lg border border-line bg-sheet">
            <table className="w-full min-w-[900px] text-left">
              <thead className="border-b border-line bg-concrete font-display text-lg">
                <tr>
                  <th className="px-4 py-2 font-semibold">Reference</th>
                  <th className="px-4 py-2 font-semibold">Status</th>
                  <th className="px-4 py-2 font-semibold">Route</th>
                  <th className="px-4 py-2 font-semibold">Truck</th>
                  <th className="px-4 py-2 font-semibold">Created</th>
                  <th className="px-4 py-2 font-semibold">
                    <span className="sr-only">Actions</span>
                  </th>
                </tr>
              </thead>
              <tbody>
                {data.map((d) => {
                  const finished = FINISHED.includes(d.status)
                  const canAssign = d.status === 'Pending' || d.status === 'Assigned'
                  return (
                    <tr key={d.id} className="border-b border-line last:border-0 align-top">
                      <td className="px-4 py-3 font-semibold">{d.reference ?? `#${d.id}`}</td>
                      <td className="px-4 py-3">
                        <StatusBadge status={d.status} />
                        {d.distanceKm != null && <div className="mt-1 text-sm text-muted">{d.distanceKm} km driven</div>}
                      </td>
                      <td className="px-4 py-3">
                        <div>{d.pickupAddress}</div>
                        <div className="text-muted">to {d.dropoffAddress}</div>
                      </td>
                      <td className="px-4 py-3">
                        {d.plateNumber ? (
                          <>
                            <div className="font-display text-lg font-bold tracking-wide">{d.plateNumber}</div>
                            <div className="text-sm text-muted">{d.driverName ?? 'No driver'}</div>
                          </>
                        ) : (
                          <span className="text-muted">Not assigned</span>
                        )}
                      </td>
                      <td className="px-4 py-3 whitespace-nowrap text-muted">{formatDate(d.createdAt)}</td>
                      <td className="px-4 py-3 text-right whitespace-nowrap">
                        {canAssign && (
                          <button
                            onClick={() => setAssigning(d)}
                            className="mr-2 rounded border border-asphalt px-2 py-1 text-sm font-semibold hover:bg-concrete"
                          >
                            {d.status === 'Assigned' ? 'Reassign' : 'Assign driver'}
                          </button>
                        )}
                        {!finished && (
                          <>
                            <button
                              onClick={() => setEditing(d)}
                              className="mr-2 rounded border border-line px-2 py-1 text-sm font-semibold hover:bg-concrete"
                            >
                              Edit
                            </button>
                            <ConfirmButton label="Cancel" onConfirm={() => cancel(d)} />
                          </>
                        )}
                      </td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          </div>
        )}
      </div>

      {editing && (
        <Dialog title={editing === 'new' ? 'New delivery' : 'Edit delivery'} onClose={() => setEditing(null)}>
          <DeliveryForm delivery={editing === 'new' ? null : editing} onDone={() => setEditing(null)} />
        </Dialog>
      )}

      {assigning && (
        <Dialog title="Assign driver" onClose={() => setAssigning(null)}>
          <AssignForm delivery={assigning} onDone={() => setAssigning(null)} />
        </Dialog>
      )}
    </div>
  )
}
