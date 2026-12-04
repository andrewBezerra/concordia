using System.Security.Cryptography;
using System.Text;

namespace VetAgenda.Api.Domain;

public sealed class CancellationService(IAppointmentRepository appointments, IClock clock)
{
    private const int MaxFailures = 5;
    private static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(15);

    private readonly object _gate = new();
    private readonly Dictionary<Guid, (int Failures, DateTimeOffset? LockedUntil)> _attempts = new();

    public static string NewCode() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();

    public Result<Appointment> Cancel(Guid id, string? code)
    {
        var appointment = appointments.Find(id);
        if (appointment is null)
        {
            return Result<Appointment>.Failure(AppointmentErrors.NotFound);
        }

        lock (_gate)
        {
            var now = clock.UtcNow;
            var state = _attempts.GetValueOrDefault(id);
            if (state.LockedUntil is { } until)
            {
                if (now < until)
                {
                    return Result<Appointment>.Failure(AppointmentErrors.Locked);
                }

                state = (0, null);
            }

            var supplied = Encoding.UTF8.GetBytes(code ?? string.Empty);
            var expected = Encoding.UTF8.GetBytes(appointment.ManageCode);
            if (!CryptographicOperations.FixedTimeEquals(supplied, expected))
            {
                var failures = state.Failures + 1;
                _attempts[id] = failures >= MaxFailures ? (0, now + LockDuration) : (failures, null);
                return Result<Appointment>.Failure(AppointmentErrors.InvalidCode);
            }

            _attempts[id] = (0, null);
            if (appointment.Status == AppointmentStatus.Cancelled)
            {
                return Result<Appointment>.Failure(AppointmentErrors.AlreadyCancelled);
            }

            appointment.Status = AppointmentStatus.Cancelled;
            return Result<Appointment>.Success(appointment);
        }
    }
}
