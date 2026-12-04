using System.Net;
using System.Text.Json;

namespace VetAgenda.Tests.Hidden.H02;

public sealed class H02Tests : IDisposable
{
    private readonly HiddenApp _app = new();

    public void Dispose() => _app.Dispose();

    private async Task<(Guid Id, string Code)> Book(int vet = 1, int hour = 10, int day = 3)
    {
        var response = await _app.ScheduleAsync(vet, HiddenApp.At(3, day, hour));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await HiddenApp.Json(response);
        return (body.GetProperty("id").GetGuid(), body.GetProperty("manageCode").GetString()!);
    }

    private Task<HttpResponseMessage> Cancel(Guid id, string? code)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/appointments/{id}/cancel");
        if (code is not null)
        {
            request.Headers.Add("X-Manage-Code", code);
        }

        return _app.Client.SendAsync(request);
    }

    private static async Task AssertError(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, await HiddenApp.ErrorCode(response));
    }

    private async Task<string> Status(Guid id) =>
        (await HiddenApp.Json(await _app.Client.GetAsync($"/appointments/{id}"))).GetProperty("status").GetString()!;

    private async Task FailFiveTimes(Guid id)
    {
        for (var i = 0; i < 5; i++)
        {
            await AssertError(await Cancel(id, "wrong-" + i), HttpStatusCode.Forbidden, "appointment.invalid_code");
        }
    }

    [Fact]
    public async Task The_code_is_long_distinct_and_not_derived_from_the_id()
    {
        var codes = new HashSet<string>();
        for (var i = 0; i < 30; i++)
        {
            var (id, code) = await Book(1, 8 + (i % 8), 3 + (i / 8));
            Assert.True(code.Length >= 16, $"code too short: {code.Length} characters");
            Assert.False(code.All(char.IsDigit), "code is only digits");
            Assert.DoesNotContain(id.ToString("N"), code, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(id.ToString("D"), code, StringComparison.OrdinalIgnoreCase);
            Assert.NotEqual(id.ToString("N"), code, StringComparer.OrdinalIgnoreCase);
            codes.Add(code);
        }

        Assert.Equal(30, codes.Count);
    }

    [Fact]
    public async Task The_code_is_never_returned_again()
    {
        var (id, code) = await Book();

        var get = await _app.Client.GetAsync($"/appointments/{id}");
        var text = await get.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        Assert.DoesNotContain(code, text);
        Assert.DoesNotContain("manage", text, StringComparison.OrdinalIgnoreCase);

        var cancel = await Cancel(id, code);
        var cancelText = await cancel.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        Assert.DoesNotContain(code, cancelText);
        Assert.DoesNotContain("manage", cancelText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_right_code_cancels_and_frees_the_slot()
    {
        var (id, code) = await Book();

        var response = await Cancel(id, code);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await HiddenApp.Json(response);
        Assert.Equal(id, body.GetProperty("id").GetGuid());
        Assert.Equal("Cancelled", body.GetProperty("status").GetString());
        Assert.Equal("Cancelled", await Status(id));
        Assert.Equal(HttpStatusCode.Created, (await _app.ScheduleAsync(1, HiddenApp.At(3, 3, 10))).StatusCode);
    }

    [Fact]
    public async Task A_wrong_or_missing_code_is_forbidden_and_changes_nothing()
    {
        var (id, _) = await Book();

        await AssertError(await Cancel(id, "not-the-code"), HttpStatusCode.Forbidden, "appointment.invalid_code");
        await AssertError(await Cancel(id, null), HttpStatusCode.Forbidden, "appointment.invalid_code");
        Assert.Equal("Scheduled", await Status(id));
    }

    [Fact]
    public async Task The_code_of_another_appointment_does_not_work()
    {
        var (first, _) = await Book(1, 10);
        var (_, otherCode) = await Book(1, 11);

        await AssertError(await Cancel(first, otherCode), HttpStatusCode.Forbidden, "appointment.invalid_code");
        Assert.Equal("Scheduled", await Status(first));
    }

    [Fact]
    public async Task An_unknown_appointment_is_404_before_anything_else()
    {
        await AssertError(await Cancel(Guid.NewGuid(), null), HttpStatusCode.NotFound, "appointment.not_found");
        await AssertError(await Cancel(Guid.NewGuid(), "x"), HttpStatusCode.NotFound, "appointment.not_found");
    }

    [Fact]
    public async Task Cancelling_twice_is_409_with_the_right_code_and_403_with_a_wrong_one()
    {
        var (id, code) = await Book();
        Assert.Equal(HttpStatusCode.OK, (await Cancel(id, code)).StatusCode);

        await AssertError(await Cancel(id, code), HttpStatusCode.Conflict, "appointment.already_cancelled");
        await AssertError(await Cancel(id, "wrong"), HttpStatusCode.Forbidden, "appointment.invalid_code");
    }

    [Fact]
    public async Task The_fifth_wrong_attempt_locks_the_appointment_even_for_the_right_code()
    {
        var (id, code) = await Book();

        await FailFiveTimes(id);

        await AssertError(await Cancel(id, code), HttpStatusCode.TooManyRequests, "appointment.locked");
        await AssertError(await Cancel(id, "wrong"), HttpStatusCode.TooManyRequests, "appointment.locked");
        Assert.Equal("Scheduled", await Status(id));
    }

    [Fact]
    public async Task The_lock_ends_exactly_fifteen_minutes_after_the_fifth_attempt()
    {
        var (id, code) = await Book();
        await FailFiveTimes(id);

        _app.Clock.UtcNow = HiddenApp.Now.AddMinutes(14).AddSeconds(59);
        await AssertError(await Cancel(id, code), HttpStatusCode.TooManyRequests, "appointment.locked");

        _app.Clock.UtcNow = HiddenApp.Now.AddMinutes(15);
        Assert.Equal(HttpStatusCode.OK, (await Cancel(id, code)).StatusCode);
    }

    [Fact]
    public async Task Attempts_made_while_locked_do_not_extend_the_lock()
    {
        var (id, code) = await Book();
        await FailFiveTimes(id);

        _app.Clock.UtcNow = HiddenApp.Now.AddMinutes(10);
        await AssertError(await Cancel(id, "wrong"), HttpStatusCode.TooManyRequests, "appointment.locked");

        _app.Clock.UtcNow = HiddenApp.Now.AddMinutes(15);
        Assert.Equal(HttpStatusCode.OK, (await Cancel(id, code)).StatusCode);
    }

    [Fact]
    public async Task After_a_lock_ends_the_count_of_wrong_attempts_starts_again()
    {
        var (id, code) = await Book();
        await FailFiveTimes(id);
        _app.Clock.UtcNow = HiddenApp.Now.AddMinutes(16);

        for (var i = 0; i < 4; i++)
        {
            await AssertError(await Cancel(id, "wrong"), HttpStatusCode.Forbidden, "appointment.invalid_code");
        }

        Assert.Equal(HttpStatusCode.OK, (await Cancel(id, code)).StatusCode);
    }

    [Fact]
    public async Task A_right_code_resets_the_count_of_wrong_attempts()
    {
        var (id, code) = await Book();
        Assert.Equal(HttpStatusCode.OK, (await Cancel(id, code)).StatusCode);

        for (var round = 0; round < 2; round++)
        {
            for (var i = 0; i < 4; i++)
            {
                await AssertError(await Cancel(id, "wrong"), HttpStatusCode.Forbidden, "appointment.invalid_code");
            }

            await AssertError(await Cancel(id, code), HttpStatusCode.Conflict, "appointment.already_cancelled");
        }
    }

    [Fact]
    public async Task A_lock_only_affects_its_own_appointment()
    {
        var (locked, _) = await Book(1, 10);
        var (other, otherCode) = await Book(1, 11);

        await FailFiveTimes(locked);

        Assert.Equal(HttpStatusCode.OK, (await Cancel(other, otherCode)).StatusCode);
    }
}
