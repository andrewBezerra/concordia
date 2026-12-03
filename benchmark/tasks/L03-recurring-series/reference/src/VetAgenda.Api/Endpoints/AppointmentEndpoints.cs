using VetAgenda.Api.Domain;

namespace VetAgenda.Api.Endpoints;

public sealed record CreateAppointmentRequest(
    int VeterinarianId,
    string PetName,
    string OwnerName,
    DateTimeOffset Start,
    int DurationMinutes);

public sealed record CreateSeriesRequest(
    int VeterinarianId,
    string PetName,
    string OwnerName,
    DateTimeOffset Start,
    int DurationMinutes,
    string Frequency,
    int Occurrences);

public sealed record AppointmentResponse(
    Guid Id,
    int VeterinarianId,
    string PetName,
    string OwnerName,
    DateTimeOffset Start,
    DateTimeOffset End,
    AppointmentStatus Status,
    Guid? SeriesId)
{
    public static AppointmentResponse From(Appointment a) =>
        new(a.Id, a.VeterinarianId, a.PetName, a.OwnerName, a.Start, a.End, a.Status, a.SeriesId);
}

public sealed record SeriesResponse(Guid SeriesId, IReadOnlyList<AppointmentResponse> Appointments);

public static class AppointmentEndpoints
{
    public static IEndpointRouteBuilder MapAppointmentEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/appointments");

        group.MapPost("/", (CreateAppointmentRequest request, AppointmentService service) =>
        {
            var result = service.Schedule(new ScheduleAppointment(
                request.VeterinarianId,
                request.PetName,
                request.OwnerName,
                request.Start,
                request.DurationMinutes));

            return result.IsSuccess
                ? Results.Created($"/appointments/{result.Value!.Id}", AppointmentResponse.From(result.Value))
                : ErrorResults.From(result.Error!);
        });

        group.MapPost("/recurring", (CreateSeriesRequest request, AppointmentService service) =>
        {
            var result = service.ScheduleRecurring(new ScheduleSeries(
                request.VeterinarianId,
                request.PetName,
                request.OwnerName,
                request.Start,
                request.DurationMinutes,
                request.Frequency,
                request.Occurrences));

            return result.IsSuccess
                ? Results.Created($"/appointments/series/{result.Value![0].SeriesId}", ToSeries(result.Value))
                : ErrorResults.From(result.Error!);
        });

        group.MapGet("/series/{seriesId:guid}", (Guid seriesId, AppointmentService service) =>
        {
            var result = service.GetSeries(seriesId);
            return result.IsSuccess ? Results.Ok(ToSeries(result.Value!)) : ErrorResults.From(result.Error!);
        });

        group.MapPost("/series/{seriesId:guid}/cancel", (Guid seriesId, AppointmentService service) =>
        {
            var result = service.CancelSeries(seriesId);
            return result.IsSuccess
                ? Results.Ok(new { seriesId, cancelled = result.Value!.Cancelled, kept = result.Value.Kept })
                : ErrorResults.From(result.Error!);
        });

        group.MapGet("/{id:guid}", (Guid id, IAppointmentRepository repository) =>
            repository.Find(id) is { } appointment
                ? Results.Ok(AppointmentResponse.From(appointment))
                : Results.NotFound());

        return app;
    }

    private static SeriesResponse ToSeries(IReadOnlyList<Appointment> items) =>
        new(items[0].SeriesId!.Value, items.Select(AppointmentResponse.From).ToList());
}
