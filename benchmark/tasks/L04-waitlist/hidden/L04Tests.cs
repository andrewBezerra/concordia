using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace VetAgenda.Tests.Hidden.L04;

public sealed class L04Tests : IDisposable
{
    // The clock starts on Monday 2 March 2026, 12:00 UTC.
    private readonly HiddenApp _app = new();

    public void Dispose() => _app.Dispose();

    private Task<HttpResponseMessage> Join(
        int veterinarianId, string date, int durationMinutes = 30, string petName = "Rex", string ownerName = "Carla") =>
        _app.Client.PostAsJsonAsync("/waitlist", new { veterinarianId, petName, ownerName, date, durationMinutes });

    private async Task<string> JoinOk(
        int veterinarianId, string date, int durationMinutes = 30, string petName = "Rex", string ownerName = "Carla")
    {
        var response = await Join(veterinarianId, date, durationMinutes, petName, ownerName);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await HiddenApp.Json(response)).GetProperty("id").GetString()!;
    }

    private async Task<JsonElement> Entry(string id)
    {
        var response = await _app.Client.GetAsync($"/waitlist/{id}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await HiddenApp.Json(response);
    }

    private Task<HttpResponseMessage> Cancel(Guid id) => _app.Client.PostAsync($"/appointments/{id}/cancel", null);

    private async Task<JsonElement> Appointment(string id) =>
        await HiddenApp.Json(await _app.Client.GetAsync($"/appointments/{id}"));

    [Fact]
    public async Task Cancel_returns_the_cancelled_appointment_and_frees_the_slot()
    {
        var id = await _app.ScheduleOkAsync(1, HiddenApp.At(3, 3, 10));

        var response = await Cancel(id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await HiddenApp.Json(response);
        Assert.Equal("Cancelled", body.GetProperty("status").GetString());
        Assert.Equal(id, body.GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.Created, (await _app.ScheduleAsync(1, HiddenApp.At(3, 3, 10))).StatusCode);
        Assert.Equal("Cancelled", (await Appointment(id.ToString())).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Cancel_unknown_appointment_returns_404_with_a_code()
    {
        var response = await Cancel(Guid.NewGuid());

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("appointment.not_found", await HiddenApp.ErrorCode(response));
    }

    [Fact]
    public async Task Cancelling_twice_returns_409()
    {
        var id = await _app.ScheduleOkAsync(1, HiddenApp.At(3, 3, 10));
        await Cancel(id);

        var response = await Cancel(id);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("appointment.already_cancelled", await HiddenApp.ErrorCode(response));
    }

    [Fact]
    public async Task Cancelling_an_appointment_that_started_returns_422()
    {
        var id = await _app.ScheduleOkAsync(1, HiddenApp.At(3, 3, 10));
        _app.Clock.UtcNow = HiddenApp.At(3, 3, 10); // exactly the start

        var response = await Cancel(id);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("appointment.already_started", await HiddenApp.ErrorCode(response));
    }

    [Fact]
    public async Task Already_cancelled_is_reported_before_already_started()
    {
        var id = await _app.ScheduleOkAsync(1, HiddenApp.At(3, 3, 10));
        await Cancel(id);
        _app.Clock.UtcNow = HiddenApp.At(3, 4, 10);

        var response = await Cancel(id);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Joining_returns_the_entry_trimmed_with_its_position()
    {
        var first = await Join(1, "2026-03-03", 45, "  Rex ", " Carla  ");
        var second = await Join(1, "2026-03-03", 30, "Mia", "Joana");

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var body = await HiddenApp.Json(first);
        Assert.Equal("Rex", body.GetProperty("petName").GetString());
        Assert.Equal("Carla", body.GetProperty("ownerName").GetString());
        Assert.Equal("2026-03-03", body.GetProperty("date").GetString());
        Assert.Equal(45, body.GetProperty("durationMinutes").GetInt32());
        Assert.Equal("Waiting", body.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("appointmentId").ValueKind);
        Assert.Equal(1, body.GetProperty("position").GetInt32());
        Assert.Equal(2, (await HiddenApp.Json(second)).GetProperty("position").GetInt32());
    }

    [Fact]
    public async Task Positions_are_per_veterinarian_and_date()
    {
        await JoinOk(1, "2026-03-03");
        var otherVet = await HiddenApp.Json(await Join(2, "2026-03-03"));
        var otherDate = await HiddenApp.Json(await Join(1, "2026-03-04"));

        Assert.Equal(1, otherVet.GetProperty("position").GetInt32());
        Assert.Equal(1, otherDate.GetProperty("position").GetInt32());
    }

    [Fact]
    public async Task Get_returns_the_entry_and_404_for_an_unknown_one()
    {
        var id = await JoinOk(1, "2026-03-03");

        Assert.Equal(id, (await Entry(id)).GetProperty("id").GetString());

        var missing = await _app.Client.GetAsync($"/waitlist/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("waitlist.not_found", await HiddenApp.ErrorCode(missing));
    }

    [Theory]
    [InlineData("", "Carla", "2026-03-03", 30)]
    [InlineData("Rex", "  ", "2026-03-03", 30)]
    [InlineData("Rex", "Carla", "2026-03-03", 10)]
    [InlineData("Rex", "Carla", "2026-03-03", 241)]
    [InlineData("Rex", "Carla", "03/03/2026", 30)]
    [InlineData("Rex", "Carla", "2026-02-30", 30)]
    [InlineData("Rex", "Carla", "2026-03-01", 30)]
    public async Task Invalid_input_returns_400(string petName, string ownerName, string date, int duration)
    {
        var response = await Join(1, date, duration, petName, ownerName);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("appointment.invalid", await HiddenApp.ErrorCode(response));
    }

    [Fact]
    public async Task Today_is_a_valid_date()
    {
        Assert.Equal(HttpStatusCode.Created, (await Join(1, "2026-03-02")).StatusCode);
    }

    [Fact]
    public async Task Validation_comes_before_the_veterinarian_lookup()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await Join(99, "2026-03-03", 5)).StatusCode);

        var unknown = await Join(99, "2026-03-03");
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal("veterinarian.not_found", await HiddenApp.ErrorCode(unknown));
    }

    [Fact]
    public async Task A_waiting_duplicate_is_rejected_ignoring_case_and_spaces()
    {
        await JoinOk(1, "2026-03-03", 30, "Rex", "Carla");

        var duplicate = await Join(1, "2026-03-03", 60, " rEX ", "carla");

        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("waitlist.duplicate", await HiddenApp.ErrorCode(duplicate));
        Assert.Equal(HttpStatusCode.Created, (await Join(1, "2026-03-04", 30, "Rex", "Carla")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Join(2, "2026-03-03", 30, "Rex", "Carla")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Join(1, "2026-03-03", 30, "Rex", "Other")).StatusCode);
    }

    [Fact]
    public async Task A_booked_entry_is_not_a_duplicate()
    {
        var appointment = await _app.ScheduleOkAsync(1, HiddenApp.At(3, 3, 10));
        await JoinOk(1, "2026-03-03");
        await Cancel(appointment);

        Assert.Equal(HttpStatusCode.Created, (await Join(1, "2026-03-03")).StatusCode);
    }

    [Fact]
    public async Task Joining_never_books_even_when_the_veterinarian_is_free()
    {
        var id = await JoinOk(1, "2026-03-03");

        var entry = await Entry(id);

        Assert.Equal("Waiting", entry.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Cancelling_books_the_first_waiting_entry_at_the_freed_start()
    {
        var appointment = await _app.ScheduleOkAsync(1, HiddenApp.At(3, 3, 10), 60);
        var entryId = await JoinOk(1, "2026-03-03", 30, "Mia", "Joana");

        await Cancel(appointment);

        var entry = await Entry(entryId);
        Assert.Equal("Booked", entry.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, entry.GetProperty("position").ValueKind);
        var booked = await Appointment(entry.GetProperty("appointmentId").GetString()!);
        Assert.Equal("Scheduled", booked.GetProperty("status").GetString());
        Assert.Equal(1, booked.GetProperty("veterinarianId").GetInt32());
        Assert.Equal("Mia", booked.GetProperty("petName").GetString());
        Assert.Equal("Joana", booked.GetProperty("ownerName").GetString());
        Assert.Equal(HiddenApp.At(3, 3, 10), booked.GetProperty("start").GetDateTimeOffset());
        Assert.Equal(HiddenApp.At(3, 3, 10, 30), booked.GetProperty("end").GetDateTimeOffset());
    }

    [Fact]
    public async Task The_booked_appointment_takes_the_slot()
    {
        var appointment = await _app.ScheduleOkAsync(1, HiddenApp.At(3, 3, 10), 30);
        await JoinOk(1, "2026-03-03", 30);
        await Cancel(appointment);

        var response = await _app.ScheduleAsync(1, HiddenApp.At(3, 3, 10));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Several_entries_share_one_freed_slot_in_creation_order()
    {
        var appointment = await _app.ScheduleOkAsync(1, HiddenApp.At(3, 3, 10), 60);
        var first = await JoinOk(1, "2026-03-03", 30, "A", "Owner A");
        var second = await JoinOk(1, "2026-03-03", 30, "B", "Owner B");
        var third = await JoinOk(1, "2026-03-03", 30, "C", "Owner C");

        await Cancel(appointment);

        var a = await Entry(first);
        var b = await Entry(second);
        var c = await Entry(third);
        Assert.Equal("Booked", a.GetProperty("status").GetString());
        Assert.Equal("Booked", b.GetProperty("status").GetString());
        Assert.Equal("Waiting", c.GetProperty("status").GetString());
        Assert.Equal(1, c.GetProperty("position").GetInt32());
        Assert.Equal(HiddenApp.At(3, 3, 10), (await Appointment(a.GetProperty("appointmentId").GetString()!)).GetProperty("start").GetDateTimeOffset());
        Assert.Equal(HiddenApp.At(3, 3, 10, 30), (await Appointment(b.GetProperty("appointmentId").GetString()!)).GetProperty("start").GetDateTimeOffset());
    }

    [Fact]
    public async Task An_entry_that_does_not_fit_is_skipped_and_keeps_its_place()
    {
        var appointment = await _app.ScheduleOkAsync(1, HiddenApp.At(3, 3, 10), 60);
        var big = await JoinOk(1, "2026-03-03", 90, "Big", "Owner 1");
        var fits = await JoinOk(1, "2026-03-03", 60, "Fits", "Owner 2");
        var late = await JoinOk(1, "2026-03-03", 30, "Late", "Owner 3");

        await Cancel(appointment);

        var bigEntry = await Entry(big);
        Assert.Equal("Waiting", bigEntry.GetProperty("status").GetString());
        Assert.Equal(1, bigEntry.GetProperty("position").GetInt32());
        Assert.Equal("Booked", (await Entry(fits)).GetProperty("status").GetString());
        var lateEntry = await Entry(late);
        Assert.Equal("Waiting", lateEntry.GetProperty("status").GetString());
        Assert.Equal(2, lateEntry.GetProperty("position").GetInt32());
    }

    [Fact]
    public async Task A_smaller_later_entry_can_use_what_a_skipped_one_left()
    {
        var appointment = await _app.ScheduleOkAsync(1, HiddenApp.At(3, 3, 10), 60);
        var forty = await JoinOk(1, "2026-03-03", 45, "Forty", "Owner 1");
        var thirty = await JoinOk(1, "2026-03-03", 30, "Thirty", "Owner 2");
        var fifteen = await JoinOk(1, "2026-03-03", 15, "Fifteen", "Owner 3");

        await Cancel(appointment);

        Assert.Equal("Booked", (await Entry(forty)).GetProperty("status").GetString());
        Assert.Equal("Waiting", (await Entry(thirty)).GetProperty("status").GetString());
        var last = await Entry(fifteen);
        Assert.Equal("Booked", last.GetProperty("status").GetString());
        var booked = await Appointment(last.GetProperty("appointmentId").GetString()!);
        Assert.Equal(HiddenApp.At(3, 3, 10, 45), booked.GetProperty("start").GetDateTimeOffset());
        Assert.Equal(HiddenApp.At(3, 3, 11), booked.GetProperty("end").GetDateTimeOffset());
        Assert.Equal(1, (await Entry(thirty)).GetProperty("position").GetInt32());
    }

    [Fact]
    public async Task Only_entries_of_the_same_veterinarian_and_date_are_offered_the_slot()
    {
        var appointment = await _app.ScheduleOkAsync(1, HiddenApp.At(3, 3, 10), 60);
        var otherVet = await JoinOk(2, "2026-03-03");
        var otherDate = await JoinOk(1, "2026-03-04");
        var match = await JoinOk(1, "2026-03-03");

        await Cancel(appointment);

        Assert.Equal("Waiting", (await Entry(otherVet)).GetProperty("status").GetString());
        Assert.Equal("Waiting", (await Entry(otherDate)).GetProperty("status").GetString());
        Assert.Equal("Booked", (await Entry(match)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Entries_created_after_the_cancellation_are_not_matched()
    {
        var appointment = await _app.ScheduleOkAsync(1, HiddenApp.At(3, 3, 10), 60);
        await Cancel(appointment);

        var id = await JoinOk(1, "2026-03-03");

        Assert.Equal("Waiting", (await Entry(id)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Cancelling_a_booked_appointment_fills_its_slot_again()
    {
        var appointment = await _app.ScheduleOkAsync(1, HiddenApp.At(3, 3, 10), 30);
        var first = await JoinOk(1, "2026-03-03", 30, "A", "Owner A");
        var second = await JoinOk(1, "2026-03-03", 30, "B", "Owner B");
        await Cancel(appointment);
        var bookedId = Guid.Parse((await Entry(first)).GetProperty("appointmentId").GetString()!);

        var response = await Cancel(bookedId);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entry = await Entry(second);
        Assert.Equal("Booked", entry.GetProperty("status").GetString());
        var booked = await Appointment(entry.GetProperty("appointmentId").GetString()!);
        Assert.Equal(HiddenApp.At(3, 3, 10), booked.GetProperty("start").GetDateTimeOffset());
    }

    [Fact]
    public async Task Cancelling_with_nobody_waiting_just_cancels()
    {
        var appointment = await _app.ScheduleOkAsync(1, HiddenApp.At(3, 3, 10));

        Assert.Equal(HttpStatusCode.OK, (await Cancel(appointment)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await _app.ScheduleAsync(1, HiddenApp.At(3, 3, 10))).StatusCode);
    }
}
