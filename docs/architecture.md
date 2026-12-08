# Architecture

ServiceCentre is a single ASP.NET Core Web API split into four projects that follow a
lightweight Clean Architecture: business rules sit in the middle and depend on nothing,
while the web framework and the database sit at the edges.

## Layers

```mermaid
flowchart LR
    Client["Client<br/>(Swagger, mobile app, curl)"] -->|HTTP + JWT| Api

    subgraph Api["ServiceCentre.Api"]
        Controllers["Controllers"]
        Pipeline["Exception handler<br/>Validation filter<br/>JWT auth, Swagger"]
    end

    subgraph Application["ServiceCentre.Application"]
        Services["Services per feature<br/>(Tickets, Customers, Reports...)"]
        Contracts["DTOs, validators<br/>IAppDbContext, IClock, ICurrentUser"]
    end

    subgraph Domain["ServiceCentre.Domain"]
        Entities["Entities with behaviour<br/>ServiceTicket, SparePart..."]
    end

    subgraph Infrastructure["ServiceCentre.Infrastructure"]
        Ef["AppDbContext, EF Core mappings,<br/>migrations, seed"]
        Auth["JWT tokens, password hashing,<br/>system clock"]
    end

    Api --> Application
    Application --> Domain
    Infrastructure --> Application
    Api -. "wires up DI only" .-> Infrastructure
    Ef --> Sql[("SQL Server")]
```

| Project | Knows about | Responsibility |
|---|---|---|
| `Domain` | nothing | Entities and the rules that keep them valid (status transitions, stock, billing). |
| `Application` | Domain | Use cases: load data, check who may act, call the entity, save. Defines the interfaces it needs (`IAppDbContext`, `IClock`, `ICurrentUser`, `ITokenService`, `IPasswordHasher`). |
| `Infrastructure` | Application, Domain | Implements those interfaces with EF Core, SQL Server, JWT and ASP.NET Core Identity's password hasher. |
| `Api` | all (composition root) | HTTP: routing, authentication, validation filter, error mapping, Swagger. |

The compiler enforces the arrows: `Domain` has no project or package references, so it cannot
accidentally use EF Core or ASP.NET Core.

## One request, end to end

`PATCH /api/tickets/42/status` with `{ "status": "Completed" }`, sent by a technician:

```mermaid
sequenceDiagram
    participant C as Client
    participant A as TicketsController
    participant S as TicketService
    participant T as ServiceTicket (entity)
    participant D as AppDbContext / SQL Server

    C->>A: PATCH /api/tickets/42/status (Bearer token)
    Note over A: JwtBearer validates the token,<br/>ValidationFilter validates the body
    A->>S: ChangeStatusAsync(42, request)
    S->>D: load ticket 42 with its parts
    S->>S: is the caller the assigned technician? (else 403)
    S->>T: ChangeStatus(Completed, userId, now)
    T->>T: allowed from InProgress? (else 409)<br/>set CompletedAt, add history row
    S->>D: SaveChangesAsync (one transaction)
    S-->>A: TicketDetailDto
    A-->>C: 200 OK
```

## Ticket lifecycle

```mermaid
stateDiagram-v2
    [*] --> Received: front desk creates ticket
    Received --> InProgress: technician starts (needs a technician)
    InProgress --> Completed: technician finishes
    Completed --> PickedUp: payment recorded (only way in)
    Received --> Cancelled: front desk cancels
    InProgress --> Cancelled: front desk cancels (parts restocked)
    PickedUp --> [*]
    Cancelled --> [*]
```

The whole table lives in one place, `ServiceTicket.AllowedTransitions`. Every successful change
writes a `TicketStatusHistory` row with who and when.

## Data model

