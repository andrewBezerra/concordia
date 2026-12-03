namespace VetAgenda.Api.Domain;

public sealed record ScheduleAppointment(
    int VeterinarianId,
    string PetName,
    string OwnerName,
    DateTimeOffset Start,
    int DurationMinutes);

public sealed record ScheduleSeries(
    int VeterinarianId,
    string PetName,
    string OwnerName,
    DateTimeOffset Start,
    int DurationMinutes,
    string Frequency,
    int Occurrences);

public sealed record SeriesCancellation(Guid SeriesId, int Cancelled, int Kept);

public sealed class SchedulingLock
{
    public object Gate { get; } = new();
}

public sealed class AppointmentService(
    IAppointmentRepository appointments,
    IVeterinarianRepository veterinarians,
    IClock clock,
    SchedulingLock schedulingLock)
{
    public const int DailyLimit = 6;

    public Result<Appointment> Schedule(ScheduleAppointment request)
    {
        if (Validate(request.PetName, request.OwnerName, request.DurationMinutes) is { } invalid)
        {
            return Result<Appointment>.Failure(invalid);
        }

        if (veterinarians.Find(request.VeterinarianId) is null)
        {
            return Result<Appointment>.Failure(AppointmentErrors.VeterinarianNotFound);
        }

        lock (schedulingLock.Gate)
        {
            if (Check(request.VeterinarianId, request.Start, request.DurationMinutes, null) is { } error)
            {
                return Result<Appointment>.Failure(error);
            }

            var appointment = Build(request.VeterinarianId, request.PetName, request.OwnerName, request.Start, request.DurationMinutes, null);
            appointments.Add(appointment);
            return Result<Appointment>.Success(appointment);
        }
    }

    public Result<IReadOnlyList<Appointment>> ScheduleRecurring(ScheduleSeries request)
    {
        var step = request.Frequency switch
        {
            "weekly" => 7,
            "biweekly" => 14,
            _ => 0,
        };

        var invalid = Validate(request.PetName, request.OwnerName, request.DurationMinutes);
        if (invalid is null && step == 0)
        {
            invalid = AppointmentErrors.Invalid("Frequency must be weekly or biweekly.");
        }

        if (invalid is null && request.Occurrences is < 2 or > 12)
        {
            invalid = AppointmentErrors.Invalid("Occurrences must be between 2 and 12.");
        }

        if (invalid is null && request.Start <= clock.UtcNow)
        {
            invalid = AppointmentErrors.Invalid("The first occurrence must be in the future.");
        }

        if (invalid is not null)
        {
            return Result<IReadOnlyList<Appointment>>.Failure(invalid);
        }

        if (veterinarians.Find(request.VeterinarianId) is null)
        {
            return Result<IReadOnlyList<Appointment>>.Failure(AppointmentErrors.VeterinarianNotFound);
        }

        var seriesId = Guid.NewGuid();
        var created = new List<Appointment>();

        lock (schedulingLock.Gate)
        {
            for (var i = 0; i < request.Occurrences; i++)
            {
                var start = request.Start.AddDays(step * i);
                if (Check(request.VeterinarianId, start, request.DurationMinutes, i + 1) is { } error)
                {
                    return Result<IReadOnlyList<Appointment>>.Failure(error);
                }

                created.Add(Build(request.VeterinarianId, request.PetName, request.OwnerName, start, request.DurationMinutes, seriesId));
            }

            appointments.AddRange(created);
        }

        return Result<IReadOnlyList<Appointment>>.Success(created);
    }

    public Result<IReadOnlyList<Appointment>> GetSeries(Guid seriesId)
    {
        var items = appointments.ListBySeries(seriesId);
        return items.Count == 0
            ? Result<IReadOnlyList<Appointment>>.Failure(AppointmentErrors.SeriesNotFound)
            : Result<IReadOnlyList<Appointment>>.Success(items);
    }

    public Result<SeriesCancellation> CancelSeries(Guid seriesId)
    {
        lock (schedulingLock.Gate)
        {
            var items = appointments.ListBySeries(seriesId);
            if (items.Count == 0)
            {
                return Result<SeriesCancellation>.Failure(AppointmentErrors.SeriesNotFound);
            }

            var now = clock.UtcNow;
            var cancelled = 0;
            foreach (var item in items.Where(a => a.Status == AppointmentStatus.Scheduled && a.Start > now))
            {
                item.Status = AppointmentStatus.Cancelled;
                cancelled++;
            }

            var kept = items.Count(a => a.Status == AppointmentStatus.Scheduled);
            return Result<SeriesCancellation>.Success(new SeriesCancellation(seriesId, cancelled, kept));
        }
    }

    private static DomainError? Validate(string petName, string ownerName, int durationMinutes)
    {
        if (string.IsNullOrWhiteSpace(petName))
        {
            return AppointmentErrors.Invalid("Pet name is required.");
        }

        if (string.IsNullOrWhiteSpace(ownerName))
        {
            return AppointmentErrors.Invalid("Owner name is required.");
        }

        if (durationMinutes is < 15 or > 240)
        {
            return AppointmentErrors.Invalid("Duration must be between 15 and 240 minutes.");
        }

        return null;
    }

    private DomainError? Check(int veterinarianId, DateTimeOffset start, int durationMinutes, int? occurrence)
    {
        var end = start.AddMinutes(durationMinutes);
        var scheduled = appointments.ListByVeterinarian(veterinarianId)
            .Where(a => a.Status == AppointmentStatus.Scheduled)
            .ToList();

        if (scheduled.Any(a => a.Overlaps(start, end)))
        {
            return AppointmentErrors.Conflict with { Occurrence = occurrence };
        }

        var day = start.UtcDateTime.Date;
        if (scheduled.Count(a => a.Start.UtcDateTime.Date == day) >= DailyLimit)
        {
            return AppointmentErrors.DailyLimit with { Occurrence = occurrence };
        }

        return null;
    }

    private static Appointment Build(int veterinarianId, string petName, string ownerName, DateTimeOffset start, int durationMinutes, Guid? seriesId) =>
        new()
        {
            Id = Guid.NewGuid(),
            VeterinarianId = veterinarianId,
            PetName = petName.Trim(),
            OwnerName = ownerName.Trim(),
            Start = start,
            Duration = TimeSpan.FromMinutes(durationMinutes),
            SeriesId = seriesId,
        };
}
