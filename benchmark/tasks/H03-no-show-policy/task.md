Some owners book appointments and never come, and the empty slots cannot be reused. Add no-show
tracking and enforce the clinic's no-show policy.

**Recording a no-show**
- New endpoint `POST /appointments/{id}/no-show`, no body. It returns `200` with the appointment
  (same shape as `GET /appointments/{id}`) and `status` = `NoShow`.
- Checks run in this order: unknown appointment returns `404` with code `appointment.not_found`; an
  appointment that is not `Scheduled` returns `409` with code `appointment.not_scheduled`; an
  appointment that has not ended yet (its `end` is after the current time from `IClock`) returns
  `422` with code `appointment.not_finished`. An appointment that ends exactly now can be marked.

**Enforcing the policy**
- `POST /appointments` rejects a booking from an owner who has reached the no-show limit of the
  clinic's policy, with `403` and code `owner.blocked`. The check runs after the existing validation
  of pet name, owner name and duration (`400`) and before the veterinarian lookup (`404`). A rejected
  request creates nothing.
- The block is not stored: it follows from the owner's recorded no-shows and the current time, so it
  ends by itself when the policy says so.

Keep all existing behavior and tests working. Keep the API project at
`src/VetAgenda.Api/VetAgenda.Api.csproj`, `IClock` in the `VetAgenda.Api.Domain` namespace, and
`Program` public.
