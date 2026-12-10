export default function ErrorNote({ error }: { error: unknown }) {
  if (!error) return null
  return (
    <p role="alert" className="rounded border border-stop/40 bg-stop/10 px-3 py-2 text-sm text-stop">
      {error instanceof Error ? error.message : 'Something went wrong.'}
    </p>
  )
}
