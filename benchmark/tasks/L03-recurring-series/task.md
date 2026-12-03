Add recurring appointment series and a per-day limit on appointments. This changes the appointment
model, the repository, the scheduling rules (for single appointments too) and the HTTP contract
together.

**Daily limit (applies to every appointment, single or in a series)**
- A veterinarian can have at most 6 `Scheduled` appointments starting on the same UTC day. Cancelled
  appointments do not count.
- Booking one more returns `422` with code `appointment.daily_limit`. The conflict check runs
  first, so a request that overlaps an existing appointment is still `409 appointment.conflict`
  even when the day is full.

**Creating a series**
- New endpoint `POST /appointments/recurring` with the body
  `{ "veterinarianId": 1, "petName": "Rex", "ownerName": "Carla", "start": "...", "durationMinutes": 30, "frequency": "weekly", "occurrences": 4 }`.
- `frequency` is exactly `weekly` (every 7 days) or `biweekly` (every 14 days). `occurrences` is the
  total number of appointments, including the first, from 2 to 12. Occurrence `n` starts
  `(n - 1)` steps after `start`, at the same UTC time of day, and has the same duration.
- It returns `201` with `{ "seriesId": "<guid>", "appointments": [ ... ] }`, the appointments ordered
  by start.
- Validation runs in this order, each failure returning `400` with code `appointment.invalid`: the
  same pet name, owner name and duration rules as `POST /appointments`, then `frequency`, then
  `occurrences`, then `start`, which must be strictly after the current time (`IClock`) for a series.
  After that an unknown veterinarian returns `404`.
- A series is all or nothing. Occurrences are checked in order and the first one that fails stops the
  request: nothing is created, and the response is the error of that occurrence, with the extra
  field `"occurrence": <n>` (1-based) in the error body. An occurrence fails with
  `409 appointment.conflict` when it overlaps any `Scheduled` appointment of the same veterinarian,
  including one that started on the previous day and is still running when the occurrence starts,
  and otherwise with `422 appointment.daily_limit` when its day is already full.
- Every appointment response (create, get, series) gains `seriesId`: the series id for appointments
  of a series, `null` for single appointments.

**Reading and cancelling a series**
- `GET /appointments/series/{seriesId}` returns `200` with the same body as the create response,
  with the current status of each appointment. An unknown series returns `404` with code
  `series.not_found`.
- `POST /appointments/series/{seriesId}/cancel` (no body) cancels the appointments of the series that
  have not started yet, which means `start` strictly after the current time. Appointments that
  already started stay as they are. It returns `200` with
  `{ "seriesId": "<guid>", "cancelled": <n>, "kept": <m> }`, where `cancelled` is how many
  appointments this call cancelled and `kept` how many appointments of the series are still
  `Scheduled` afterwards. Calling it again is not an error: it returns `200` with `cancelled` 0. An
  unknown series returns `404` with code `series.not_found`.
- A cancelled appointment no longer blocks its time slot and no longer counts for the daily limit.

Keep all existing behavior and tests working. Keep the API project at
`src/VetAgenda.Api/VetAgenda.Api.csproj`, `IClock` in the `VetAgenda.Api.Domain` namespace, and
`Program` public.
