# Room Bookings (Clean Architecture): notes for coding agents

A meeting-room booking API: rooms, members, bookings. .NET 11, EF Core, PostgreSQL.

## Architecture (dependencies point inward)

- **SharedKernel** — `Result`/`Result<T>`, `Error`/`ErrorType`, `ValidationError`. No dependencies.
- **Domain** — entities (`Room`, `Member`, `Booking`), `{Entity}Errors` catalogs, `BookingPolicy` (opening hours, slot rules, pricing). References SharedKernel only.
- **Application** — use cases grouped by feature: `{Feature}/{UseCase}/` holds the command/query, its handler and its validator. Abstractions live in `Abstractions/` (`IApplicationDbContext`, messaging interfaces, decorators).
- **Infrastructure** — EF Core + PostgreSQL (snake_case), `ApplicationDbContext`, entity configurations in `{Feature}/`, migrations in `Database/Migrations/`.
- **Web.Api** — minimal-API endpoints in `Endpoints/{Feature}/{UseCase}.cs` (`IEndpoint`, auto-discovered), ProblemDetails mapping, startup.

## Conventions

- **CQRS, no MediatR** — `ICommand`/`ICommand<T>` + `ICommandHandler<...>`, `IQuery<T>` + `IQueryHandler<Q,R>`. Handlers are `internal sealed` with primary constructors, registered by Scrutor scanning and wrapped by validation + logging decorators. Never register a handler by hand.
- **Errors, not exceptions** — return `Result.Failure(...)` with an `Error` from a `{Entity}Errors` catalog. Codes are `"{FeaturePlural}.{Reason}"`. Endpoints map results with `result.Match(Results.Ok, CustomResults.Problem)`.
- **Validation** — FluentValidation `AbstractValidator<TCommand>`, runs in the validation decorator (commands only).
- **Data** — handlers inject `IApplicationDbContext`. Entities reference each other by id, no navigation properties.
- **Time** — always use the injected `TimeProvider`; never `DateTime.UtcNow`.
- **JSON** — enums serialize as strings.

## Build, test, migrate

- `dotnet build RoomBookings.slnx`
- `dotnet test RoomBookings.slnx` — black-box HTTP tests in `tests/AcceptanceTests` use Testcontainers, so Docker must be running.
- Add a migration: `dotnet ef migrations add <Name> --project src/Infrastructure --startup-project src/Web.Api -o Database/Migrations`
- Migrations are applied on startup in Development.
- **Analyzer-strict**: `TreatWarningsAsErrors` + SonarAnalyzer. Keep code warning-clean; use explicit types unless the type is apparent.
