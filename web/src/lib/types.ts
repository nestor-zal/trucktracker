export type UserRole = 'Admin' | 'Dispatcher' | 'Driver'

export type DeliveryStatus =
  | 'Pending'
  | 'Assigned'
  | 'PickedUp'
  | 'InTransit'
  | 'Delivered'
  | 'Failed'
  | 'Cancelled'

export const DELIVERY_STATUSES: DeliveryStatus[] = [
  'Pending',
  'Assigned',
  'PickedUp',
  'InTransit',
  'Delivered',
  'Failed',
  'Cancelled',
]

export interface AuthResponse {
  token: string
  expiresAt: string
  userId: number
  fullName: string
  email: string
  role: UserRole
  companyId: number
}

export interface TruckLocation {
  truckId: number
  plateNumber: string
  latitude: number
  longitude: number
  speedKph: number | null
  headingDeg: number | null
  accuracyM: number | null
  recordedAt: string
  driverMembershipId: number
  driverName: string
  deliveryId: number | null
  deliveryReference: string | null
  deliveryStatus: DeliveryStatus | null
}

export interface Delivery {
  id: number
  reference: string | null
  pickupAddress: string
  dropoffAddress: string
  pickupAt: string | null
  dropoffAt: string | null
  notes: string | null
  weightKg: number | null
  status: DeliveryStatus
  truckId: number | null
  plateNumber: string | null
  driverMembershipId: number | null
  driverName: string | null
  createdAt: string
  pickedUpAt: string | null
  deliveredAt: string | null
}
