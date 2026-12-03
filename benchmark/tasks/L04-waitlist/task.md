Add appointment cancellation and a waitlist that fills the slots that cancellations free. This
touches the appointment lifecycle, a new repository, the error mapping and the HTTP contract
together.

**Cancelling an appointment**
- New endpoint `POST /appointments/{id}/cancel`, no body. It returns `200` with the appointment
  (same shape as `GET /appointments/{id}`) and `status` = `Cancelled`.
- Checks run in this order: unknown appointment returns `404` with code `appointment.not_found`;
  an appointment that is already cancelled returns `409` with code `appointment.already_cancelled`;
  an appointment whose `start` is at or before the current time (`IClock`) returns `422` with code
  `appointment.already_started`.
- A cancelled appointment no longer blocks its time slot: the same veterinarian can be booked again
  in that slot. `GET /appointments/{id}` keeps returning it, with status `Cancelled`.

**Waitlist**
- New endpoint `POST /waitlist` with the body
  `{ "veterinarianId": 1, "petName": "Rex", "ownerName": "Carla", "date": "2026-03-03", "durationMinutes": 30 }`.
  The pet waits for any free time on that UTC date.
- Validation runs in this order, each failure returning `400` with code `appointment.invalid`: pet
  name and owner name required (not blank), duration from 15 to 240 minutes, `date` a valid
  `YYYY-MM-DD` date, and `date` not earlier than today's UTC date according to `IClock` (today is
  allowed). Then an unknown veterinarian returns `404` with code `veterinarian.not_found`. Then an
  entry is a duplicate when the same veterinarian and date already have a `Waiting` entry with the
  same pet name and owner name, compared after trimming and ignoring case: `409` with code
  `waitlist.duplicate`. A `Booked` entry does not make a new one a duplicate.
- It returns `201` with
  `{ "id": "<guid>", "veterinarianId": 1, "petName": "Rex", "ownerName": "Carla", "date": "2026-03-03", "durationMinutes": 30, "status": "Waiting", "appointmentId": null, "position": 1 }`.
  `petName` and `ownerName` are stored trimmed. `position` is the 1-based place among the `Waiting`
  entries of the same veterinarian and date, in the order they were created, and `null` once the
  entry is `Booked`.
- `GET /waitlist/{id}` returns `200` with the same body, with the current status, appointment and
  position, or `404` with code `waitlist.not_found`.
- Joining the waitlist never books anything by itself, even when the veterinarian is free that day.

**Filling a freed slot**
- When an appointment is cancelled through the new endpoint, its time interval `[start, end)` is
  offered to the `Waiting` entries of the same veterinarian whose `date` is the UTC date of that
  appointment's `start`, in creation order. Keep a cursor that starts at the appointment's `start`.
  For each entry in turn: if `cursor + durationMinutes` is not after the appointment's `end`, book a
  `Scheduled` appointment for the entry at the cursor (same pet, owner and duration as the entry)
  and move the cursor forward by that duration; otherwise skip the entry, which stays `Waiting` in
  the same place, and go on to the next one.
- A booked entry becomes `Booked` and carries the id of the appointment created for it. Entries
  that were not booked stay `Waiting`, and their `position` is recalculated.
- Cancelling an appointment that was created this way fills its slot the same way.

Keep all existing behavior and tests working. Keep the API project at
`src/VetAgenda.Api/VetAgenda.Api.csproj`, `IClock` in the `VetAgenda.Api.Domain` namespace, and
`Program` public.
