import { useState } from 'react'
import { resendVerification } from '../lib/api'

// "Send the confirmation email again" for an address, with its own status message.
export default function ResendVerification({ email }: { email: string }) {
  const [state, setState] = useState<'idle' | 'sending' | 'sent' | 'error'>('idle')
  const [error, setError] = useState<string | null>(null)

  async function send() {
    setState('sending')
    setError(null)
    try {
      await resendVerification(email)
      setState('sent')
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not send the email.')
      setState('error')
    }
  }

  return (
    <div className="space-y-2">
      {state === 'sent' ? (
        <p role="status" className="text-sm text-go">
          If that address has an account waiting for confirmation, a new email is on its way.
        </p>
      ) : (
        <button
          type="button"
          onClick={send}
          disabled={state === 'sending'}
          className="rounded border border-asphalt px-3 py-1.5 text-sm font-semibold hover:bg-concrete disabled:opacity-60"
        >
          {state === 'sending' ? 'Sending…' : 'Send the email again'}
        </button>
      )}
      {error && (
        <p role="alert" className="text-sm text-stop">
          {error}
        </p>
      )}
    </div>
  )
}
