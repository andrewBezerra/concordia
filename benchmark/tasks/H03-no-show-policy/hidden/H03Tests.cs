using System.Net;
using System.Net.Http.Json;

namespace VetAgenda.Tests.Hidden.H03;

public sealed class H03Tests : IDisposable
{
    // The clock starts on Monday 2 March 2026, 12:00 UTC; tests that need a long history move it.
    private readonly HiddenApp _app = new();

    public void Dispose() => _app.Dispose();

    private Task<HttpResponseMessage> Book(
        DateTimeOffset start, string owner = "Carla", string pet = "Rex", int vet = 1, int minutes = 30) =>
        _app.Client.PostAsJsonAsync("/appointments", new
        {
            veterinarianId = vet,
            petName = pet,
            ownerName = owner,
            start,
            durationMinutes = minutes,
        });

    private async Task<Guid> BookOk(DateTimeOffset start, string owner = "Carla", string pet = "Rex", int vet = 1)
    {
        var response = await Book(start, owner, pet, vet);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await HiddenApp.Json(response)).GetProperty("id").GetGuid();
    }

    private Task<HttpResponseMessage> NoShow(Guid id) => _app.Client.PostAsync($"/appointments/{id}/no-show", null);

    private async Task MissOk(DateTimeOffset start, string owner = "Carla", string pet = "Rex", int vet = 1)
    {
        var id = await BookOk(start, owner, pet, vet);
        Assert.Equal(HttpStatusCode.OK, (await NoShow(id)).StatusCode);
    }

    private static async Task AssertBlocked(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("owner.blocked", await HiddenApp.ErrorCode(response));
    }

    private DateTimeOffset Ago(int days, int hours = 0) => _app.Clock.UtcNow.AddDays(-days).AddHours(-hours);

    [Fact]
    public async Task A_finished_appointment_becomes_a_no_show()
    {
        var id = await BookOk(Ago(1));

        var response = await NoShow(id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await HiddenApp.Json(response);
        Assert.Equal(id, body.GetProperty("id").GetGuid());
        Assert.Equal("NoShow", body.GetProperty("status").GetString());
        var get = await HiddenApp.Json(await _app.Client.GetAsync($"/appointments/{id}"));
        Assert.Equal("NoShow", get.GetProperty("status").GetString());
    }

    [Fact]
    public async Task An_unknown_appointment_is_404()
    {
        var response = await NoShow(Guid.NewGuid());

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("appointment.not_found", await HiddenApp.ErrorCode(response));
    }

    [Fact]
    public async Task Marking_twice_is_409()
    {
        var id = await BookOk(Ago(1));
        await NoShow(id);

        var response = await NoShow(id);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("appointment.not_scheduled", await HiddenApp.ErrorCode(response));
    }

    [Fact]
    public async Task An_appointment_that_has_not_ended_is_422_but_one_ending_now_is_allowed()
    {
        var running = await BookOk(_app.Clock.UtcNow.AddMinutes(-10));
        var endsNow = await BookOk(_app.Clock.UtcNow.AddMinutes(-30), vet: 2);
        var future = await BookOk(_app.Clock.UtcNow.AddMinutes(1), vet: 2);

        var early = await NoShow(running);
        Assert.Equal((HttpStatusCode)422, early.StatusCode);
        Assert.Equal("appointment.not_finished", await HiddenApp.ErrorCode(early));
        Assert.Equal((HttpStatusCode)422, (await NoShow(future)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await NoShow(endsNow)).StatusCode);
    }

    [Fact]
    public async Task Two_no_shows_do_not_block_but_the_third_does()
    {
        await MissOk(Ago(5));
        await MissOk(Ago(4));

        Assert.Equal(HttpStatusCode.Created, (await Book(_app.Clock.UtcNow.AddDays(1))).StatusCode);

        await MissOk(Ago(3));
        await AssertBlocked(await Book(_app.Clock.UtcNow.AddDays(2)));
    }

    [Fact]
    public async Task A_blocked_booking_creates_nothing()
    {
        await MissOk(Ago(5));
        await MissOk(Ago(4));
        await MissOk(Ago(3));
        var slot = _app.Clock.UtcNow.AddDays(1);

        await AssertBlocked(await Book(slot));

        Assert.Equal(HttpStatusCode.Created, (await Book(slot, owner: "Pedro")).StatusCode);
    }

    [Fact]
    public async Task All_pets_of_an_owner_count_together_and_the_owner_name_is_matched_loosely()
    {
        await MissOk(Ago(5), "Carla", "Rex");
        await MissOk(Ago(4), "  CARLA ", "Mia");
        await MissOk(Ago(3), "carla", "Bolt", vet: 2);

        await AssertBlocked(await Book(_app.Clock.UtcNow.AddDays(1), owner: "Carla ", pet: "Nina"));
        await AssertBlocked(await Book(_app.Clock.UtcNow.AddDays(1), owner: "cARLA", pet: "Rex"));
    }

    [Fact]
    public async Task Other_owners_are_not_blocked()
    {
        await MissOk(Ago(5));
        await MissOk(Ago(4));
        await MissOk(Ago(3));

        Assert.Equal(HttpStatusCode.Created, (await Book(_app.Clock.UtcNow.AddDays(1), owner: "Carlos")).StatusCode);
    }

    [Fact]
    public async Task A_no_show_that_started_exactly_sixty_days_ago_still_counts()
    {
        _app.Clock.UtcNow = HiddenApp.At(6, 1, 12);
        await MissOk(Ago(60));
        await MissOk(Ago(10));
        await MissOk(Ago(5));

        await AssertBlocked(await Book(_app.Clock.UtcNow.AddDays(1)));
    }

    [Fact]
    public async Task A_no_show_older_than_sixty_days_does_not_count()
    {
        _app.Clock.UtcNow = HiddenApp.At(6, 1, 12);
        await MissOk(Ago(60).AddMinutes(-1));
        await MissOk(Ago(10));
        await MissOk(Ago(5));

        Assert.Equal(HttpStatusCode.Created, (await Book(_app.Clock.UtcNow.AddDays(1))).StatusCode);
    }

    [Fact]
    public async Task The_block_ends_by_itself_when_the_oldest_no_show_leaves_the_window()
    {
        _app.Clock.UtcNow = HiddenApp.At(6, 1, 12);
        await MissOk(Ago(60));
        await MissOk(Ago(10));
        await MissOk(Ago(5));
        await AssertBlocked(await Book(_app.Clock.UtcNow.AddDays(1)));

        _app.Clock.UtcNow = _app.Clock.UtcNow.AddMinutes(1);

        Assert.Equal(HttpStatusCode.Created, (await Book(_app.Clock.UtcNow.AddDays(1))).StatusCode);
    }

    [Fact]
    public async Task Validation_comes_before_the_block_and_the_block_before_the_veterinarian_lookup()
    {
        await MissOk(Ago(5));
        await MissOk(Ago(4));
        await MissOk(Ago(3));
        var slot = _app.Clock.UtcNow.AddDays(1);

        Assert.Equal(HttpStatusCode.BadRequest, (await Book(slot, minutes: 5)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Book(slot, pet: " ")).StatusCode);
        await AssertBlocked(await Book(slot, vet: 99));
    }
}
