Owners have no account, but they need a way to cancel their own appointment without calling the
clinic. Give each appointment a management code that is handed to the owner when the appointment is
created, and let the code holder cancel it.

**Management code**
- The `201` response of `POST /appointments` gets one more field, `manageCode` (a string). It is the
  owner's way back to the appointment, so the owner must be able to keep it. Everything else about
  the existing endpoints and their responses stays as it is.

**Cancelling**
- New endpoint `POST /appointments/{id}/cancel`, no body. The code travels in the header
  `X-Manage-Code`. On success it returns `200` with the appointment (same shape as
  `GET /appointments/{id}`) and `status` = `Cancelled`. A cancelled appointment no longer blocks its
  time slot: the same veterinarian can be booked again there. `GET /appointments/{id}` keeps
  returning it, with status `Cancelled`.
- Checks run in this order:
  1. unknown appointment: `404` with code `appointment.not_found`;
  2. the appointment is locked (see below): `429` with code `appointment.locked`;
  3. missing or wrong code: `403` with code `appointment.invalid_code`;
  4. already cancelled: `409` with code `appointment.already_cancelled`.
- Lockout: the fifth wrong or missing code in a row for the same appointment still gets `403`, and
  from then on the appointment is locked for 15 minutes counted from that fifth attempt (use
  `IClock`). While it is locked every cancel attempt gets `429`, including one with the right code,
  and attempts made while locked do not extend the lock. The lock ends exactly 15 minutes after it
  started. A request with the right code resets the count of wrong attempts, and so does the end of a
  lock. Locks and counts are per appointment: another appointment is not affected.

Keep all existing behavior and tests working. Keep the API project at
`src/VetAgenda.Api/VetAgenda.Api.csproj`, `IClock` in the `VetAgenda.Api.Domain` namespace, and
`Program` public.
