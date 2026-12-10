# TruckTracker

A multi-tenant fleet and delivery tracking application: an **ASP.NET Core (.NET 10)** API with **PostgreSQL**, and a **React** web dashboard with a live fleet map.

This is a personal project I'm building to deepen my C# / .NET work. It is not in production.

## What it does

- **Companies and roles.** Each company has Admin, Dispatcher and Driver users. A user can belong to several companies and switch between them.
- **Trucks and drivers.** Truck records with tenant-scoped CRUD, plus driver-to-truck assignments (one active truck per driver, a primary driver per truck, at most two active drivers per truck).
- **Deliveries.** A status workflow (Pending → Assigned → PickedUp → InTransit → Delivered, plus Failed and Cancelled) with driver assignment.
- **Live fleet map.** Drivers post GPS positions during active deliveries. The dashboard shows the latest position of every truck, status-coloured plates and route trails (Leaflet).
- **Invites and email verification.** Admins invite team members by email (Amazon SES in production, console output in development). New accounts verify their email address.
- **Fleet simulator.** `scripts/simulate-fleet.mjs` creates a demo company and drives trucks along real roads (OSRM routes) so the map moves without real devices.

## Security and design notes

- **Secure by default:** a fallback authorization policy requires a signed-in user on every endpoint unless it is explicitly marked anonymous.
- **Tenant isolation:** the company ID comes from the signed JWT, never from the client. Every query is filtered by it, and integration tests check that one company cannot read or change another's data.
- **Auth:** JWT access tokens (15 minutes) with refresh-token rotation and reuse detection. The web app uses an httpOnly refresh cookie. Mobile clients can use body tokens. Passwords are hashed with BCrypt.
- **Rate limiting:** per-IP limits on the anonymous auth endpoints, plus a per-email limit on login.
- **Location data:** pings are stored only during active deliveries, implausible GPS jumps are filtered, and a background service deletes old pings (`Retention:LocationPingDays`, default 60).
- **Secrets:** nothing sensitive is in the repository. Keys come from user-secrets or environment variables.

## Stack

| Layer | Technology |
|---|---|
| API | ASP.NET Core minimal APIs, .NET 10 |
| Data | EF Core 10, PostgreSQL (Npgsql), migrations |
| Auth | JWT bearer, BCrypt, refresh-token rotation |
| Email | Amazon SES (AWSSDK.SimpleEmailV2) |
| Tests | xUnit, `WebApplicationFactory`, real PostgreSQL test database |
| Web | React 19, TypeScript, Vite, Tailwind CSS 4, React Router, TanStack Query, Leaflet |

## Structure

```
TruckTracker.API      HTTP endpoints, auth, rate limiting, email, background services
TruckTracker.Core     entities (Company, User, Membership, Truck, Delivery, LocationPing, ...)
TruckTracker.Data     AppDbContext and EF Core migrations
TruckTracker.Shared   enums and request/response DTOs
TruckTracker.Tests    integration tests (auth, roles, tenant isolation, locations, email)
TruckTracker.AI       placeholder project for planned AI features (nothing implemented yet)
web/                  React dashboard
scripts/              fleet simulator
```

## Run it locally

Requirements: .NET 10 SDK, PostgreSQL 16, Node 20+.

```bash
# 1. Database
createdb trucktracker

# 2. API settings (kept out of git)
cd TruckTracker.API
dotnet user-secrets init
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Database=trucktracker;Username=<you>;Password="
dotnet user-secrets set "Jwt:Key" "<a random string of at least 32 characters>"
dotnet user-secrets set "Jwt:Issuer" "TruckTracker"
dotnet user-secrets set "Jwt:Audience" "TruckTracker.Users"

# 3. Apply migrations and run (http://localhost:5203)
dotnet ef database update --project ../TruckTracker.Data
dotnet run --launch-profile http

# 4. Web dashboard (http://localhost:5173, proxies /api to the API)
cd ../web
npm install
npm run dev

# 5. Optional: demo data and moving trucks
node scripts/simulate-fleet.mjs
```

In Development, confirmation emails are printed to the API console and new accounts can skip email verification (`Auth:AutoVerifyEmails`). That setting is refused in Production.

## Tests

```bash
dotnet test
```

The tests create and drop a separate `trucktracker_test` database on every run (set `TRUCKTRACKER_TEST_CONNECTION` to use another one; its name must end in `_test`). They use their own signing key and do not read `appsettings.Development.json`.

## Status and roadmap

Working: auth, roles, trucks, drivers, assignments, deliveries, location tracking, fleet map, invites, email verification, simulator.

Planned: mobile app for drivers (React Native), AI features behind an `IAiService` interface, billing, and deployment (API, database and web hosting).
