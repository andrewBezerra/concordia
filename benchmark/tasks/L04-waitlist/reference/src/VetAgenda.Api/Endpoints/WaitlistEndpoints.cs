using VetAgenda.Api.Domain;

namespace VetAgenda.Api.Endpoints;

public sealed record JoinWaitlistRequest(
    int VeterinarianId,
    string PetName,
    string OwnerName,
    string Date,
    int DurationMinutes);

public sealed record WaitlistResponse(
    Guid Id,
    int VeterinarianId,
    string PetName,
    string OwnerName,
    string Date,
    int DurationMinutes,
    WaitlistStatus Status,
    Guid? AppointmentId,
    int? Position)
{
    public static WaitlistResponse From(WaitlistView v) =>
        new(v.Entry.Id, v.Entry.VeterinarianId, v.Entry.PetName, v.Entry.OwnerName, v.Entry.Date.ToString("yyyy-MM-dd"),
            v.Entry.DurationMinutes, v.Entry.Status, v.Entry.AppointmentId, v.Position);
}

public static class WaitlistEndpoints
{
    public static IEndpointRouteBuilder MapWaitlistEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/waitlist", (JoinWaitlistRequest request, WaitlistService service) =>
        {
            var result = service.Join(new ScheduleWaitlist(
                request.VeterinarianId, request.PetName, request.OwnerName, request.Date, request.DurationMinutes));
            return result.IsSuccess
                ? Results.Created($"/waitlist/{result.Value!.Entry.Id}", WaitlistResponse.From(result.Value))
                : ErrorResults.From(result.Error!);
        });

        app.MapGet("/waitlist/{id:guid}", (Guid id, WaitlistService service) =>
        {
            var result = service.Get(id);
            return result.IsSuccess ? Results.Ok(WaitlistResponse.From(result.Value!)) : ErrorResults.From(result.Error!);
        });

        app.MapPost("/appointments/{id:guid}/cancel", (Guid id, CancellationService service) =>
        {
            var result = service.Cancel(id);
            return result.IsSuccess ? Results.Ok(AppointmentResponse.From(result.Value!)) : ErrorResults.From(result.Error!);
        });

        return app;
    }
}
