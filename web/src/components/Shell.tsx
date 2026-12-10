import { NavLink, Outlet } from 'react-router-dom'
import { useSession, type User } from '../lib/session'

const link = ({ isActive }: { isActive: boolean }) =>
  `px-3 py-1.5 font-display text-lg font-semibold tracking-wide ${
    isActive ? 'border-b-4 border-paint text-sheet' : 'border-b-4 border-transparent text-sheet/70 hover:text-sheet'
  }`

export default function Shell({ user }: { user: User }) {
  const { signOut } = useSession()

  // Drivers send their position from the mobile app; the web console is for the office.
  if (user.role === 'Driver') {
    return (
      <div className="grid h-full place-items-center p-6">
        <div className="max-w-sm text-center">
          <h1 className="font-display text-3xl font-bold">Drivers use the mobile app</h1>
          <p className="mt-2 text-muted">
            Open TruckTracker on your phone to see your deliveries and share your position.
          </p>
          <button
            onClick={signOut}
            className="mt-5 rounded bg-asphalt px-4 py-2 font-semibold text-sheet hover:bg-asphalt-soft"
          >
            Sign out
          </button>
        </div>
      </div>
    )
  }

  return (
    <div className="flex h-full flex-col">
      <header className="flex items-center gap-6 bg-asphalt px-4 pt-2">
        <span className="pb-2 font-display text-2xl font-bold tracking-wide text-paint">TruckTracker</span>
        <nav className="flex gap-1" aria-label="Main">
          <NavLink to="/fleet" className={link}>
            Fleet
          </NavLink>
          <NavLink to="/deliveries" className={link}>
            Deliveries
          </NavLink>
          <NavLink to="/trucks" className={link}>
            Trucks
          </NavLink>
          {user.role === 'Admin' && (
            <NavLink to="/team" className={link}>
              Team
            </NavLink>
          )}
        </nav>
        <div className="ml-auto flex items-center gap-3 pb-2 text-sm text-sheet/80">
          <span className="hidden sm:inline">
            {user.fullName} <span className="text-sheet/50">({user.role})</span>
          </span>
          <button onClick={signOut} className="whitespace-nowrap rounded border border-sheet/30 px-3 py-1 hover:bg-asphalt-soft">
            Sign out
          </button>
        </div>
      </header>
      <main className="min-h-0 flex-1">
        <Outlet />
      </main>
    </div>
  )
}
