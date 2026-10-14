import { useQuery } from '@tanstack/react-query'
import { useSearchParams } from 'react-router-dom'
import { api } from '../lib/api'
import { DELIVERY_STATUSES, type Delivery, type DeliveryStatus } from '../lib/types'
import { STATUS_LABEL, formatDate } from '../lib/format'
import StatusBadge from '../components/StatusBadge'

export default function Deliveries() {
  const [params, setParams] = useSearchParams()
  const raw = params.get('status')
  const status = DELIVERY_STATUSES.find((s) => s === raw) as DeliveryStatus | undefined

  const { data, error, isPending } = useQuery({
    queryKey: ['deliveries', status ?? 'all'],
    queryFn: () => api<Delivery[]>(status ? `/deliveries?status=${status}` : '/deliveries'),
    refetchInterval: 15_000,
  })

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
        <h1 className="font-display text-3xl font-bold">Deliveries</h1>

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

        {isPending && <p className="mt-6 text-muted">Loading deliveries…</p>}

        {error && (
          <p role="alert" className="mt-6 rounded border border-stop/40 bg-stop/10 px-3 py-2 text-stop">
            {error.message}
          </p>
        )}

        {data && data.length === 0 && (
          <p className="mt-6 text-muted">
            {status ? `No ${STATUS_LABEL[status].toLowerCase()} deliveries.` : 'No deliveries yet.'}
          </p>
        )}

        {data && data.length > 0 && (
          <div className="mt-4 overflow-x-auto rounded-lg border border-line bg-sheet">
            <table className="w-full min-w-[760px] text-left">
              <thead className="border-b border-line bg-concrete font-display text-lg">
                <tr>
                  <th className="px-4 py-2 font-semibold">Reference</th>
                  <th className="px-4 py-2 font-semibold">Status</th>
                  <th className="px-4 py-2 font-semibold">Route</th>
                  <th className="px-4 py-2 font-semibold">Truck</th>
                  <th className="px-4 py-2 font-semibold">Created</th>
                </tr>
              </thead>
              <tbody>
                {data.map((d) => (
                  <tr key={d.id} className="border-b border-line last:border-0 align-top">
                    <td className="px-4 py-3 font-semibold">{d.reference ?? `#${d.id}`}</td>
                    <td className="px-4 py-3">
                      <StatusBadge status={d.status} />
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
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>
    </div>
  )
}
