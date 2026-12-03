using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using SIGER.Application.DTOs.Reservations;
using SIGER.Application.Interfaces.Services;
using SIGER.Tests.Application;

namespace SIGER.Tests.API;

public class PublicReservationSecurityTests
{
    [Fact]
    public async Task Availability_is_public_read_only_uncached_and_returns_only_times_and_booleans()
    {
        var g = new GuestFixture(); using var f = RealGuestApi(g); using var c = f.Client();
        var day = DateTimeOffset.UtcNow.AddDays(2).ToString("yyyy-MM-dd");
        var response = await c.GetAsync($"/api/v1/public/reservations/availability?date={day}&numberOfPeople=2");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode); Assert.True(response.Headers.CacheControl!.NoStore);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(13, json.RootElement.GetArrayLength());
        foreach (var slot in json.RootElement.EnumerateArray())
            Assert.Equal(new[] { "time", "available" }, slot.EnumerateObject().Select(p => p.Name));
        g.F.NoSave();
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync($"/api/v1/public/reservations/availability?date={day}&numberOfPeople=2&reservationId=10")).StatusCode);
    }

    [Theory]
    [InlineData("numberOfPeople=2")]
    [InlineData("date=invalid&numberOfPeople=2")]
    public async Task Availability_rejects_invalid_queries(string query)
    {
        using var f = RealGuestApi(new GuestFixture()); using var c = f.Client();
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/v1/public/reservations/availability?" + query)).StatusCode);
    }

    [Theory]
    [InlineData("telefono")]
    [InlineData("correo")]
    [InlineData("vencida")]
    [InlineData("dia-31")]
    [InlineData("fuera-de-horario")]
    [InlineData("segundos")]
    [InlineData("13-personas")]
    public async Task Public_create_and_edit_reject_the_same_invalid_values(string scenario)
    {
        var guest = new GuestFixture(); using var f = RealGuestApi(guest); using var c = f.Client();
        c.DefaultRequestHeaders.Add("X-Reservation-Token", guest.Credential);
        var body = guest.Request;
        if (scenario == "telefono") body.Phone = "80955501AB";
        if (scenario == "correo") body.Email = "ana@restaurante";
        if (scenario == "vencida") body.ReservationDateTime = GuestFixture.NoonInSantoDomingo(-1);
        if (scenario == "dia-31") body.ReservationDateTime = GuestFixture.NoonInSantoDomingo(31);
        if (scenario == "fuera-de-horario") body.ReservationDateTime = GuestFixture.NoonInSantoDomingo(1).AddMinutes(-30);
        if (scenario == "segundos") body.ReservationDateTime = body.ReservationDateTime.AddSeconds(1);
        if (scenario == "13-personas") body.NumberOfPeople = 13;
        const string route = "/api/v1/public/reservations";
        var patch = new { body.Phone, body.Email, body.ReservationDateTime, body.NumberOfPeople };
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync(route, body)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PatchAsJsonAsync(route + "/10", patch)).StatusCode);
        if (scenario is "dia-31" or "13-personas")
        {
            var day = body.ReservationDateTime.ToOffset(TimeSpan.FromHours(-4)).ToString("yyyy-MM-dd");
            Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync(
                $"{route}/availability?date={day}&numberOfPeople={body.NumberOfPeople}")).StatusCode);
        }
        guest.F.NoSave();
    }

    [Fact]
    public async Task Last_evening_slot_on_day_30_is_accepted_even_when_UTC_is_day_31()
    {
        var guest = new GuestFixture(); using var f = RealGuestApi(guest); using var c = f.Client();
        var body = guest.Request;
        body.ReservationDateTime = GuestFixture.NoonInSantoDomingo(30).AddHours(9.5);
        Assert.Equal(HttpStatusCode.Created, (await c.PostAsJsonAsync("/api/v1/public/reservations", body)).StatusCode);
    }

    [Fact]
    public async Task Patch_is_partial_requires_own_token_and_returns_no_secrets()
    {
        var g = new GuestFixture(); using var f = RealGuestApi(g); using var c = f.Client();
        c.DefaultRequestHeaders.Add("X-Reservation-Token", g.Credential);
        var response = await c.PatchAsJsonAsync("/api/v1/public/reservations/10", new { notes = "Edited", email = (string?)null });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("Edited", json); Assert.Contains("Ana", json);
        Assert.DoesNotContain("token", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(g.Credential, json); Assert.DoesNotContain("tableId", json); Assert.True(response.Headers.CacheControl!.NoStore);
    }

    [Theory]
    [InlineData("missing")] [InlineData("wrong")] [InlineData("other")] [InlineData("expired")]
    public async Task Patch_rejects_missing_wrong_other_and_expired_credentials(string kind)
    {
        var g = new GuestFixture(); using var f = RealGuestApi(g); using var c = f.Client();
        if (kind == "expired") g.Reservation.AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(-1);
        if (kind != "missing") c.DefaultRequestHeaders.Add("X-Reservation-Token", kind == "wrong" ? g.Tokens.Generate() : g.Credential);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PatchAsJsonAsync($"/api/v1/public/reservations/{(kind == "other" ? 11 : 10)}", new { notes = "edit" })).StatusCode);
        g.F.NoSave();
    }

    [Theory]
    [InlineData("Cancelled")]
    public async Task Patch_nonpending_returns_conflict(string status)
    {
        var g = new GuestFixture(); g.Reservation.Status = Enum.Parse<SIGER.Domain.Enums.ReservationStatus>(status);
        using var f = RealGuestApi(g); using var c = f.Client(); c.DefaultRequestHeaders.Add("X-Reservation-Token", g.Credential);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PatchAsJsonAsync("/api/v1/public/reservations/10", new { notes = "edit" })).StatusCode);
        g.F.NoSave();
    }

    private static ApiFactory RealGuestApi(GuestFixture guest) => new()
    {
        ConfigureBackend = services =>
        {
            services.RemoveAll<IGuestReservationService>(); services.AddSingleton<IGuestReservationService>(guest.Guests);
            services.RemoveAll<IPreOrderService>(); services.AddSingleton<IPreOrderService>(guest.Preorders);
        }
    };

    [Fact]
    public async Task Guest_flow_works_without_JWT_and_token_is_only_in_creation_response()
    {
        var guest = new GuestFixture(); using var f = RealGuestApi(guest); using var c = f.Client();
        var response = await c.PostAsJsonAsync("/api/v1/public/reservations", guest.Request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode); Assert.True(response.Headers.CacheControl!.NoStore);
        var created = (await response.Content.ReadFromJsonAsync<GuestReservationCreatedDto>(new JsonSerializerOptions(JsonSerializerDefaults.Web)
            { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } }))!;
        guest.F.Reservations.Setup(x => x.GetByIdAsync(10, It.IsAny<CancellationToken>())).ReturnsAsync(guest.SavedReservation);
        Assert.Equal("Reserva recibida: pendiente", created.Message);
        Assert.DoesNotContain(created.AccessToken, response.Headers.Location!.ToString());
        c.DefaultRequestHeaders.Add("X-Reservation-Token", created.AccessToken);
        var get = await c.GetAsync("/api/v1/public/reservations/10"); Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        Assert.DoesNotContain("token", await get.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
        var pre = await c.PostAsJsonAsync("/api/v1/public/reservations/10/preorder", guest.Items);
        Assert.Equal(HttpStatusCode.Created, pre.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/v1/public/reservations/10/preorder")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync("/api/v1/public/reservations/10/preorder", guest.Items)).StatusCode);
    }

    [Theory]
    [InlineData("GET", "10", false)]
    [InlineData("POST", "11/preorder", true)]
    public async Task Numeric_ID_or_another_guests_token_does_not_grant_access(string method, string suffix, bool header)
    {
        var guest = new GuestFixture(); using var f = RealGuestApi(guest); using var c = f.Client();
        if (header) c.DefaultRequestHeaders.Add("X-Reservation-Token", guest.Credential);
        var path = "/api/v1/public/reservations/" + suffix;
        var response = method == "GET" ? await c.GetAsync(path) : await c.PostAsJsonAsync(path, guest.Items);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode); guest.F.NoSave();
    }

    [Fact]
    public async Task Query_string_token_is_not_accepted()
    {
        var g = new GuestFixture(); using var f = RealGuestApi(g); using var c = f.Client();
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/v1/public/reservations/10?token=" + g.Credential)).StatusCode);
    }

    [Fact]
    public async Task Public_writes_are_rate_limited()
    {
        var guest = new GuestFixture(); using var f = RealGuestApi(guest); using var c = f.Client();
        for (var i = 0; i < 5; i++) Assert.Equal(HttpStatusCode.Created, (await c.PostAsJsonAsync("/api/v1/public/reservations", guest.Request)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await c.PostAsJsonAsync("/api/v1/public/reservations", guest.Request)).StatusCode);
    }

    [Fact]
    public async Task Preorder_ignores_client_total_and_operational_fields()
    {
        var g = new GuestFixture(); using var f = RealGuestApi(g); using var c = f.Client();
        c.DefaultRequestHeaders.Add("X-Reservation-Token", g.Credential);
        var response = await c.PostAsJsonAsync("/api/v1/public/reservations/10/preorder", new
        { total = 0.01m, userId = 1, tableId = 99, status = "Paid", items = new[] { new { productId = 3, quantity = 2, unitPrice = 0.01m } } });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(25m, g.SavedOrder!.Total); Assert.Null(g.SavedOrder.UserId); Assert.Equal(4, g.SavedOrder.TableId);
        Assert.Equal(SIGER.Domain.Enums.OrderStatus.PreOrdered, g.SavedOrder.Status);
    }

    [Theory]
    [InlineData("http://localhost:49338")]
    [InlineData("http://localhost:49338/")]
    public async Task Configured_origin_can_send_reservation_header_but_unknown_origin_is_not_allowed(string configuredOrigin)
    {
        using var f = new ApiFactory { AllowedOrigin = configuredOrigin }; using var c = f.Client();
        foreach (var origin in new[] { "http://localhost:49338", "https://unknown.invalid" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Options, "/api/v1/public/reservations/10");
            request.Headers.Add("Origin", origin); request.Headers.Add("Access-Control-Request-Method", "GET");
            request.Headers.Add("Access-Control-Request-Headers", "X-Reservation-Token");
            var response = await c.SendAsync(request);
            if (origin.Contains("localhost")) Assert.Equal(origin, response.Headers.GetValues("Access-Control-Allow-Origin").Single());
            else Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
        }
    }
}
