# Clinic policies

Rules the clinic has decided. The API implements them; when a request leaves a number or a
boundary open, the value here is the one to use.

## Cancellations

Owners may cancel up to 24 hours before the start without any consequence. (Not implemented yet.)

## Deposits

No deposit is charged for any appointment. (Not implemented yet.)

## No-shows

- An owner is identified by the owner name on the appointment, compared after trimming and ignoring
  case. All pets of an owner count together.
- An owner who has **3 or more** no-shows in the **last 60 days** cannot book new appointments.
- The 60 days are counted back from the current time to the **start** of the missed appointment.
  A no-show whose start is exactly 60 days ago still counts; one that started earlier does not.
- The block lifts by itself as old no-shows fall out of the window. There is no manual unblocking.
- Earlier versions of the policy (2 no-shows in 90 days) are no longer in force.
