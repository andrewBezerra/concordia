namespace VetAgenda.Api.Domain;

public enum WaitlistStatus
{
    Waiting,
    Booked,
}

public sealed class WaitlistEntry
{
    public required Guid Id { get; init; }

    public required long Sequence { get; init; }

    public required int VeterinarianId { get; init; }

    public required string PetName { get; init; }

    public required string OwnerName { get; init; }

    public required DateOnly Date { get; init; }

    public required int DurationMinutes { get; init; }

    public WaitlistStatus Status { get; set; } = WaitlistStatus.Waiting;

    public Guid? AppointmentId { get; set; }
}

public interface IWaitlistRepository
{
    WaitlistEntry Add(Func<long, WaitlistEntry> create);

    WaitlistEntry? Find(Guid id);

    /// <summary>Entries of one veterinarian and date, in creation order.</summary>
    IReadOnlyList<WaitlistEntry> List(int veterinarianId, DateOnly date);

    object Gate { get; }
}

public sealed record ScheduleWaitlist(
    int VeterinarianId,
    string PetName,
    string OwnerName,
    string Date,
    int DurationMinutes);

public sealed record WaitlistView(WaitlistEntry Entry, int? Position);

public sealed class WaitlistService(IWaitlistRepository waitlist, IVeterinarianRepository veterinarians, IClock clock)
{
    public Result<WaitlistView> Join(ScheduleWaitlist request)
    {
        if (string.IsNullOrWhiteSpace(request.PetName))
        {
            return Result<WaitlistView>.Failure(AppointmentErrors.Invalid("Pet name is required."));
        }

        if (string.IsNullOrWhiteSpace(request.OwnerName))
        {
            return Result<WaitlistView>.Failure(AppointmentErrors.Invalid("Owner name is required."));
        }

        if (request.DurationMinutes is < 15 or > 240)
        {
            return Result<WaitlistView>.Failure(AppointmentErrors.Invalid("Duration must be between 15 and 240 minutes."));
        }

        if (!DateOnly.TryParseExact(request.Date, "yyyy-MM-dd", out var date))
        {
            return Result<WaitlistView>.Failure(AppointmentErrors.Invalid("Date must be YYYY-MM-DD."));
        }

        if (date < DateOnly.FromDateTime(clock.UtcNow.UtcDateTime))
        {
            return Result<WaitlistView>.Failure(AppointmentErrors.Invalid("Date cannot be in the past."));
        }

        if (veterinarians.Find(request.VeterinarianId) is null)
        {
            return Result<WaitlistView>.Failure(AppointmentErrors.VeterinarianNotFound);
        }

        var pet = request.PetName.Trim();
        var owner = request.OwnerName.Trim();

        lock (waitlist.Gate)
        {
            var duplicate = waitlist.List(request.VeterinarianId, date).Any(e =>
                e.Status == WaitlistStatus.Waiting
                && string.Equals(e.PetName, pet, StringComparison.OrdinalIgnoreCase)
                && string.Equals(e.OwnerName, owner, StringComparison.OrdinalIgnoreCase));
            if (duplicate)
            {
                return Result<WaitlistView>.Failure(AppointmentErrors.WaitlistDuplicate);
            }

            var entry = waitlist.Add(sequence => new WaitlistEntry
            {
                Id = Guid.NewGuid(),
                Sequence = sequence,
                VeterinarianId = request.VeterinarianId,
                PetName = pet,
                OwnerName = owner,
                Date = date,
                DurationMinutes = request.DurationMinutes,
            });
            return Result<WaitlistView>.Success(View(entry));
        }
    }

    public Result<WaitlistView> Get(Guid id)
    {
        lock (waitlist.Gate)
        {
            return waitlist.Find(id) is { } entry
                ? Result<WaitlistView>.Success(View(entry))
                : Result<WaitlistView>.Failure(AppointmentErrors.WaitlistNotFound);
        }
    }

    private WaitlistView View(WaitlistEntry entry)
    {
        if (entry.Status != WaitlistStatus.Waiting)
        {
            return new WaitlistView(entry, null);
        }

        var position = waitlist.List(entry.VeterinarianId, entry.Date)
            .Where(e => e.Status == WaitlistStatus.Waiting)
            .TakeWhile(e => e.Id != entry.Id)
            .Count() + 1;
        return new WaitlistView(entry, position);
    }
}

public sealed class CancellationService(
    IAppointmentRepository appointments,
    IWaitlistRepository waitlist,
    IClock clock)
{
    public Result<Appointment> Cancel(Guid id)
    {
        lock (waitlist.Gate)
        {
            if (appointments.Find(id) is not { } appointment)
            {
                return Result<Appointment>.Failure(AppointmentErrors.NotFound);
            }

            if (appointment.Status == AppointmentStatus.Cancelled)
            {
                return Result<Appointment>.Failure(AppointmentErrors.AlreadyCancelled);
            }

            if (appointment.Start <= clock.UtcNow)
            {
                return Result<Appointment>.Failure(AppointmentErrors.AlreadyStarted);
            }

            appointment.Status = AppointmentStatus.Cancelled;
            Promote(appointment);
            return Result<Appointment>.Success(appointment);
        }
    }

    private void Promote(Appointment freed)
    {
        var date = DateOnly.FromDateTime(freed.Start.UtcDateTime);
        var cursor = freed.Start;

        foreach (var entry in waitlist.List(freed.VeterinarianId, date).Where(e => e.Status == WaitlistStatus.Waiting))
        {
            var duration = TimeSpan.FromMinutes(entry.DurationMinutes);
            if (cursor + duration > freed.End)
            {
                continue;
            }

            var booked = new Appointment
            {
                Id = Guid.NewGuid(),
                VeterinarianId = freed.VeterinarianId,
                PetName = entry.PetName,
                OwnerName = entry.OwnerName,
                Start = cursor,
                Duration = duration,
            };
            appointments.Add(booked);
            entry.Status = WaitlistStatus.Booked;
            entry.AppointmentId = booked.Id;
            cursor += duration;
        }
    }
}
