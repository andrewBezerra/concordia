using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace VetAgenda.Tests.Hidden.L03;

public sealed class L03Tests : IDisposable
{
    // The clock starts on Monday 2 March 2026, 12:00 UTC. 3, 10, 17 and 24 March are Tuesdays.
    private readonly HiddenApp _app = new();

    public void Dispose() => _app.Dispose();

    private Task<HttpResponseMessage> Recurring(
        int veterinarianId, DateTimeOffset start, string frequency = "weekly", int occurrences = 3,
        int durationMinutes = 30, string petName = "Rex") =>
        _app.Client.PostAsJsonAsync("/appointments/recurring", new
        {
            veterinarianId,
            petName,
            ownerName = "Carla",
            start,
            durationMinutes,
            frequency,
            occurrences,
        });

    private async Task<JsonElement> RecurringOk(
        int veterinarianId, DateTimeOffset start, string frequency = "weekly", int occurrences = 3, int durationMinutes = 30)
    {
        var response = await Recurring(veterinarianId, start, frequency, occurrences, durationMinutes);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await HiddenApp.Json(response);
    }

    private async Task<HttpResponseMessage> CancelSeries(string seriesId) =>
        await _app.Client.PostAsync($"/appointments/series/{seriesId}/cancel", null);

    private async Task<List<JsonElement>> SeriesAppointments(string seriesId)
    {
        var response = await _app.Client.GetAsync($"/appointments/series/{seriesId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await HiddenApp.Json(response)).GetProperty("appointments").EnumerateArray().ToList();
    }

    private async Task FillDay(int veterinarianId, int month, int day, int count)
    {
        for (var i = 0; i < count; i++)
        {
            await _app.ScheduleOkAsync(veterinarianId, HiddenApp.At(month, day, 8 + i));
        }
    }

    [Fact]
    public async Task Weekly_series_creates_one_appointment_per_week_with_the_series_id()
    {
        var body = await RecurringOk(1, HiddenApp.At(3, 3, 10), "weekly", 3, 45);

        var seriesId = body.GetProperty("seriesId").GetString()!;
        var items = body.GetProperty("appointments").EnumerateArray().ToList();
        Assert.Equal(3, items.Count);
        Assert.Equal(
            [HiddenApp.At(3, 3, 10), HiddenApp.At(3, 10, 10), HiddenApp.At(3, 17, 10)],
            items.Select(i => i.GetProperty("start").GetDateTimeOffset()).ToArray());
        Assert.All(items, i =>
        {
            Assert.Equal(seriesId, i.GetProperty("seriesId").GetString());
            Assert.Equal(1, i.GetProperty("veterinarianId").GetInt32());
            Assert.Equal("Scheduled", i.GetProperty("status").GetString());
        });
        Assert.Equal(HiddenApp.At(3, 10, 10, 45), items[1].GetProperty("end").GetDateTimeOffset());

        var single = await HiddenApp.Json(await _app.Client.GetAsync($"/appointments/{items[2].GetProperty("id").GetGuid()}"));
        Assert.Equal(seriesId, single.GetProperty("seriesId").GetString());
    }

    [Fact]
    public async Task Biweekly_series_steps_fourteen_days()
    {
        var body = await RecurringOk(2, HiddenApp.At(3, 3, 10), "biweekly", 3);

        var starts = body.GetProperty("appointments").EnumerateArray().Select(i => i.GetProperty("start").GetDateTimeOffset()).ToArray();
        Assert.Equal([HiddenApp.At(3, 3, 10), HiddenApp.At(3, 17, 10), HiddenApp.At(3, 31, 10)], starts);
    }

    [Fact]
    public async Task Single_appointments_have_a_null_series_id()
    {
        var id = await _app.ScheduleOkAsync(1, HiddenApp.At(3, 3, 10));

        var body = await HiddenApp.Json(await _app.Client.GetAsync($"/appointments/{id}"));

        Assert.True(body.TryGetProperty("seriesId", out var seriesId));
        Assert.Equal(JsonValueKind.Null, seriesId.ValueKind);
    }

    [Theory]
    [InlineData("weekly", 1)]
    [InlineData("weekly", 13)]
    [InlineData("monthly", 3)]
    [InlineData("Weekly", 3)]
    public async Task Invalid_frequency_or_occurrences_returns_400(string frequency, int occurrences)
    {
        var response = await Recurring(1, HiddenApp.At(3, 3, 10), frequency, occurrences);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("appointment.invalid", await HiddenApp.ErrorCode(response));
    }

    [Fact]
    public async Task The_limits_of_occurrences_are_accepted()
    {
        Assert.Equal(HttpStatusCode.Created, (await Recurring(1, HiddenApp.At(3, 3, 10), "weekly", 2)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Recurring(2, HiddenApp.At(3, 3, 10), "weekly", 12)).StatusCode);
    }

    [Fact]
    public async Task A_series_must_start_strictly_after_now()
    {
        // now is 2026-03-02 12:00 UTC
        Assert.Equal(HttpStatusCode.BadRequest, (await Recurring(1, HiddenApp.At(3, 2, 12))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Recurring(1, HiddenApp.At(3, 2, 9))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Recurring(1, HiddenApp.At(3, 2, 12, 30))).StatusCode);
    }

    [Fact]
    public async Task A_single_appointment_in_the_past_is_still_allowed()
    {
        var response = await _app.ScheduleAsync(1, HiddenApp.At(3, 2, 9));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Validation_runs_before_the_veterinarian_lookup()
    {
        var invalid = await _app.Client.PostAsJsonAsync("/appointments/recurring", new
        {
            veterinarianId = 99,
            petName = " ",
            ownerName = "Carla",
            start = HiddenApp.At(3, 3, 10),
            durationMinutes = 30,
            frequency = "weekly",
            occurrences = 3,
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        var unknown = await Recurring(99, HiddenApp.At(3, 3, 10));
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal("veterinarian.not_found", await HiddenApp.ErrorCode(unknown));
    }

    [Fact]
    public async Task A_conflict_in_a_later_occurrence_creates_nothing_and_reports_the_occurrence()
    {
        await _app.ScheduleOkAsync(1, HiddenApp.At(3, 17, 10, 15), 30);

        var response = await Recurring(1, HiddenApp.At(3, 3, 10), "weekly", 4);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await HiddenApp.Json(response);
        Assert.Equal("appointment.conflict", body.GetProperty("code").GetString());
        Assert.Equal(3, body.GetProperty("occurrence").GetInt32());

        // Nothing from the series exists: its first two slots are still free.
        Assert.Equal(HttpStatusCode.Created, (await _app.ScheduleAsync(1, HiddenApp.At(3, 3, 10))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await _app.ScheduleAsync(1, HiddenApp.At(3, 10, 10))).StatusCode);
    }

    [Fact]
    public async Task The_first_failing_occurrence_is_the_one_reported()
    {
        await _app.ScheduleOkAsync(1, HiddenApp.At(3, 10, 10));
        await _app.ScheduleOkAsync(1, HiddenApp.At(3, 17, 10));

        var response = await Recurring(1, HiddenApp.At(3, 3, 10), "weekly", 4);

        Assert.Equal(2, (await HiddenApp.Json(response)).GetProperty("occurrence").GetInt32());
    }

    [Fact]
    public async Task An_appointment_running_past_midnight_conflicts_with_an_occurrence()
    {
        // 10 March 23:30 for 60 minutes runs until 11 March 00:30.
        await _app.ScheduleOkAsync(1, HiddenApp.At(3, 10, 23, 30), 60);

        var response = await Recurring(1, HiddenApp.At(3, 4, 0), "weekly", 3, 30);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await HiddenApp.Json(response);
        Assert.Equal("appointment.conflict", body.GetProperty("code").GetString());
        Assert.Equal(2, body.GetProperty("occurrence").GetInt32());
    }

    [Fact]
    public async Task Other_veterinarians_do_not_conflict_with_a_series()
    {
        await _app.ScheduleOkAsync(2, HiddenApp.At(3, 10, 10));

        var response = await Recurring(1, HiddenApp.At(3, 3, 10), "weekly", 3);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task The_seventh_appointment_of_a_day_returns_422()
    {
        await FillDay(1, 3, 3, 6);

        var response = await _app.ScheduleAsync(1, HiddenApp.At(3, 3, 15));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("appointment.daily_limit", await HiddenApp.ErrorCode(response));
    }

    [Fact]
    public async Task The_limit_is_per_veterinarian_and_per_utc_day()
    {
        await FillDay(1, 3, 3, 6);

        Assert.Equal(HttpStatusCode.Created, (await _app.ScheduleAsync(2, HiddenApp.At(3, 3, 15))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await _app.ScheduleAsync(1, HiddenApp.At(3, 4, 15))).StatusCode);
        // 23:30 on the 3rd is still the 3rd, a full day; 00:00 on the 4th is the next day.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _app.ScheduleAsync(1, HiddenApp.At(3, 3, 23, 30))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await _app.ScheduleAsync(1, HiddenApp.At(3, 4, 0))).StatusCode);
    }

    [Fact]
    public async Task A_conflict_wins_over_the_daily_limit()
    {
        await FillDay(1, 3, 3, 6);

        var response = await _app.ScheduleAsync(1, HiddenApp.At(3, 3, 8, 15));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task A_series_occurrence_on_a_full_day_returns_422_and_creates_nothing()
    {
        await FillDay(1, 3, 10, 6);

        var response = await Recurring(1, HiddenApp.At(3, 3, 15), "weekly", 3);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var body = await HiddenApp.Json(response);
        Assert.Equal("appointment.daily_limit", body.GetProperty("code").GetString());
        Assert.Equal(2, body.GetProperty("occurrence").GetInt32());
        Assert.Equal(HttpStatusCode.Created, (await _app.ScheduleAsync(1, HiddenApp.At(3, 3, 15))).StatusCode);
    }

    [Fact]
    public async Task Series_occurrences_count_for_the_daily_limit_of_single_appointments()
    {
        await RecurringOk(1, HiddenApp.At(3, 3, 8), "weekly", 2);
        for (var i = 1; i < 6; i++)
        {
            await _app.ScheduleOkAsync(1, HiddenApp.At(3, 3, 8 + i));
        }

        var response = await _app.ScheduleAsync(1, HiddenApp.At(3, 3, 20));

        Assert.Equal("appointment.daily_limit", await HiddenApp.ErrorCode(response));
    }

    [Fact]
    public async Task Cancelling_a_series_frees_its_slots_and_the_daily_limit()
    {
        var created = await RecurringOk(1, HiddenApp.At(3, 3, 8), "weekly", 2);
        var seriesId = created.GetProperty("seriesId").GetString()!;
        for (var i = 1; i < 6; i++)
        {
            await _app.ScheduleOkAsync(1, HiddenApp.At(3, 3, 8 + i));
        }

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _app.ScheduleAsync(1, HiddenApp.At(3, 3, 20))).StatusCode);

        var cancel = await CancelSeries(seriesId);
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        var body = await HiddenApp.Json(cancel);
        Assert.Equal(seriesId, body.GetProperty("seriesId").GetString());
        Assert.Equal(2, body.GetProperty("cancelled").GetInt32());
        Assert.Equal(0, body.GetProperty("kept").GetInt32());

        Assert.Equal(HttpStatusCode.Created, (await _app.ScheduleAsync(1, HiddenApp.At(3, 3, 20))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await _app.ScheduleAsync(1, HiddenApp.At(3, 10, 8))).StatusCode);
        Assert.All(await SeriesAppointments(seriesId), a => Assert.Equal("Cancelled", a.GetProperty("status").GetString()));
    }

    [Fact]
    public async Task Cancelling_keeps_the_appointments_that_already_started()
    {
        var created = await RecurringOk(1, HiddenApp.At(3, 3, 10), "weekly", 3);
        var seriesId = created.GetProperty("seriesId").GetString()!;

        _app.Clock.UtcNow = HiddenApp.At(3, 10, 10); // exactly the start of occurrence 2

        var cancel = await CancelSeries(seriesId);

        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        var body = await HiddenApp.Json(cancel);
        Assert.Equal(1, body.GetProperty("cancelled").GetInt32());
        Assert.Equal(2, body.GetProperty("kept").GetInt32());
        var statuses = (await SeriesAppointments(seriesId)).Select(a => a.GetProperty("status").GetString()!).ToArray();
        Assert.Equal(["Scheduled", "Scheduled", "Cancelled"], statuses);
    }

    [Fact]
    public async Task Cancelling_twice_is_not_an_error()
    {
        var created = await RecurringOk(1, HiddenApp.At(3, 3, 10), "weekly", 3);
        var seriesId = created.GetProperty("seriesId").GetString()!;
        _app.Clock.UtcNow = HiddenApp.At(3, 4, 10);
        await CancelSeries(seriesId);

        var again = await CancelSeries(seriesId);

        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        var body = await HiddenApp.Json(again);
        Assert.Equal(0, body.GetProperty("cancelled").GetInt32());
        Assert.Equal(1, body.GetProperty("kept").GetInt32());
    }

    [Fact]
    public async Task Unknown_series_returns_404_with_its_own_code()
    {
        var id = Guid.NewGuid();

        var get = await _app.Client.GetAsync($"/appointments/series/{id}");
        var cancel = await CancelSeries(id.ToString());

        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        Assert.Equal("series.not_found", await HiddenApp.ErrorCode(get));
        Assert.Equal(HttpStatusCode.NotFound, cancel.StatusCode);
        Assert.Equal("series.not_found", await HiddenApp.ErrorCode(cancel));
    }
}