```mermaid
erDiagram
    Customers ||--o{ Devices : owns
    Devices ||--o{ ServiceTickets : "brought in for"
    Users |o--o{ ServiceTickets : "assigned technician"
    ServiceTickets ||--o{ TicketStatusHistories : records
    Users ||--o{ TicketStatusHistories : "changed by"
    ServiceTickets ||--o{ TicketParts : uses
    SpareParts ||--o{ TicketParts : "taken from"
    SpareParts ||--o{ StockMovements : "history"
    ServiceTickets |o--o{ StockMovements : "caused"
    Users |o--o{ StockMovements : "made by"
    ServiceTickets ||--o| Payments : "paid by"
    Users ||--o{ Payments : "received by"
    Users ||--o{ RefreshTokens : "signed in with"

    Users {
        int Id PK
        string Username UK
        string PasswordHash
        string FullName
        string Role "Admin, Cashier, Technician"
        bool IsActive
    }
    RefreshTokens {
        int Id PK
        int UserId FK
        string TokenHash UK "SHA-256 hex"
        guid FamilyId "one per login"
        datetime CreatedAt
        datetime ExpiresAt
        datetime RevokedAt "concurrency token"
    }
    Customers {
        int Id PK
        string Name
        string Phone UK
        string Email
        string Address
        datetime CreatedAt
    }
    Devices {
        int Id PK
        int CustomerId FK
        string Type "Laptop, Phone, Tablet, Other"
        string Brand
        string Model
        string SerialNumber
    }
    ServiceTickets {
        int Id PK
        string Code UK "SC-yyyyMMdd-NNNN (WIB date)"
        int DeviceId FK
        int TechnicianId FK "nullable"
        string Status
        string Complaint
        string Diagnosis
        decimal LabourCost
        datetime CreatedAt
        datetime CompletedAt
        datetime PickedUpAt
    }
    TicketStatusHistories {
        int Id PK
        int TicketId FK
        string FromStatus
        string ToStatus
        int ChangedByUserId FK
        datetime ChangedAt
        string Note
    }
    SpareParts {
        int Id PK
        string Sku UK
        string Name
        int Stock
        int MinStock
        decimal Price
        bytes RowVersion "optimistic concurrency"
    }
    StockMovements {
        int Id PK
        int SparePartId FK
        string Type "Initial, Received, WrittenOff, UsedOnTicket, ReturnedFromTicket, TicketCancelled"
        int Quantity "signed: + in, - out"
        int StockAfter
        int TicketId FK "nullable"
        int UserId FK "nullable for system rows"
        datetime OccurredAt
        string Note
    }
    TicketParts {
        int Id PK
        int TicketId FK
        int SparePartId FK
        int Quantity
        decimal UnitPrice "price snapshot"
    }
    Payments {
        int Id PK
        int TicketId FK, UK
        decimal Amount
        string Method "Cash, Transfer, Qris"
        datetime PaidAt
        int ReceivedByUserId FK
    }
```

All timestamps are stored in UTC. Money is `decimal(18,2)`; enums are stored as readable strings.

## Design decisions

**Rich domain model.** `ServiceTicket` and `SparePart` expose methods (`ChangeStatus`, `AddPart`,
`RecordPayment`, `Receive`, `WriteOff`) and keep their state behind `private set`. Rules cannot be bypassed by
setting a property, and they are unit-tested in milliseconds without a database.

**No repository layer, no MediatR.** EF Core's `DbContext` already is a unit of work and each
`DbSet` already is a repository. Application services use `IAppDbContext` directly with LINQ.
The trade-off: `Application` references the EF Core package; for an app of this size that
is cheaper than wrapping every query.

**Who vs. what.** Services check *who* may act (role, ticket ownership) and return 403; entities
check *whether* the action is allowed in the current state and return 409. Checking the caller
first keeps a wrong role from learning anything about the ticket's state.

**One transaction per operation.** Every use case ends in a single `SaveChangesAsync`, so a
ticket line and the matching stock change are committed together or not at all.

