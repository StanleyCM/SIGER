using Microsoft.EntityFrameworkCore;
using SIGER.Application.Base;
using SIGER.Application.Interfaces.Repositories;
using SIGER.Application.Services;
using SIGER.Domain.Entities;
using SIGER.Domain.Enums;
using SIGER.Infrastructure.Persistence;

namespace SIGER.Infrastructure.Repositories;

public class ReservationRepository : IReservationRepository
{
    private readonly SIGERDbContext _context;

    public ReservationRepository(SIGERDbContext context) => _context = context;

    public Task<Reservation?> GetByIdAsync(long id, CancellationToken cancellationToken = default)
        => _context.Reservations.Include(reservation => reservation.User).Include(reservation => reservation.Table)
            .FirstOrDefaultAsync(reservation => reservation.Id == id, cancellationToken);

    public async Task<Reservation?> GetByIdForUpdateAsync(long id, CancellationToken cancellationToken = default)
    {
        if (_context.Database.CurrentTransaction is null)
            throw new InvalidOperationException("A transaction is required to lock a reservation.");
        // Serialize business changes without blocking foreign-key checks of the unchanged primary key.
        var reservation = await _context.Reservations.FromSqlInterpolated($"SELECT * FROM public.reserva WHERE id_reserva = {id} FOR NO KEY UPDATE")
            .SingleOrDefaultAsync(cancellationToken);
        // The API's ownership check may already have tracked this reservation before the lock.
        if (reservation is not null) await _context.Entry(reservation).ReloadAsync(cancellationToken);
        return reservation;
    }

    public Task<bool> HasOverlapAsync(long tableId, DateTimeOffset start, DateTimeOffset end, long? excludingId = null, CancellationToken cancellationToken = default)
        => BlockingReservations(excludingId).AnyAsync(reservation => reservation.TableId == tableId &&
            (reservation.ReservationDateTime < end ||
                (reservation.Status == ReservationStatus.Completed && reservation.UpdatedAt < end)) &&
            reservation.ReservationDateTime.AddHours(ReservationService.ArrivalDurationHours) > start, cancellationToken);

    public async Task<IReadOnlyList<(long TableId, DateTimeOffset Start, DateTimeOffset End)>> GetBlockingIntervalsAsync(
        IReadOnlyCollection<long> tableIds, DateTimeOffset start, DateTimeOffset end, long? excludingId,
        CancellationToken cancellationToken = default)
    {
        var earliest = start.AddHours(-ReservationService.ArrivalDurationHours);
        var ids = tableIds.ToArray();
        var reservations = await BlockingReservations(excludingId)
            .Where(reservation => ids.Contains(reservation.TableId) && reservation.ReservationDateTime > earliest &&
                (reservation.ReservationDateTime < end ||
                    (reservation.Status == ReservationStatus.Completed && reservation.UpdatedAt < end)))
            .Select(reservation => new
            {
                reservation.TableId,
                Start = reservation.Status == ReservationStatus.Completed && reservation.UpdatedAt < reservation.ReservationDateTime
                    ? reservation.UpdatedAt : reservation.ReservationDateTime,
                End = reservation.ReservationDateTime.AddHours(ReservationService.ArrivalDurationHours)
            })
            .ToArrayAsync(cancellationToken);

        return reservations.Select(reservation => (reservation.TableId, reservation.Start, reservation.End)).ToArray();
    }

    private IQueryable<Reservation> BlockingReservations(long? excludingId) =>
        _context.Reservations.Where(reservation => (!excludingId.HasValue || reservation.Id != excludingId.Value) &&
            (reservation.Status == ReservationStatus.Pending || reservation.Status == ReservationStatus.Confirmed ||
                reservation.Status == ReservationStatus.Completed));

    public Task<bool> HasReceivedPartyAsync(long tableId, DateTimeOffset now, CancellationToken cancellationToken = default)
        => ReceivedPartiesWithoutOrder(_context, now).AnyAsync(reservation => reservation.TableId == tableId, cancellationToken);

    internal static IQueryable<Reservation> ReceivedPartiesWithoutOrder(SIGERDbContext context, DateTimeOffset now)
        => context.Reservations.Where(reservation =>
            reservation.Status == ReservationStatus.Completed && reservation.UpdatedAt <= now &&
            reservation.ReservationDateTime.AddHours(2) > now &&
            reservation.Order == null);

    public async Task<PaginatedResult<Reservation>> GetPagedAsync(
        int pageNumber,
        int pageSize,
        long? userId = null,
        long? tableId = null,
        ReservationStatus? status = null,
        CancellationToken cancellationToken = default,
        DateTimeOffset? startDate = null,
        bool newestFirst = false)
    {
        var query = _context.Reservations.AsNoTracking().Include(reservation => reservation.User).Include(reservation => reservation.Table).AsQueryable();
        if (userId.HasValue) query = query.Where(reservation => reservation.UserId == userId.Value);
        if (tableId.HasValue) query = query.Where(reservation => reservation.TableId == tableId.Value);
        if (status.HasValue) query = query.Where(reservation => reservation.Status == status.Value);
        if (startDate.HasValue) query = query.Where(reservation => reservation.ReservationDateTime >= startDate.Value);
        var totalCount = await query.CountAsync(cancellationToken);
        var sorted = newestFirst
            ? query.OrderByDescending(reservation => reservation.CreatedAt).ThenByDescending(reservation => reservation.Id)
            : query.OrderBy(reservation => reservation.ReservationDateTime).ThenBy(reservation => reservation.Id);
        var items = await sorted
            .Skip((pageNumber - 1) * pageSize).Take(pageSize).ToArrayAsync(cancellationToken);
        return new PaginatedResult<Reservation>(items, totalCount, pageNumber, pageSize);
    }

    public async Task AddAsync(Reservation reservation, CancellationToken cancellationToken = default)
        => await _context.Reservations.AddAsync(reservation, cancellationToken);

    public void Update(Reservation reservation) => _context.Reservations.Update(reservation);
}
