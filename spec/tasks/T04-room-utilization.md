# Room utilization report

Operations wants to know how busy each room is and how much it earns.

## API

`GET /rooms/{id}/utilization?from=yyyy-MM-dd&to=yyyy-MM-dd`

Response `200`:

```json
{
  "roomId": "…",
  "from": "2030-03-01",
  "to": "2030-03-07",
  "bookedHours": 10.5,
  "openHours": 84,
  "utilizationPercent": 12.5,
  "revenue": 525.00,
  "bookingCount": 4
}
```

## Rules

- Only `Confirmed` bookings count.
- A booking belongs to the report when the UTC date of its `start` is between
  `from` and `to`, both inclusive.
- `bookedHours`: sum of the durations of those bookings, in hours.
- `openHours`: 12 hours per day in the range (opening hours are 08:00-20:00), so `12 * days`.
- `utilizationPercent`: `bookedHours / openHours * 100`, rounded to 2 decimal places (midpoint away from zero).
- `revenue`: sum of `totalPrice` of those bookings.
- `bookingCount`: number of those bookings.
- `from` after `to`: `400` with title `Validation.General`.
- A range longer than 92 days (`to - from + 1 > 92`): `400` with title `Validation.General`.
- Unknown room: `404 Rooms.NotFound`.
