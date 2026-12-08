# ServiceCentre API

[![CI](https://github.com/farismlna/service-centre-api/actions/workflows/ci.yml/badge.svg)](https://github.com/farismlna/service-centre-api/actions/workflows/ci.yml)

A REST API for a laptop and phone repair shop: the front desk takes devices in, technicians work
through service tickets and use spare parts from stock, the cashier records payment, and the owner
reads monthly reports. Built with **ASP.NET Core 10, EF Core and SQL Server** in a lightweight
Clean Architecture. All demo data is fictional.

## Live demo

**Swagger UI:** <https://frismlna.runasp.net/swagger>

Call `POST /api/auth/login` with one of the accounts below, press **Authorize** and paste the
`accessToken`. It lasts 15 minutes; send the `refreshToken` to `POST /api/auth/refresh` for a new
pair. Login and refresh together allow 5 requests a minute from one IP address; after that the API
answers `429 Too Many Requests` until the minute is over.

| Username | Role | Password |
|---|---|---|
| `kasir1` | Cashier | `DemoService2026!` |
| `teknisi1`, `teknisi2` | Technician | `DemoService2026!` |

It runs on a free hosting plan, so the first request after a quiet period can take a few seconds.
The database is shared by every visitor, so data may change. Admin-only endpoints (users, reports)
are not open to the public; run the project locally to try them.

## Highlights

- **Ticket state machine in the domain:** Received → InProgress → Completed → PickedUp (or
  Cancelled). Illegal moves are rejected, every change is recorded with who and when, and a ticket
  can only reach PickedUp by recording its payment.
- **Role-based JWT auth** for Admin, Cashier and Technician; technicians can only change tickets
  assigned to them. Short-lived access tokens come with rotating refresh tokens that are stored only
  as hashes, can be revoked on logout or deactivation, and sign the whole login out if an old one is
  reused. Login and refresh are rate-limited per IP address against password guessing.
- **Stock that stays correct under load:** using a part deducts stock in the same transaction, and
  optimistic concurrency (`rowversion`) stops two technicians from taking the last unit, proven by an
  integration test that fires both requests in parallel. Every stock change (goods received,
  write-offs, parts used or returned by tickets) is kept as a movement history with who, when and why.
- **Consistent API behaviour:** paging, filtering and whitelisted sorting on every list;
  FluentValidation; RFC 9457 ProblemDetails errors with stable error codes.
- **Reports on Jakarta time (WIB)** computed in SQL from UTC data.
- **185 automated tests:** 68 unit tests for the domain rules (no database) and 117 integration tests
  over HTTP against a real SQL Server started by Testcontainers. GitHub Actions runs them on every push.
- **Docker Compose** runs the API and SQL Server with one command.

## Tech stack

| Area | Choice |
|---|---|
| Runtime | .NET 10, ASP.NET Core Web API (controllers) |
| Data | EF Core 10 code-first migrations, SQL Server 2022 |
| Auth | JWT bearer tokens, rotating refresh tokens, ASP.NET Core Identity password hasher (PBKDF2) |
| Validation & errors | FluentValidation, ProblemDetails (RFC 9457) |
| Docs | Swagger / OpenAPI (Swashbuckle) |
| Tests | xUnit, Shouldly, `WebApplicationFactory`, Testcontainers.MsSql |
| Delivery | Docker multi-stage image, Docker Compose, GitHub Actions |

## Architecture

```mermaid
flowchart LR
    Api["Api<br/>controllers, auth, errors"] --> Application["Application<br/>use cases, DTOs, validators"]
    Application --> Domain["Domain<br/>entities + business rules"]
    Infrastructure["Infrastructure<br/>EF Core, JWT, clock"] --> Application
    Infrastructure --> Sql[("SQL Server")]
```

`Domain` depends on nothing, so the business rules can be tested without a database or web server.
See [docs/architecture.md](docs/architecture.md) for the request flow, the ticket lifecycle, the
data model (ERD) and the reasoning behind each design decision.

## Business rules

| Rule | Result if broken |
|---|---|
| Status only moves along Received → InProgress → Completed, or to Cancelled before completion | `409 ticket.invalid_transition` |
| Work can start only once a technician is assigned | `409 ticket.technician_required` |
| Parts, diagnosis and labour cost can change only while the ticket is open | `409 ticket.not_editable` |
| Using more parts than in stock is refused and nothing is saved | `409 stock.insufficient` |
| Cancelling a ticket puts its parts back in stock | — |
| Every stock change is recorded in the part's history in the same transaction | — |
| Payment requires a Completed ticket and must equal labour + parts exactly | `409 payment.amount_mismatch` |
| PickedUp is reached only by recording the payment | `409 ticket.payment_required` |
| Customers, devices and parts used by tickets cannot be deleted | `409 resource.in_use` |

| Action | Admin | Cashier | Technician |
|---|:-:|:-:|:-:|
| Manage users | ✓ | | |
| Manage spare parts and stock | ✓ | read | read |
| Customers and devices | ✓ | ✓ | read |
| Create tickets, assign technician, cancel, take payment | ✓ | ✓ | |
| Start/complete work, diagnosis, use parts | ✓ | | own tickets |
| View tickets and history | ✓ | ✓ | ✓ (defaults to own) |
| Reports | ✓ | | |

## Getting started

### Option A: Docker Compose (no .NET or SQL Server needed)

```powershell
git clone https://github.com/farismlna/service-centre-api.git
cd service-centre-api
Copy-Item .env.example .env   # then fill in the four values in .env
docker compose up --build
```

Open <http://localhost:8080/swagger>. The first start applies the migrations and seeds demo data.
`docker compose down -v` stops everything and deletes the database volume.

### Option B: run locally with the .NET SDK

Requirements: .NET 10 SDK and a SQL Server: SQL Server Express, or the compose database alone with
`docker compose up -d db` (compose still reads every variable, so fill in `.env` first).

```powershell
./scripts/setup-dev.ps1          # stores connection string, JWT key and seed passwords in user-secrets
dotnet run --project src/ServiceCentre.Api
```

Open <http://localhost:5288/swagger>. The script defaults to `localhost\SQLEXPRESS` with Windows
authentication; pass `-ConnectionString` for another server. Secrets live in your user profile,
never in the repository.

### Demo accounts

| Username | Role | Password |
|---|---|---|
| `admin` | Admin | `SEED_ADMIN_PASSWORD` / `Seed:AdminPassword` you chose |
| `kasir1` | Cashier | `SEED_DEMO_PASSWORD` / `Seed:DemoPassword` you chose |
| `teknisi1`, `teknisi2` | Technician | same as `kasir1` |

The seed also creates 10 spare parts, 5 customers with devices and one ticket in every status.

## Trying the API

In Swagger: call `POST /api/auth/login`, copy `accessToken`, press **Authorize** and paste it.
The same flow with curl:

```bash
# 1. Log in as the cashier
TOKEN=$(curl -s -X POST http://localhost:8080/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"username":"kasir1","password":"<demo password>"}' | jq -r .accessToken)

# 2. Open a ticket for device 1, assigned to technician teknisi1 (user id 3 in the seed data)
curl -s -X POST http://localhost:8080/api/tickets \
  -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
  -d '{"deviceId":1,"complaint":"Screen flickers","technicianId":3}'
# -> 201 Created: {"id":6,"code":"SC-<WIB date>-<number>","status":"Received",...}

# 3. The cashier tries to mark the repair as done
curl -s -X PATCH http://localhost:8080/api/tickets/6/status \
  -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
  -d '{"status":"Completed"}'
# -> 403: only the assigned technician (or an admin) works on a ticket
```

Errors always look like this:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Business rule violated",
  "status": 409,
  "detail": "Cannot change a ticket from Received to Completed.",
  "code": "ticket.invalid_transition",
  "traceId": "00-…"
}
```

## API overview

| Resource | Endpoints |
|---|---|
| Auth | `POST /api/auth/login`, `POST /api/auth/refresh`, `POST /api/auth/logout` |
| Users | `GET /api/users`, `GET/PUT /api/users/{id}`, `POST /api/users` |
| Customers | `GET/POST /api/customers`, `GET/PUT/DELETE /api/customers/{id}` |
| Devices | `GET/POST /api/customers/{id}/devices`, `GET/PUT/DELETE /api/customers/{id}/devices/{deviceId}` |
| Spare parts | `GET/POST /api/spare-parts`, `GET/PUT/DELETE /api/spare-parts/{id}`, `POST /api/spare-parts/{id}/stock-adjustments`, `GET /api/spare-parts/{id}/movements` |
| Tickets | `GET/POST /api/tickets`, `GET /api/tickets/{id}`, `GET /api/tickets/{id}/history`, `PUT /api/tickets/{id}/technician`, `PATCH /api/tickets/{id}/diagnosis`, `PATCH /api/tickets/{id}/status`, `POST /api/tickets/{id}/parts`, `DELETE /api/tickets/{id}/parts/{partId}`, `POST /api/tickets/{id}/payment` |
| Reports | `GET /api/reports/revenue?year=`, `GET /api/reports/technician-workload?from=&to=`, `GET /api/reports/low-stock` |
| Health | `GET /health` |

Lists accept `page`, `pageSize` (max 100), `sortBy`, `sortDir` and resource-specific filters, for example
`GET /api/tickets?status=InProgress&search=SC-2026&sortBy=createdAt&sortDir=desc`, and return
`{ items, page, pageSize, totalCount, totalPages }`.

## Running the tests

```powershell
dotnet test
```

Docker must be running: the integration tests start their own SQL Server container, so they never
touch your development database.

## Project structure

```
src/
  ServiceCentre.Domain/           entities, enums, business rules
  ServiceCentre.Application/      services, DTOs, validators, interfaces (per feature folder)
  ServiceCentre.Infrastructure/   EF Core DbContext, mappings, migrations, seed, JWT, clock
  ServiceCentre.Api/              controllers, error handling, validation filter, Swagger
tests/
  ServiceCentre.UnitTests/        domain and paging rules
  ServiceCentre.IntegrationTests/ HTTP tests against SQL Server in Docker
scripts/setup-dev.ps1             one-time local user-secrets setup
docs/architecture.md              diagrams and design decisions
```
