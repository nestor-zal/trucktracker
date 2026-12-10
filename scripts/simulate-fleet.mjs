#!/usr/bin/env node
// Simulates a small trucking company against a running TruckTracker API:
// creates trucks and drivers, assigns deliveries, then drives the trucks along real highway routes
// and posts their GPS positions so the fleet map moves.
//
//   node scripts/simulate-fleet.mjs                      new demo company, new admin account
//   ADMIN_EMAIL=you@x.com ADMIN_PASSWORD=... node scripts/simulate-fleet.mjs    fill YOUR company instead
//
// Options: --api http://localhost:5203   --drivers 6   --speed 30   --interval 3
//   Trucks follow real roads: each lane's road geometry is fetched once from the free OSRM demo server
//   (--osrm to use another server) and cached in scripts/.route-cache.json. Without internet it falls back to
//   straight lines between the cities.
//   --speed is a time multiplier: 30 means one real second moves a truck as far as 30 seconds of driving.
// Needs Node 18+ and the API running in Development (email verification is skipped there).

const args = Object.fromEntries(
  process.argv.slice(2).reduce((acc, a, i, all) => {
    if (a.startsWith('--')) acc.push([a.slice(2), all[i + 1] && !all[i + 1].startsWith('--') ? all[i + 1] : 'true'])
    return acc
  }, []),
)
const API = (args.api ?? 'http://localhost:5203').replace(/\/$/, '')
const DRIVERS = Math.min(Number(args.drivers ?? 6), 8)
const SPEED = Number(args.speed ?? 30)
const INTERVAL = Number(args.interval ?? 3)
const OSRM = (args.osrm ?? 'https://router.project-osrm.org').replace(/\/$/, '')
const PASSWORD = 'Demo-Pass-12345'
const RUN = Date.now().toString(36)

const sleep = (ms) => new Promise((r) => setTimeout(r, ms))

// ---------- http helpers ----------
async function call(method, path, { token, body, retry429 = true } = {}) {
  const res = await fetch(API + path, {
    method,
    headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}) },
    body: body === undefined ? undefined : JSON.stringify(body),
  })
  if (res.status === 429 && retry429) {
    console.log('  rate limited by the API, waiting 65 seconds…')
    await sleep(65_000)
    return call(method, path, { token, body, retry429: false })
  }
  const text = await res.text()
  const data = text ? JSON.parse(text) : undefined
  if (!res.ok) throw new Error(`${method} ${path} -> ${res.status} ${text.slice(0, 300)}`)
  return data
}

// ---------- routes (waypoints roughly follow the highways) ----------
const CITY = {
  montreal: [45.5017, -73.5673], cornwall: [45.0213, -74.7303], ottawa: [45.4215, -75.6972],
  hawkesbury: [45.6, -74.6], kingston: [44.2312, -76.486], belleville: [44.1628, -77.3832],
  oshawa: [43.8971, -78.8658], toronto: [43.6532, -79.3832], drummondville: [45.8833, -72.4842],
  quebec: [46.8139, -71.208], granby: [45.4, -72.7333], sherbrooke: [45.4042, -71.8929],
  troisrivieres: [46.343, -72.5477], london: [42.9849, -81.2453], hamilton: [43.2557, -79.8711],
}
const R = (...names) => names.map((n) => CITY[n])
const LANES = [
  { from: 'Montreal, QC', to: 'Toronto, ON', via: R('montreal', 'cornwall', 'kingston', 'belleville', 'oshawa', 'toronto') },
  { from: 'Toronto, ON', to: 'Montreal, QC', via: R('toronto', 'oshawa', 'belleville', 'kingston', 'cornwall', 'montreal') },
  { from: 'Montreal, QC', to: 'Quebec City, QC', via: R('montreal', 'drummondville', 'quebec') },
  { from: 'Ottawa, ON', to: 'Montreal, QC', via: R('ottawa', 'hawkesbury', 'montreal') },
  { from: 'Toronto, ON', to: 'Ottawa, ON', via: R('toronto', 'belleville', 'kingston', 'ottawa') },
  { from: 'Montreal, QC', to: 'Sherbrooke, QC', via: R('montreal', 'granby', 'sherbrooke') },
  { from: 'Quebec City, QC', to: 'Montreal, QC', via: R('quebec', 'troisrivieres', 'drummondville', 'montreal') },
  { from: 'Toronto, ON', to: 'London, ON', via: R('toronto', 'hamilton', 'london') },
]
const GOODS = ['Pallets of canned goods', 'Auto parts', 'Furniture', 'Paper rolls', 'Frozen food', 'Building materials', 'Appliances', 'Packaged beverages']
const NAMES = [
  ['Marc Tremblay', 'Montreal'], ['Sophie Gagnon', 'Montreal'], ['Luc Bouchard', 'Quebec'], ['Amira Haddad', 'Toronto'],
  ['Dave Wilson', 'Toronto'], ['Chantal Roy', 'Ottawa'], ['Jorge Ramirez', 'Montreal'], ['Priya Nair', 'Toronto'],
]

