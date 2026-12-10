import { Navigate, Route, Routes } from 'react-router-dom'
import { useSession } from './lib/session'
import Shell from './components/Shell'
import Login from './pages/Login'
import Register from './pages/Register'
import VerifyEmail from './pages/VerifyEmail'
import AcceptInvite from './pages/AcceptInvite'
import Fleet from './pages/Fleet'
import Deliveries from './pages/Deliveries'
import Trucks from './pages/Trucks'
import Team from './pages/Team'

export default function App() {
  const { state, retry } = useSession()

  if (state.status === 'loading') {
    return (
      <div className="grid h-full place-items-center font-display text-xl text-muted" role="status">
        Loading…
      </div>
    )
  }

  if (state.status === 'error') {
    return (
      <div className="grid h-full place-items-center p-6">
        <div className="max-w-sm text-center">
          <p className="font-display text-2xl font-semibold">{state.message}</p>
          <p className="mt-2 text-muted">Check your connection, then try again.</p>
          <button
            onClick={retry}
            className="mt-4 rounded bg-asphalt px-4 py-2 font-semibold text-sheet hover:bg-asphalt-soft"
          >
            Try again
          </button>
        </div>
      </div>
    )
  }

  if (state.status === 'out') {
    return (
      <Routes>
        <Route path="/login" element={<Login />} />
        <Route path="/register" element={<Register />} />
        <Route path="/verify-email" element={<VerifyEmail />} />
        <Route path="/accept-invite" element={<AcceptInvite />} />
        <Route path="*" element={<Navigate to="/login" replace />} />
      </Routes>
    )
  }

  return (
    <Routes>
      <Route path="/verify-email" element={<VerifyEmail />} />
      <Route element={<Shell user={state.user} />}>
        <Route index element={<Navigate to="/fleet" replace />} />
        <Route path="/fleet" element={<Fleet />} />
        <Route path="/deliveries" element={<Deliveries />} />
        <Route path="/trucks" element={<Trucks />} />
        {state.user.role === 'Admin' && <Route path="/team" element={<Team />} />}
        <Route path="/login" element={<Navigate to="/fleet" replace />} />
        <Route path="/register" element={<Navigate to="/fleet" replace />} />
        <Route path="*" element={<Navigate to="/fleet" replace />} />
      </Route>
    </Routes>
  )
}
