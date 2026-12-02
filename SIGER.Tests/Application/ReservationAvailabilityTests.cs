using Moq;
using SIGER.Application.DTOs.Reservations;
using SIGER.Application.Exceptions;
using SIGER.Application.Services;

namespace SIGER.Tests.Application;

public class ReservationAvailabilityTests
{
    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.Parse("2026-10-05T17:00:00Z");
    }
    private static GuestReservationService Service(GuestFixture g) => new(g.F.Reservations.Object,
        g.F.Tables.Object, g.F.Orders.Object, g.Tokens, g.F.Work.Object, new FixedClock());
    private static ReservationAvailabilityRequestDto Request(int people = 2, int day = 6) => new()
    { Date = new DateOnly(2026, 10, day), NumberOfPeople = people };

    [Fact]
    public async Task Available_slots_use_Dominican_offset_and_one_read_only_window()
    {
        var g = new GuestFixture();
        var result = await Service(g).GetAvailabilityAsync(Request());
        Assert.True(result.IsSuccess); Assert.Equal(13, result.Value!.Count); Assert.All(result.Value, s => Assert.True(s.Available));
        g.F.Reservations.Verify(x => x.GetBlockingIntervalsAsync(It.Is<IReadOnlyCollection<long>>(ids => ids.SequenceEqual(new[] { 4L })),
            It.Is<DateTimeOffset>(start => start.Offset == TimeSpan.Zero && start == DateTimeOffset.Parse("2026-10-06T16:00:00Z")),
            It.Is<DateTimeOffset>(end => end.Offset == TimeSpan.Zero && end == DateTimeOffset.Parse("2026-10-07T03:30:00Z")),
            null, It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal("12:00", result.Value[0].Time); Assert.Equal("21:30", result.Value[^1].Time);
        g.F.NoSave(); g.F.Tables.Verify(x => x.GetByIdForUpdateAsync(It.IsAny<long>(), It.IsAny<CancellationToken>()), Times.Never);
        g.F.Tables.Verify(x => x.GetByIdAsync(4, It.IsAny<CancellationToken>()), Times.Never);
        g.F.Reservations.Verify(x => x.HasOverlapAsync(It.IsAny<long>(), It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset>(),
            It.IsAny<long?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task People_date_and_past_slots_change_availability()
    {
        var g = new GuestFixture(); var service = Service(g);
        g.F.Tables.Setup(x => x.GetReservationCandidateIdsAsync(5, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        g.F.Reservations.Setup(x => x.GetBlockingIntervalsAsync(It.IsAny<IReadOnlyCollection<long>>(),
                DateTimeOffset.Parse("2026-10-06T16:00:00Z"), It.IsAny<DateTimeOffset>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync([(4L, DateTimeOffset.Parse("2026-10-06T16:00:00Z"), DateTimeOffset.Parse("2026-10-07T03:30:00Z"))]);
        Assert.All((await service.GetAvailabilityAsync(Request())).Value!, s => Assert.False(s.Available));
        Assert.All((await service.GetAvailabilityAsync(Request(day: 7))).Value!, s => Assert.True(s.Available));
        Assert.All((await service.GetAvailabilityAsync(Request(people: 5, day: 7))).Value!, s => Assert.False(s.Available));
        var today = (await service.GetAvailabilityAsync(Request(day: 5))).Value!;
        Assert.False(today.Single(s => s.Time == "13:00").Available);
        Assert.True(today.Single(s => s.Time == "13:30").Available);
    }

    [Fact]
    public async Task Own_reservation_is_excluded_only_with_its_valid_credential()
    {
        var g = new GuestFixture(); g.Reservation.AccessTokenExpiresAt = DateTimeOffset.Parse("2026-11-01T00:00:00Z");
        var request = Request(); request.ReservationId = 10;
        await Assert.ThrowsAsync<UnauthorizedException>(() => Service(g).GetAvailabilityAsync(request));
        await Assert.ThrowsAsync<UnauthorizedException>(() => Service(g).GetAvailabilityAsync(request, "wrong"));
        Assert.True((await Service(g).GetAvailabilityAsync(request, g.Credential)).IsSuccess);
        g.F.Reservations.Verify(x => x.GetBlockingIntervalsAsync(It.IsAny<IReadOnlyCollection<long>>(),
            It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset>(), 10, It.IsAny<CancellationToken>()), Times.Once);
        g.F.NoSave();
    }

    [Fact]
    public async Task Today_uses_Dominican_date_and_accepts_day_30_only()
    {
        var g = new GuestFixture(); var query = Request(); query.Date = new DateOnly(2026, 11, 4);
        Assert.True((await Service(g).GetAvailabilityAsync(query)).IsSuccess);
        query.Date = query.Date.Value.AddDays(1); Assert.True((await Service(g).GetAvailabilityAsync(query)).IsFailure);
        query.Date = null; Assert.True((await Service(g).GetAvailabilityAsync(query)).IsFailure);
    }
}
