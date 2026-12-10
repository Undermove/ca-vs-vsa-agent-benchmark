# Premium members get a discount

We are launching a Premium membership. Premium members pay 20% less for bookings.

## API changes

- Members have a `tier`: `Standard` or `Premium`.
- `POST /members` accepts an optional `tier`. When it is missing, the member is `Standard`.
  An unknown tier value returns `400 Bad Request`.
- `GET /members/{id}` returns `tier` (as a string, like the other enums).
- New endpoint `PUT /members/{id}/tier` with body `{ "tier": "Premium" }`:
  - Success: `204 No Content`.
  - Unknown member: `404 Members.NotFound`.
  - Unknown tier value: `400 Bad Request`.

## Pricing

- When a booking is created for a `Premium` member, `totalPrice` is the regular
  price minus 20%, rounded to 2 decimal places (midpoint away from zero).
  Round once, after applying the discount.
- The discount is decided when the booking is created. Changing a member's tier
  does not change the price of bookings they already have.
- `Standard` members pay the regular price, exactly as today.

Existing members in the database become `Standard`.
