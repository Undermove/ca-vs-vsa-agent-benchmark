# Let members reschedule a booking

Members keep cancelling and re-booking just to move a meeting. Add a way to
reschedule an existing booking instead.

## API

`POST /bookings/{id}/reschedule` with body `{ "start": "...", "end": "..." }`

- Success: `204 No Content`. The booking keeps its id, room, member and attendees.
  `start` and `end` change, and `totalPrice` is recalculated from the room's
  **current** hourly rate using the same pricing rule as creating a booking.

## Rules

- `start`/`end` follow exactly the same validation rules as creating a booking
  (30-minute boundaries, 30 minutes to 8 hours, inside opening hours, start before end).
  Violations return `400` with title `Validation.General`.
- Unknown booking: `404 Bookings.NotFound`.
- Cancelled booking: `409 Bookings.AlreadyCancelled`.
- Booking that has already started (`start <= now`, using the booking's current start): `400 Bookings.AlreadyStarted`.
- New start in the past (`new start <= now`): `400 Bookings.StartInPast`.
- New time overlaps another confirmed booking of the same room: `409 Bookings.Overlap`.
  The booking being rescheduled must not count as a conflict with itself.
