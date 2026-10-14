import type { DeliveryStatus } from '../lib/types'
import { STATUS_LABEL } from '../lib/format'

const STYLE: Record<DeliveryStatus, string> = {
  Pending: 'bg-concrete text-asphalt border-line',
  Assigned: 'bg-white text-asphalt border-asphalt',
  PickedUp: 'bg-paint/30 text-asphalt border-paint',
  InTransit: 'bg-paint text-asphalt border-asphalt',
  Delivered: 'bg-go/15 text-go border-go/50',
  Failed: 'bg-stop/15 text-stop border-stop/50',
  Cancelled: 'bg-concrete text-muted border-line line-through',
}

export default function StatusBadge({ status }: { status: DeliveryStatus }) {
  return (
    <span className={`inline-block whitespace-nowrap rounded border px-2 py-0.5 text-sm font-semibold ${STYLE[status]}`}>
      {STATUS_LABEL[status]}
    </span>
  )
}
