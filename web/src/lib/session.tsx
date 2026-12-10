import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import * as client from './api'
import type { AuthResponse } from './types'

export type User = Pick<AuthResponse, 'userId' | 'fullName' | 'email' | 'role' | 'companyId'>

type State =
  | { status: 'loading' }
  | { status: 'error'; message: string }
  | { status: 'out' }
  | { status: 'in'; user: User }

interface Session {
  state: State
  signIn: (email: string, password: string) => Promise<void>
  acceptInvite: (token: string, password: string, profile?: client.Profile) => Promise<void>
  signOut: () => Promise<void>
  retry: () => void
}

const Ctx = createContext<Session | null>(null)

function toUser(a: AuthResponse): User {
  return { userId: a.userId, fullName: a.fullName, email: a.email, role: a.role, companyId: a.companyId }
}

export function SessionProvider({ children }: { children: ReactNode }) {
  const [state, setState] = useState<State>({ status: 'loading' })
  const queryClient = useQueryClient()

  const restore = useCallback(() => {
    setState({ status: 'loading' })
    client
      .refreshSession()
      .then((auth) => setState(auth ? { status: 'in', user: toUser(auth) } : { status: 'out' }))
      .catch(() => setState({ status: 'error', message: 'Cannot reach the server.' }))
  }, [])

  useEffect(() => {
    client.setSignedOutHandler(() => {
      queryClient.clear()
      setState({ status: 'out' })
    })
    restore()
  }, [restore, queryClient])

  const signIn = useCallback(async (email: string, password: string) => {
    const auth = await client.login(email, password)
    queryClient.clear()
    setState({ status: 'in', user: toUser(auth) })
  }, [queryClient])

  const acceptInvite = useCallback(
    async (token: string, password: string, profile?: client.Profile) => {
      const auth = await client.acceptInvite(token, password, profile)
      queryClient.clear()
      setState({ status: 'in', user: toUser(auth) })
    },
    [queryClient],
  )

  const signOut = useCallback(async () => {
    await client.logout().catch(() => {})
    queryClient.clear()
    setState({ status: 'out' })
  }, [queryClient])

  const value = useMemo(() => ({ state, signIn, acceptInvite, signOut, retry: restore }), [state, signIn, acceptInvite, signOut, restore])
  return <Ctx.Provider value={value}>{children}</Ctx.Provider>
}

export function useSession(): Session {
  const ctx = useContext(Ctx)
  if (!ctx) throw new Error('useSession must be used inside SessionProvider')
  return ctx
}
