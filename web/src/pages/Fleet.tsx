import { useEffect, useMemo, useRef, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import L from 'leaflet'
import { CircleMarker, MapContainer, Marker, Polyline, TileLayer, Tooltip, useMap } from 'react-leaflet'
import { api } from '../lib/api'
import { DELIVERY_STATUSES, type TrailPoint, type TruckLocation } from '../lib/types'
import { minutesSince, timeAgo } from '../lib/format'
import StatusBadge from '../components/StatusBadge'

const STALE_AFTER_MINUTES = 5
const MOVING_KPH = 3

function escapeHtml(s: string) {
  return s.replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]!)
}

function plateIcon(t: TruckLocation, selected: boolean, stale: boolean) {
  const moving = !stale && (t.speedKph ?? 0) > MOVING_KPH
  return L.divIcon({
    className: '',
    iconSize: [0, 0],
    html: `<span class="plate" data-status="${t.deliveryStatus ?? 'None'}" data-moving="${moving}" data-stale="${stale}" data-selected="${selected}">${escapeHtml(t.plateNumber)}</span>`,
  })
}

// Fit the map to the trucks once, when the first positions arrive; after that the dispatcher is in control.
function FitOnce({ trucks }: { trucks: TruckLocation[] }) {
  const map = useMap()
  const done = useRef(false)
  useEffect(() => {
    if (done.current || trucks.length === 0) return
    done.current = true
    map.fitBounds(L.latLngBounds(trucks.map((t) => [t.latitude, t.longitude] as [number, number])), {
      padding: [60, 60],
      maxZoom: 13,
    })
  }, [trucks, map])
  return null
}

