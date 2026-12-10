# Bug: can't book a room right after another meeting

Support ticket from the front desk:

> Our team had the Atlas room booked 09:00-10:00 and wanted to book it again
> 10:00-11:00 for a follow-up. The app said the room was already booked. There
> was nobody in the room at 10:00. Same thing happens the other way around: we
> can't book 08:00-09:00 if someone has 09:00-10:00.

Bookings are half-open intervals `[start, end)`. A booking that starts exactly
when another one ends must be accepted. Genuinely overlapping bookings must
still be rejected with `409 Bookings.Overlap`, and cancelled bookings must still
not block anything.

Fix the bug.
