Pets are being booked with two veterinarians at the same time, and owners turn up at the wrong
clinic room. Add a rule to `POST /appointments` so that the same pet cannot be booked in two places.

- A pet is identified by its pet name plus its owner name, each compared after trimming and ignoring
  case (`" rex "` / `"CARLA"` is the same pet as `"Rex"` / `"Carla"`; the same pet name with another
  owner is a different pet).
- A new appointment is rejected when the same pet already has a `Scheduled` appointment that
  overlaps it.
- It is also rejected when the same pet has a `Scheduled` appointment with a **different**
  veterinarian that ends less than 15 minutes before the new one starts, or starts less than 15
  minutes after the new one ends. Exactly 15 minutes apart is allowed. Back-to-back appointments of
  the same pet with the **same** veterinarian stay allowed, as today.
- The rejection is `409` with code `appointment.pet_conflict` and the usual `{ code, message }` body.
- Checks keep their current order: invalid input (`400`), unknown veterinarian (`404`), then the
  veterinarian's own conflict (`appointment.conflict`), then this new pet rule. A rejected request
  creates nothing.

Keep all existing behavior and tests working. Keep the API project at
`src/VetAgenda.Api/VetAgenda.Api.csproj`, `IClock` in the `VetAgenda.Api.Domain` namespace, and
`Program` public.