function FlyTo({ truck }: { truck: TruckLocation | undefined }) {
  const map = useMap()
  const id = truck?.truckId
  useEffect(() => {
    if (truck) map.flyTo([truck.latitude, truck.longitude], Math.max(map.getZoom(), 12), { duration: 0.6 })
    // only when the selection changes, not on every poll
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [id, map])
  return null
}

// When a truck with a route is selected, zoom out once so the whole route driven so far is visible.
function FitTrail({ trail, deliveryId }: { trail: [number, number][]; deliveryId: number | null | undefined }) {
  const map = useMap()
  const fitted = useRef<number | null>(null)
  useEffect(() => {
    if (deliveryId == null || trail.length < 2 || fitted.current === deliveryId) return
    fitted.current = deliveryId
    map.fitBounds(L.latLngBounds(trail), { padding: [60, 60], maxZoom: 13 })
  }, [trail, deliveryId, map])
  return null
}

// which colours are on the map right now, using the same badges as the delivery list
function Legend({ trucks }: { trucks: TruckLocation[] }) {
  const present = DELIVERY_STATUSES.filter((s) => trucks.some((t) => t.deliveryStatus === s))
  const idle = trucks.some((t) => t.deliveryStatus == null)
  if (present.length === 0 && !idle) return null
  return (
    <div className="absolute bottom-6 left-3 z-[500] flex flex-wrap gap-1.5 rounded-lg bg-sheet/95 p-2 shadow" aria-label="Plate colours">
      {present.map((s) => (
        <StatusBadge key={s} status={s} />
      ))}
      {idle && (
        <span className="inline-block whitespace-nowrap rounded border border-asphalt bg-asphalt px-2 py-0.5 text-sm font-semibold text-sheet">
          No delivery
        </span>
      )}
    </div>
  )
}

export default function Fleet() {
  const { data, error, isPending, dataUpdatedAt } = useQuery({
    queryKey: ['locations'],
    queryFn: () => api<TruckLocation[]>('/locations/latest'),
    refetchInterval: 10_000,
  })
  const [selectedId, setSelectedId] = useState<number | null>(null)
  const [now, setNow] = useState(() => Date.now())

  // keep "x min ago" honest between polls
  useEffect(() => {
    const t = setInterval(() => setNow(Date.now()), 15_000)
    return () => clearInterval(t)
  }, [])
  useEffect(() => setNow(Date.now()), [dataUpdatedAt])

  const trucks = useMemo(() => data ?? [], [data])
  const selected = trucks.find((t) => t.truckId === selectedId)

  // the route the selected truck has driven on its current delivery
  const trailQuery = useQuery({
    queryKey: ['trail', selected?.deliveryId],
    queryFn: () => api<TrailPoint[]>(`/locations/trail?deliveryId=${selected!.deliveryId}`),
    enabled: selected?.deliveryId != null,
    refetchInterval: 10_000,
  })
  const trail = useMemo(
    () => (selected?.deliveryId != null ? (trailQuery.data ?? []).map((p) => [p.latitude, p.longitude] as [number, number]) : []),
    [selected?.deliveryId, trailQuery.data],
  )

  return (
    <div className="flex h-full flex-col md:flex-row">
      <div className="relative min-h-0 flex-1">
        <Legend trucks={trucks} />
        <MapContainer center={[39.5, -98.35]} zoom={4} className="h-full w-full" zoomControl>
          <TileLayer
            attribution='&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors'
            url="https://tile.openstreetmap.org/{z}/{x}/{y}.png"
          />
          <FitOnce trucks={trucks} />
          <FlyTo truck={selected} />
          <FitTrail trail={trail} deliveryId={selected?.deliveryId} />
          {trail.length > 1 && (
            <>
              <Polyline positions={trail} pathOptions={{ color: '#1e2225', weight: 7, opacity: 0.85 }} />
              <Polyline positions={trail} pathOptions={{ color: '#f2b705', weight: 4 }} />
              <CircleMarker center={trail[0]} radius={7} pathOptions={{ color: '#1e2225', fillColor: '#2c7a58', fillOpacity: 1, weight: 2 }}>
                <Tooltip direction="top">Start of route</Tooltip>
              </CircleMarker>
            </>
          )}
          {trucks.map((t) => (
            <Marker
              key={t.truckId}
              position={[t.latitude, t.longitude]}
              icon={plateIcon(t, t.truckId === selectedId, minutesSince(t.recordedAt, now) > STALE_AFTER_MINUTES)}
              zIndexOffset={t.truckId === selectedId ? 1000 : 0}
              eventHandlers={{ click: () => setSelectedId(t.truckId) }}
            />
          ))}
        </MapContainer>
      </div>

      <aside
        className="flex max-h-[45%] w-full shrink-0 flex-col border-t border-line bg-sheet md:max-h-none md:w-80 md:border-l md:border-t-0"
        aria-label="Trucks"
      >
        <div className="flex items-baseline justify-between border-b border-line px-4 py-3">
          <h1 className="font-display text-2xl font-bold">Trucks</h1>
          <span className="text-sm text-muted">{trucks.length} reporting</span>
        </div>

        <div className="min-h-0 flex-1 overflow-y-auto">
          {isPending && <p className="p-4 text-muted">Loading trucks…</p>}

          {error && (
            <p role="alert" className="m-4 rounded border border-stop/40 bg-stop/10 px-3 py-2 text-sm text-stop">
              {error.message}
            </p>
          )}

          {!isPending && !error && trucks.length === 0 && (
            <p className="p-4 text-muted">
              No truck has reported a position yet. Trucks appear here once a driver starts the mobile app.
            </p>
          )}

          <ul>
            {trucks.map((t) => {
              const stale = minutesSince(t.recordedAt, now) > STALE_AFTER_MINUTES
              return (
                <li key={t.truckId} className="border-b border-line">
                  <button
                    onClick={() => setSelectedId(t.truckId)}
                    aria-pressed={t.truckId === selectedId}
                    className={`block w-full px-4 py-3 text-left hover:bg-concrete ${
                      t.truckId === selectedId ? 'bg-paint/25' : ''
                    }`}
                  >
                    <div className="flex items-center justify-between gap-2">
                      <span className="font-display text-xl font-bold tracking-wide">{t.plateNumber}</span>
                      <span className={`text-sm ${stale ? 'font-semibold text-stop' : 'text-muted'}`}>
                        {timeAgo(t.recordedAt, now)}
                      </span>
                    </div>
                    <div className="text-sm">{t.driverName}</div>
                    <div className="mt-1 flex items-center gap-2 text-sm text-muted">
                      {t.deliveryStatus ? (
                        <>
                          <StatusBadge status={t.deliveryStatus} />
                          <span className="truncate">{t.deliveryReference ?? `#${t.deliveryId}`}</span>
                        </>
                      ) : (
                        <span>No active delivery</span>
                      )}
                      {t.speedKph != null && !stale && (
                        <span className="ml-auto whitespace-nowrap">{Math.round(t.speedKph)} km/h</span>
                      )}
                    </div>
                  </button>
                </li>
              )
            })}
          </ul>
        </div>
      </aside>
    </div>
  )
}
