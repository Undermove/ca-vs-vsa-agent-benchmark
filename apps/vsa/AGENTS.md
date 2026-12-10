# Room Bookings (Vertical Slice Architecture): notes for coding agents

A meeting-room booking API: rooms, members, bookings. .NET 11, EF Core, PostgreSQL.

## Project layout (one project)

Everything lives in `src/Web.Api` (root namespace `Web.Api`). There is **no** Domain/Application/Infrastructure split.

- **`Features/{Feature}/`** — one folder per feature. Each **use case is one file**: `Features/{Feature}/{UseCase}.cs` is a `public static class {UseCase}` nesting the whole slice: `Command`/`Query`, `Validator`, `Response`, an `internal sealed Handler`, and an `Endpoint`. The entity (`Room`, `Member`, `Booking`), its `{Entity}Errors` catalog and helpers such as `BookingPolicy` (opening hours, slot rules, pricing) live alongside the slices.
- **`Common/`** — `Result`/`Error`/`ValidationError`, messaging interfaces (`Common/Messaging`), validation + logging decorators (`Common/Behaviors`), `IEndpoint` + `Tags` (`Common/Endpoints`), ProblemDetails mapping and extensions.
- **`Database/`** — `ApplicationDbContext`, entity configurations in `Database/Configurations/`, migrations in `Database/Migrations/`.

## Conventions

- **CQRS, no MediatR** — `ICommand`/`ICommand<T>` + `ICommandHandler<...>`, `IQuery<T>` + `IQueryHandler<Q,R>`. Handlers are `internal sealed` with primary constructors, registered by Scrutor scanning and wrapped by validation + logging decorators. Never wire a slice up by hand.
- **No cross-slice coupling** — a slice may use `Common`, `Database` and another feature's entity/errors, never another slice's command, handler or endpoint.
- **Errors, not exceptions** — return `Result.Failure(...)` with an `Error` from a `{Entity}Errors` catalog. Codes are `"{FeaturePlural}.{Reason}"`. Endpoints map results with `result.Match(Results.Ok, CustomResults.Problem)`.
- **Validation** — FluentValidation `AbstractValidator<Command>` nested as `Validator` (commands only).
- **Data** — handlers inject the concrete `ApplicationDbContext`. Entities reference each other by id, no navigation properties.
- **Time** — always use the injected `TimeProvider`; never `DateTime.UtcNow`. **JSON** — enums serialize as strings.

## Build, test, migrate

- `dotnet build RoomBookings.slnx`
- `dotnet test RoomBookings.slnx` — black-box HTTP tests in `tests/AcceptanceTests` use Testcontainers, so Docker must be running.
- Add a migration: `dotnet ef migrations add <Name> --project src/Web.Api -o Database/Migrations`
- Migrations are applied on startup in Development.
- **Analyzer-strict**: `TreatWarningsAsErrors` + SonarAnalyzer. Keep code warning-clean; use explicit types unless the type is apparent.