// ---------- geometry ----------
const rad = (d) => (d * Math.PI) / 180
function km(a, b) {
  const dLat = rad(b[0] - a[0]), dLon = rad(b[1] - a[1])
  const h = Math.sin(dLat / 2) ** 2 + Math.cos(rad(a[0])) * Math.cos(rad(b[0])) * Math.sin(dLon / 2) ** 2
  return 12742 * Math.asin(Math.sqrt(h))
}
function bearing(a, b) {
  const y = Math.sin(rad(b[1] - a[1])) * Math.cos(rad(b[0]))
  const x = Math.cos(rad(a[0])) * Math.sin(rad(b[0])) - Math.sin(rad(a[0])) * Math.cos(rad(b[0])) * Math.cos(rad(b[1] - a[1]))
  return ((Math.atan2(y, x) * 180) / Math.PI + 360) % 360
}
function pointAt(route, distKm) {
  let left = distKm
  for (let i = 0; i < route.length - 1; i++) {
    const seg = km(route[i], route[i + 1])
    if (left <= seg) {
      const t = seg === 0 ? 0 : left / seg
      return {
        pos: [route[i][0] + (route[i + 1][0] - route[i][0]) * t, route[i][1] + (route[i + 1][1] - route[i][1]) * t],
        heading: bearing(route[i], route[i + 1]),
      }
    }
    left -= seg
  }
  const n = route.length
  return { pos: route[n - 1], heading: bearing(route[n - 2], route[n - 1]) }
}
const routeLength = (route) => route.slice(1).reduce((sum, p, i) => sum + km(route[i], p), 0)

