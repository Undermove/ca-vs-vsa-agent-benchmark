# Rooms can have their own opening hours

Some rooms sit in parts of the building that open late or close early. Each room
needs its own opening hours instead of the global 08:00-20:00.

## API changes

- Rooms get `opensAt` and `closesAt`, as `"HH:mm"` strings (for example `"09:00"`).
- `POST /rooms` and `PUT /rooms/{id}` accept optional `opensAt`/`closesAt`.
  When they are missing on create, the room uses `08:00` and `20:00`.
  When they are missing on update, the room keeps its current hours.
- `GET /rooms/{id}` and `GET /rooms` return `opensAt` and `closesAt`.
- Validation (`400`, title `Validation.General`): both values must fall on a
  30-minute boundary, and `opensAt` must be before `closesAt`.

## Behavior changes

- Creating a booking: the booking must fit inside **that room's** opening hours.
  A booking outside them returns `400 Bookings.OutsideOpeningHours`.
  (Bookings outside the old global 08:00-20:00 window but inside the room's hours are allowed;
  the room's hours replace the global window. A booking must still start and end on the same UTC day.)
- `GET /rooms/{id}/availability` uses the room's opening hours.

Existing rooms in the database get `08:00` and `20:00`.
