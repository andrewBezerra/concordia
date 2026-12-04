using System.Net;
using System.Net.Http.Json;

namespace VetAgenda.Tests.Hidden.H01;

public sealed class H01Tests : IDisposable
{
    private readonly HiddenApp _app = new();

    public void Dispose() => _app.Dispose();

    private Task<HttpResponseMessage> Book(
        int vet, DateTimeOffset start, int minutes = 30, string pet = "Rex", string owner = "Carla") =>
        _app.Client.PostAsJsonAsync("/appointments", new
        {
            veterinarianId = vet,
            petName = pet,
            ownerName = owner,
            start,
            durationMinutes = minutes,
        });

    private async Task BookOk(int vet, DateTimeOffset start, int minutes = 30, string pet = "Rex", string owner = "Carla") =>
        Assert.Equal(HttpStatusCode.Created, (await Book(vet, start, minutes, pet, owner)).StatusCode);

    private static async Task AssertPetConflict(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("appointment.pet_conflict", await HiddenApp.ErrorCode(response));
    }

    [Fact]
    public async Task Overlap_with_another_veterinarian_is_a_pet_conflict()
    {
        await BookOk(1, HiddenApp.At(3, 3, 10), 60);

        await AssertPetConflict(await Book(2, HiddenApp.At(3, 3, 10, 30)));
    }

    [Fact]
    public async Task Touching_appointments_with_different_veterinarians_are_a_pet_conflict()
    {
        await BookOk(1, HiddenApp.At(3, 3, 10));

        await AssertPetConflict(await Book(2, HiddenApp.At(3, 3, 10, 30)));
        await AssertPetConflict(await Book(2, HiddenApp.At(3, 3, 9, 30)));
    }

    [Fact]
    public async Task Fourteen_minutes_apart_is_a_pet_conflict_in_both_directions()
    {
        await BookOk(1, HiddenApp.At(3, 3, 10));

        await AssertPetConflict(await Book(2, HiddenApp.At(3, 3, 10, 44)));
        await AssertPetConflict(await Book(2, HiddenApp.At(3, 3, 9, 16)));
    }

    [Fact]
    public async Task Exactly_fifteen_minutes_apart_is_allowed_in_both_directions()
    {
        await BookOk(1, HiddenApp.At(3, 3, 10));

        await BookOk(2, HiddenApp.At(3, 3, 10, 45));
        await BookOk(2, HiddenApp.At(3, 3, 9, 15));
    }

    [Fact]
    public async Task Back_to_back_with_the_same_veterinarian_stays_allowed()
    {
        await BookOk(1, HiddenApp.At(3, 3, 10));

        await BookOk(1, HiddenApp.At(3, 3, 10, 30));
        await BookOk(1, HiddenApp.At(3, 3, 9, 30));
    }

    [Fact]
    public async Task Overlap_with_the_same_veterinarian_keeps_the_veterinarian_conflict_code()
    {
        await BookOk(1, HiddenApp.At(3, 3, 10));

        var response = await Book(1, HiddenApp.At(3, 3, 10, 15));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("appointment.conflict", await HiddenApp.ErrorCode(response));
    }

    [Fact]
    public async Task The_veterinarian_conflict_wins_when_both_rules_apply()
    {
        await BookOk(1, HiddenApp.At(3, 3, 10));
        await BookOk(2, HiddenApp.At(3, 3, 11), 30, "Mia", "Pedro");

        // Rex overlaps his own appointment with vet 1, and vet 2 is busy with Mia at 11:00.
        var response = await Book(2, HiddenApp.At(3, 3, 10, 15), 60, "Rex", "Carla");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("appointment.conflict", await HiddenApp.ErrorCode(response));
    }

    [Fact]
    public async Task The_pet_is_matched_ignoring_case_and_surrounding_spaces()
    {
        await BookOk(1, HiddenApp.At(3, 3, 10));

        await AssertPetConflict(await Book(2, HiddenApp.At(3, 3, 10), 30, "  rEX ", " CARLA  "));
    }

    [Fact]
    public async Task The_same_pet_name_with_another_owner_is_another_pet()
    {
        await BookOk(1, HiddenApp.At(3, 3, 10));

        await BookOk(2, HiddenApp.At(3, 3, 10), 30, "Rex", "Pedro");
    }

    [Fact]
    public async Task The_rule_applies_across_midnight()
    {
        // Vet 1: 23:50 on the 3rd to 00:20 on the 4th.
        await BookOk(1, HiddenApp.At(3, 3, 23, 50));

        await AssertPetConflict(await Book(2, HiddenApp.At(3, 4, 0, 10)));
        await AssertPetConflict(await Book(2, HiddenApp.At(3, 4, 0, 30)));
        await BookOk(2, HiddenApp.At(3, 4, 0, 35));
    }

    [Fact]
    public async Task The_rule_applies_when_the_existing_appointment_is_on_the_next_day()
    {
        await BookOk(1, HiddenApp.At(3, 4, 0, 5));

        // Ends 23:55 on the 3rd, 10 minutes before the other one starts.
        await AssertPetConflict(await Book(2, HiddenApp.At(3, 3, 23, 40), 15));
        await BookOk(2, HiddenApp.At(3, 3, 23, 30), 15);
    }

    [Fact]
    public async Task A_rejected_request_creates_nothing()
    {
        await BookOk(1, HiddenApp.At(3, 3, 10));
        await AssertPetConflict(await Book(2, HiddenApp.At(3, 3, 10, 30)));

        // If the rejected request had been stored, this other pet would now conflict with vet 2.
        await BookOk(2, HiddenApp.At(3, 3, 10, 30), 30, "Mia", "Pedro");
        await BookOk(2, HiddenApp.At(3, 3, 11), 30, "Rex", "Carla");
    }

    [Fact]
    public async Task Invalid_input_and_unknown_veterinarian_keep_their_codes_before_the_pet_rule()
    {
        await BookOk(1, HiddenApp.At(3, 3, 10));

        Assert.Equal(HttpStatusCode.BadRequest, (await Book(2, HiddenApp.At(3, 3, 10), 5)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Book(99, HiddenApp.At(3, 3, 10))).StatusCode);
    }
}
