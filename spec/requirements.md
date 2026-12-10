# Room Bookings: functional requirements (baseline)

Both reference apps implement this spec exactly. The shared acceptance suite in
`acceptance/Baseline` is the executable version of it: an app is correct when
every `Baseline` test passes against it.

The domain is a coworking space that rents meeting rooms by the half hour.

## 1. API conventions

| Topic | Rule |
| --- | --- |
| Transport | JSON over HTTP, camelCase property names. |
| Enums | Serialized as strings (`"Confirmed"`, `"Cancelled"`). |
| Timestamps | ISO 8601 UTC with a `Z` suffix (`2030-01-15T09:00:00Z`). Clients always send UTC. |
| Dates | `yyyy-MM-dd` (`DateOnly`). |
| Money | JSON number, 2 decimal places. |
| Create | `POST` that creates a resource returns `200 OK` with the new id as a JSON string. |
| Commands with no result | Return `204 No Content`. |
| Errors | RFC 9457 `ProblemDetails`. `title` is the error code, `detail` is a readable message. |
| Validation errors | `400`, `title` = `Validation.General`, plus an `errors` array. |
| Business rule errors | `400` with a specific code (for example `Bookings.StartInPast`). |
| Missing resources | `404` with `{Feature}.NotFound`. |
| State conflicts | `409` with a specific code (for example `Bookings.Overlap`). |
| Unexpected exceptions | `500`, `title` = `Server failure`. |
| Clock | "Now" always comes from the `System.TimeProvider` registered in DI. Never `DateTime.UtcNow`. |

Error codes follow `{FeaturePlural}.{Reason}`. When a request breaks more than
one rule, validation errors win; beyond that, the order is not specified and
tests only ever break one rule at a time.

## 2. Rooms

A room has `id`, `name`, `capacity`, `hourlyRate`, `isActive`.

| # | Use case | Endpoint | Success |
| --- | --- | --- | --- |
| R1 | Create room | `POST /rooms` `{ name, capacity, hourlyRate }` | `200` id. New rooms are active. |
| R2 | Get room | `GET /rooms/{id}` | `200` room. |
| R3 | List rooms | `GET /rooms?minCapacity={int?}` | `200` array of **active** rooms ordered by name. `minCapacity` keeps rooms with `capacity >= minCapacity`. |
| R4 | Update room | `PUT /rooms/{id}` `{ name, capacity, hourlyRate }` | `204`. Existing bookings keep their price. |
| R5 | Deactivate room | `POST /rooms/{id}/deactivate` | `204`. `isActive` becomes `false`. |
| R6 | Room availability | `GET /rooms/{id}/availability?date=yyyy-MM-dd` | `200` `{ roomId, date, freeSlots: [{ start, end }] }` |

Rules:

- `name`: required, at most 100 characters. Unique across all rooms, case-insensitive.
- `capacity`: 1 to 50 inclusive.
- `hourlyRate`: greater than 0 and at most 1000.

Errors:

| Code | Status | When |
| --- | --- | --- |
| `Validation.General` | 400 | R1/R4 field rules fail. |
| `Rooms.NotFound` | 404 | R2/R4/R5/R6 with an unknown id. |
| `Rooms.NameNotUnique` | 409 | R1/R4 name already used by another room (case-insensitive). Renaming a room to its own name is allowed. |
| `Rooms.AlreadyInactive` | 409 | R5 on an inactive room. |
| `Rooms.HasUpcomingBookings` | 409 | R5 while the room has a `Confirmed` booking that has not ended yet (`end > now`). |

Availability (R6):

- Opening hours are 08:00 to 20:00 UTC every day.
- `freeSlots` are the maximal intervals inside opening hours on `date` that no
  `Confirmed` booking covers, ordered by `start`. Cancelled bookings free their time.
- An inactive room returns an empty `freeSlots` array.
- Past dates are allowed.

## 3. Members

A member has `id`, `email`, `name`.

