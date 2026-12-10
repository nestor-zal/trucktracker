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

export interface TrailPoint {
  latitude: number
  longitude: number
  speedKph: number | null
  headingDeg: number | null
  recordedAt: string
  deliveryId: number | null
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
  distanceKm: number | null
  arrivalLatitude: number | null
  arrivalLongitude: number | null
}

export type TruckStatus = 'Available' | 'InUse' | 'Maintenance' | 'OutOfService'

export const TRUCK_STATUSES: TruckStatus[] = ['Available', 'InUse', 'Maintenance', 'OutOfService']

export interface Truck {
  id: number
  plateNumber: string
  vin: string | null
  capacityKg: number | null
  heightCm: number | null
  lengthCm: number | null
  widthCm: number | null
  customFields: Record<string, string>
  status: TruckStatus
}

export type TruckInput = Omit<Truck, 'id'>

export interface Assignment {
  id: number
  truckId: number
  plateNumber: string
  membershipId: number
  driverName: string
  isPrimary: boolean
  startedAt: string
  endedAt: string | null
}

export interface Member {
  membershipId: number
  userId: number
  fullName: string
  email: string
  role: UserRole
  isOwner: boolean
  isPending: boolean
  isActive: boolean
  phone: string | null
  licenseNumber: string | null
}

export interface Invite {
  membershipId: number
  userId: number
  email: string
  role: UserRole
  inviteToken: string
  expiresAt: string
}