**Optimistic concurrency on stock.** `SparePart.RowVersion` is a SQL Server `rowversion`. The stock
`UPDATE` includes `WHERE RowVersion = <value read>`; if another request changed the part first,
no row matches, the transaction rolls back and the API answers `409 stock.concurrency_conflict`.
An integration test fires two requests for the last unit in parallel and expects exactly one
success; with the concurrency check disabled the same test fails every time.

**Stock history written by the entity.** `Stock` has no public setter, and every method that changes
it (`Receive`, `WriteOff`, and the ticket's `AddPart`, `RemovePart` and cancellation) also appends a
`StockMovement` with the signed quantity, the stock after the change, who made it and which ticket
caused it. The row is inserted in the same `SaveChangesAsync` as the stock `UPDATE`, under the same
`rowversion` check, so the history cannot drift from the stock: for every part the movements add up
to `Stock`. Parts that existed before the history was introduced got one `Initial` opening-balance
row from the migration. `GET /api/spare-parts/{id}/movements` reads it newest first.

**Uniqueness is enforced by the database.** Usernames, phone numbers, SKUs and ticket codes have
unique indexes. Services do not "check then insert" (which races); a violation is translated into
`409 resource.duplicate`. The one exception is the ticket code, which the server picks itself: two
tickets created at the same moment count the same tickets for the day and pick the same number, so
the request that loses at the unique index retries with a fresh count instead of failing. An
integration test creates eight tickets in parallel and expects eight consecutive numbers.

**Short access tokens, rotating refresh tokens.** A JWT cannot be revoked, so it lasts only 15
minutes. Login also returns a refresh token: 32 random bytes, of which the database keeps only the
SHA-256 hash, valid for 7 days. `POST /api/auth/refresh` spends it and returns a new pair, reading the
user's role and `IsActive` again, so an admin's change applies within one access-token lifetime.
Every token from one login shares a `FamilyId`; if a token that was already spent comes back, a copy
was taken, so the whole family is revoked and both holders must log in again. `RevokedAt` is a
concurrency token, so two refreshes of the same token at once issue only one new pair. Logout
revokes the login the token belongs to, and deactivating a user revokes all of that user's tokens.

**Rate-limited login and refresh.** The demo is public and its accounts share a database with the
admin account, so the two anonymous endpoints that check a secret use ASP.NET Core's built-in rate
limiter: one fixed window per client IP, 5 requests a minute by default
(`RateLimiting:Auth:PermitLimit`, `RateLimiting:Auth:WindowSeconds`). Over the limit the API answers
`429` with a `Retry-After` header and the usual ProblemDetails body. The IP is the caller as IIS or
Kestrel sees it; `X-Forwarded-For` is ignored, because trusting it would let a script send a new fake
address with every request.

**Consistent errors.** Every failure is an RFC 9457 ProblemDetails response. Business-rule
violations carry a stable `code` (for example `ticket.invalid_transition`, `stock.insufficient`)
that clients can switch on; validation failures carry an `errors` object per field.

**Jakarta time without a time-zone database.** WIB is a fixed UTC+7 with no daylight saving, so
`WibTime` uses a constant offset. Ticket codes and monthly revenue use the WIB calendar, while the
revenue query still filters on the raw `PaidAt` column so the `PaidAt` index can be used.

**Integration tests against real SQL Server.** Testcontainers starts SQL Server 2022 in Docker
for the test run; tests go through HTTP with real JWTs. This catches what an in-memory provider
cannot: unique indexes, `rowversion`, transactions and the SQL that EF generates.

## Known limitations

- An access token stays valid until it expires (at most 15 minutes), even after logout or
  deactivation.
- A client that loses the response to a refresh and sends the same token again is signed out,
  because that looks the same as a stolen token being reused.
- Expired and revoked refresh-token rows are never deleted; a scheduled cleanup would be needed at
  scale.
- The login limit is kept in memory: it resets when the app restarts and is not shared between
  instances. Users behind one shared IP (an office network) share one limit. Behind a reverse proxy
  that hides the client address, every caller would share it; that host would need forwarded headers
  configured with its known proxy addresses.