| # | Use case | Endpoint | Success |
| --- | --- | --- | --- |
| M1 | Register member | `POST /members` `{ email, name }` | `200` id. |
| M2 | Get member | `GET /members/{id}` | `200` member. |

Rules:

- `email`: required, valid email address, at most 200 characters. Stored trimmed
  and lower-cased, and returned that way. Unique, case-insensitive.
- `name`: required, at most 100 characters.

Errors:

| Code | Status | When |
| --- | --- | --- |
| `Validation.General` | 400 | M1 field rules fail. |
| `Members.NotFound` | 404 | M2 with an unknown id. |
| `Members.EmailNotUnique` | 409 | M1 email already registered. |

## 4. Bookings

A booking has `id`, `roomId`, `memberId`, `start`, `end`, `attendees`,
`status` (`Confirmed` or `Cancelled`), `totalPrice`, `createdAt`, `cancelledAt` (nullable).

| # | Use case | Endpoint | Success |
| --- | --- | --- | --- |
| B1 | Create booking | `POST /bookings` `{ roomId, memberId, start, end, attendees }` | `200` id. Status `Confirmed`, `createdAt` = now. |
| B2 | Get booking | `GET /bookings/{id}` | `200` booking. |
| B3 | Cancel booking | `POST /bookings/{id}/cancel` | `204`. Status `Cancelled`, `cancelledAt` = now. |
| B4 | Member bookings | `GET /members/{id}/bookings` | `200` array of the member's bookings (any status) ordered by `start`. |

Validation rules for B1 (all return `400 Validation.General`):

- `roomId`, `memberId` are required (non-empty GUIDs).
- `attendees` is at least 1.
- `start` is before `end`.
- `start` and `end` fall on 30-minute boundaries (minute 0 or 30, zero seconds).
- Duration is between 30 minutes and 8 hours inclusive.
- The booking is inside opening hours: same UTC day, `start >= 08:00`, `end <= 20:00`.

Business rules for B1:

| Code | Status | When |
| --- | --- | --- |
| `Rooms.NotFound` | 404 | Unknown room. |
| `Members.NotFound` | 404 | Unknown member. |
| `Bookings.RoomInactive` | 400 | The room is inactive. |
| `Bookings.StartInPast` | 400 | `start <= now`. |
| `Bookings.CapacityExceeded` | 400 | `attendees > room.capacity`. |
| `Bookings.Overlap` | 409 | The room has a `Confirmed` booking whose interval overlaps. Intervals are half-open `[start, end)`: a booking that starts exactly when another ends does **not** overlap. |

Pricing: `totalPrice = room.hourlyRate * durationInHours`, rounded to 2 decimal
places, midpoint away from zero. The rate is captured when the booking is made.

Errors for B2-B4:

| Code | Status | When |
| --- | --- | --- |
| `Bookings.NotFound` | 404 | B2/B3 with an unknown id. |
| `Bookings.AlreadyCancelled` | 409 | B3 on a cancelled booking. |
| `Bookings.AlreadyStarted` | 400 | B3 when `start <= now`. |
| `Members.NotFound` | 404 | B4 with an unknown member. |

## 5. Known seeded defect

Both baselines ship with the **same** bug on purpose, so task `T03` has
something to find: the overlap check treats touching intervals as overlapping,
which rejects back-to-back bookings. The rule in section 4 is the correct
behavior. No `Baseline` test covers it; `T03` tests do.

## 6. Test contract (architecture-neutral)

The acceptance suite treats each app as a black box over HTTP, hosted in-process
with `WebApplicationFactory<Web.Api.Program>`. To stay testable, both apps must:

1. Expose `Web.Api.Program` (project `src/Web.Api/Web.Api.csproj`).
2. Read the connection string from `ConnectionStrings:Database`.
3. Apply EF Core migrations on startup in the `Development` environment.
4. Resolve time only from the DI-registered `TimeProvider`.
