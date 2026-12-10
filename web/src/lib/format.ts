import type { DeliveryStatus } from './types'

// The API sends UTC times; make sure the browser reads them as UTC even without a trailing "Z".
export function parseUtc(value: string): Date {
  return new Date(/([zZ]|[+-]\d\d:?\d\d)$/.test(value) ? value : value + 'Z')
}

export function timeAgo(value: string, now = Date.now()): string {
  const seconds = Math.max(0, Math.round((now - parseUtc(value).getTime()) / 1000))
  if (seconds < 45) return 'just now'
  const minutes = Math.round(seconds / 60)
  if (minutes < 60) return `${minutes} min ago`
  const hours = Math.round(minutes / 60)
  if (hours < 24) return `${hours} h ago`
  return `${Math.round(hours / 24)} d ago`
}

export function minutesSince(value: string, now = Date.now()): number {
  return (now - parseUtc(value).getTime()) / 60000
}

export function formatDate(value: string | null): string {
  if (!value) return '—'
  return parseUtc(value).toLocaleString(undefined, {
    month: 'short',
    day: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
  })
}

export const STATUS_LABEL: Record<DeliveryStatus, string> = {
  Pending: 'Pending',
  Assigned: 'Assigned',
  PickedUp: 'Picked up',
  InTransit: 'In transit',
  Delivered: 'Delivered',
  Failed: 'Failed',
  Cancelled: 'Cancelled',
}

export const TRUCK_STATUS_LABEL: Record<string, string> = {
  Available: 'Available',
  InUse: 'In use',
  Maintenance: 'Maintenance',
  OutOfService: 'Out of service',
}