// ---------- real road geometry ----------
import { existsSync, readFileSync, writeFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'

const CACHE_FILE = join(dirname(fileURLToPath(import.meta.url)), '.route-cache.json')
const cache = existsSync(CACHE_FILE) ? JSON.parse(readFileSync(CACHE_FILE, 'utf8')) : {}

// [lat, lon] points along the road from the first to the last city of the lane
async function loadRoute(lane) {
  const from = lane.via[0], to = lane.via[lane.via.length - 1]
  const key = `${from}|${to}`
  if (cache[key]) return cache[key]
  try {
    const url = `${OSRM}/route/v1/driving/${from[1]},${from[0]};${to[1]},${to[0]}?overview=full&geometries=geojson`
    const res = await fetch(url, { signal: AbortSignal.timeout(20_000) })
    const data = await res.json()
    if (data.code !== 'Ok') throw new Error(data.code)
    const route = data.routes[0].geometry.coordinates.map(([lon, lat]) => [lat, lon])
    cache[key] = route
    writeFileSync(CACHE_FILE, JSON.stringify(cache))
    await sleep(1000) // be polite to the free server
    return route
  } catch (err) {
    console.log(`  could not get the road for ${lane.from} -> ${lane.to} (${err.message}); using straight lines`)
    return lane.via
  }
}

// ---------- build the company ----------
console.log(`API: ${API}`)
let admin
if (process.env.ADMIN_EMAIL && process.env.ADMIN_PASSWORD) {
  admin = await call('POST', '/auth/login', { body: { email: process.env.ADMIN_EMAIL, password: process.env.ADMIN_PASSWORD } })
  console.log(`Using your account ${admin.email}`)
} else {
  const email = `demo-${RUN}@demo.invalid`
  await call('POST', '/auth/register', { body: { companyName: `Demo Freight ${RUN}`, fullName: 'Demo Owner', email, password: PASSWORD } })
  admin = await call('POST', '/auth/login', { body: { email, password: PASSWORD } })
  console.log(`Created a demo company. Sign in with  ${email}  /  ${PASSWORD}`)
}
const adminToken = () => admin.token

console.log('Creating trucks…')
const trucks = []
for (let i = 0; i < DRIVERS + 2; i++) {
  const status = i === DRIVERS + 1 ? 'Maintenance' : 'Available'
  trucks.push(
    await call('POST', '/trucks', {
      token: adminToken(),
      body: {
        plateNumber: `${RUN.slice(-3).toUpperCase()}-${String(i + 1).padStart(3, '0')}`,
        capacityKg: [8000, 12000, 18000, 24000][i % 4],
        heightCm: 380, lengthCm: 1200 + (i % 3) * 100, widthCm: 250, customFields: {}, status,
      },
    }),
  )
}

console.log('Adding drivers…')
const drivers = []
for (let i = 0; i < DRIVERS; i++) {
  const [fullName, city] = NAMES[i]
  const invite = await call('POST', '/users', {
    token: adminToken(),
    body: {
      fullName, role: 'Driver', email: `${fullName.toLowerCase().replace(/[^a-z]+/g, '.')}.${RUN}@demo.invalid`,
      phone: `514-555-01${String(10 + i)}`, licenseNumber: `${city[0]}${RUN.slice(-3).toUpperCase()}${1000 + i}`,
    },
  })
  const auth = await call('POST', '/auth/accept-invite', { body: { token: invite.inviteToken, password: PASSWORD } })
  await call('POST', '/assignments', {
    token: adminToken(),
    body: { truckId: trucks[i].id, membershipId: invite.membershipId, isPrimary: true },
  })
  drivers.push({ name: fullName, membershipId: invite.membershipId, auth, truck: trucks[i], lane: LANES[i % LANES.length] })
}

console.log('Creating deliveries…')
for (const [i, d] of drivers.entries()) {
  const delivery = await call('POST', '/deliveries', {
    token: adminToken(),
    body: {
      pickupAddress: d.lane.from, dropoffAddress: d.lane.to, reference: `DEMO-${RUN.slice(-3).toUpperCase()}-${100 + i}`,
      notes: GOODS[i % GOODS.length], weightKg: 2000 + i * 1500,
    },
  })
  await call('POST', `/deliveries/${delivery.id}/assign`, {
    token: adminToken(), body: { driverMembershipId: d.membershipId, truckId: d.truck.id },
  })
  d.delivery = delivery
}
// a few waiting for a dispatcher
for (let i = 0; i < 3; i++) {
  const lane = LANES[(i + 3) % LANES.length]
  await call('POST', '/deliveries', {
    token: adminToken(),
    body: { pickupAddress: lane.from, dropoffAddress: lane.to, reference: `DEMO-${RUN.slice(-3).toUpperCase()}-${200 + i}`, notes: GOODS[(i + 4) % GOODS.length], weightKg: 1000 + i * 800 },
  })
}

// ---------- drive ----------
async function driverCall(d, method, path, body) {
  try {
    return await call(method, path, { token: d.auth.token, body })
  } catch (err) {
    if (!String(err.message).includes('-> 401')) throw err
    d.auth = await call('POST', '/auth/refresh', { body: { refreshToken: d.auth.refreshToken } })
    return call(method, path, { token: d.auth.token, body })
  }
}

console.log('Loading road routes…')
for (const [i, d] of drivers.entries()) {
  d.route = await loadRoute(d.lane)
  d.total = routeLength(d.route)
  d.travelled = d.total * [0.0, 0.35, 0.1, 0.6, 0.2, 0.5, 0.05, 0.4][i] // staggered so the map looks lived in
  d.done = false
  d.status = 'Assigned'
}

console.log(`\nDriving ${drivers.length} trucks (x${SPEED} speed). Open the Fleet page. Ctrl+C to stop.\n`)
let stopping = false
process.on('SIGINT', () => { stopping = true })

while (!stopping && drivers.some((d) => !d.done)) {
  const tickKm = (kph) => (kph * (INTERVAL * SPEED)) / 3600
  await Promise.all(
    drivers.filter((d) => !d.done).map(async (d) => {
      const speed = 82 + Math.random() * 24
      d.travelled = Math.min(d.total, d.travelled + tickKm(speed))
      const { pos, heading } = pointAt(d.route, d.travelled)
      const arrived = d.travelled >= d.total

      if (d.status === 'Assigned') {
        await driverCall(d, 'POST', `/deliveries/${d.delivery.id}/status`, { status: 'PickedUp' })
        d.status = 'PickedUp'
      } else if (d.status === 'PickedUp') {
        await driverCall(d, 'POST', `/deliveries/${d.delivery.id}/status`, { status: 'InTransit' })
        d.status = 'InTransit'
      }

      await driverCall(d, 'POST', '/locations', {
        pings: [{
          latitude: pos[0] + (Math.random() - 0.5) * 0.0004, longitude: pos[1] + (Math.random() - 0.5) * 0.0004,
          recordedAt: new Date().toISOString(), speedKph: arrived ? 0 : Math.round(speed), headingDeg: Math.round(heading), accuracyM: 5 + Math.round(Math.random() * 10),
        }],
      })

      if (arrived) {
        await driverCall(d, 'POST', `/deliveries/${d.delivery.id}/status`, { status: 'Delivered' })
        d.done = true
        console.log(`${d.name} delivered ${d.lane.from} -> ${d.lane.to}`)
      }
    }),
  )
  const line = drivers.map((d) => `${d.name.split(' ')[0]} ${d.done ? 'done' : Math.round((d.travelled / d.total) * 100) + '%'}`).join('  ')
  process.stdout.write(`\r${line}   `)
  await sleep(INTERVAL * 1000)
}
console.log(stopping ? '\nStopped.' : '\nAll deliveries finished.')
