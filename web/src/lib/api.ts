import type { AuthResponse } from './types'

const BASE = '/api'
const COOKIE_MODE = { 'X-Auth-Mode': 'cookie' }

// The access token lives only in memory. The long-lived refresh token is an httpOnly
// cookie the page's JavaScript can never read.
let accessToken: string | null = null
let onSignedOut: () => void = () => {}

export function setAccessToken(token: string | null) {
  accessToken = token
}

export function setSignedOutHandler(handler: () => void) {
  onSignedOut = handler
}

export class ApiError extends Error {
  status: number
  constructor(status: number, message: string) {
    super(message)
    this.status = status
  }
}

async function errorMessage(res: Response): Promise<string> {
  try {
    const body = await res.json()
    if (typeof body?.error === 'string') return body.error
    if (typeof body?.title === 'string') return body.title
  } catch {
    // no JSON body
  }
  return `Request failed (${res.status})`
}

// One refresh at a time. Inside this tab a shared promise covers React StrictMode and
// parallel queries; across tabs a Web Lock does the same, because the refresh token rotates
// and two tabs refreshing at once would look like a stolen token.
let inFlight: Promise<AuthResponse | null> | null = null

async function callRefresh(): Promise<AuthResponse | null> {
  const res = await fetch(`${BASE}/auth/refresh`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', ...COOKIE_MODE },
    body: '{}',
    credentials: 'same-origin',
  })
  if (res.status === 400 || res.status === 401) return null // no cookie, or no longer valid
  if (!res.ok) throw new ApiError(res.status, await errorMessage(res))
  return (await res.json()) as AuthResponse
}

export function refreshSession(): Promise<AuthResponse | null> {
  if (!inFlight) {
    const run = () => callRefresh()
    const locked = 'locks' in navigator ? navigator.locks.request('tt-refresh', run) : run()
    inFlight = locked
      .then((auth) => {
        setAccessToken(auth?.token ?? null)
        return auth
      })
      .finally(() => {
        inFlight = null
      })
  }
  return inFlight
}

export async function login(email: string, password: string): Promise<AuthResponse> {
  const res = await fetch(`${BASE}/auth/login`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', ...COOKIE_MODE },
    body: JSON.stringify({ email, password }),
    credentials: 'same-origin',
  })
  if (res.status === 401) throw new ApiError(401, 'Wrong email or password.')
  if (res.status === 429) throw new ApiError(429, 'Too many attempts. Wait a few minutes and try again.')
  if (!res.ok) throw new ApiError(res.status, await errorMessage(res))
  const auth = (await res.json()) as AuthResponse
  setAccessToken(auth.token)
  return auth
}

export async function logout(): Promise<void> {
  try {
    await fetch(`${BASE}/auth/logout`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', ...COOKIE_MODE },
      body: '{}',
      credentials: 'same-origin',
    })
  } finally {
    setAccessToken(null)
  }
}

async function send(path: string, init?: RequestInit): Promise<Response> {
  const headers = new Headers(init?.headers)
  if (accessToken) headers.set('Authorization', `Bearer ${accessToken}`)
  return fetch(`${BASE}${path}`, { ...init, headers, credentials: 'same-origin' })
}

export async function api<T>(path: string, init?: RequestInit): Promise<T> {
  let res = await send(path, init)

  if (res.status === 401) {
    // access token expired: renew once and retry
    const renewed = await refreshSession()
    if (!renewed) {
      onSignedOut()
      throw new ApiError(401, 'Your session ended. Sign in again.')
    }
    res = await send(path, init)
  }

  if (!res.ok) throw new ApiError(res.status, await errorMessage(res))
  return (await res.json()) as T
}
