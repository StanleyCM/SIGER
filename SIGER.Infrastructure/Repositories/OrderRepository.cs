using Microsoft.EntityFrameworkCore;
using SIGER.Application.Base;
using SIGER.Application.DTOs.Orders;
using SIGER.Application.Interfaces.Repositories;
using SIGER.Application.Services;
using SIGER.Domain.Entities;
using SIGER.Domain.Enums;
using SIGER.Infrastructure.Persistence;

namespace SIGER.Infrastructure.Repositories;

public class OrderRepository : IOrderRepository
{
    private readonly SIGERDbContext _context;
    private static readonly OrderStatus[] PayableTakeAwayStatuses = Enum.GetValues<OrderStatus>()
        .Where(status => PaymentService.GetPaymentStateError(OrderType.TakeAway, status, false) is null).ToArray();
    private static readonly OrderStatus[] PayableTableStatuses = Enum.GetValues<OrderStatus>()
        .Where(status => PaymentService.GetPaymentStateError(OrderType.Table, status, true) is null).ToArray();

    public OrderRepository(SIGERDbContext context) => _context = context;

    public Task<Order?> GetByReservationIdAsync(long reservationId, CancellationToken cancellationToken = default)
        => _context.Orders.Include(o => o.Details).ThenInclude(d => d.Product)
            .SingleOrDefaultAsync(o => o.ReservationId == reservationId, cancellationToken);

    public Task<Order?> GetByIdAsync(long id, CancellationToken cancellationToken = default)
        => _context.Orders.Include(order => order.Table).Include(order => order.User).Include(order => order.Client)
            .FirstOrDefaultAsync(order => order.Id == id, cancellationToken);

    public Task<Order?> GetWithDetailsAsync(long id, CancellationToken cancellationToken = default)
        => CompleteOrders().AsSplitQuery().FirstOrDefaultAsync(order => order.Id == id, cancellationToken);

    public Task<bool> HasActiveOrdersAsync(long tableId, long excludingOrderId, CancellationToken cancellationToken = default)
        => _context.Orders.AnyAsync(order => order.TableId == tableId && order.Id != excludingOrderId &&
            order.Status != OrderStatus.PreOrdered && order.Status != OrderStatus.Paid && order.Status != OrderStatus.Cancelled, cancellationToken);

    public async Task<PaginatedResult<OrderDto>> GetPagedAsync(
        int pageNumber,
        int pageSize,
        DateTimeOffset? startDate = null,
        DateTimeOffset? endDate = null,
        long? tableId = null,
        OrderStatus? status = null,
        long? orderId = null,
        CancellationToken cancellationToken = default,
        bool eligibleForPayment = false)
    {
        var filtered = _context.Orders.AsNoTracking().AsQueryable();
        if (startDate.HasValue) filtered = filtered.Where(order => order.OrderDateTime >= startDate.Value);
        if (endDate.HasValue) filtered = filtered.Where(order => order.OrderDateTime <= endDate.Value);
        if (tableId.HasValue) filtered = filtered.Where(order => order.TableId == tableId.Value);
        if (status.HasValue) filtered = filtered.Where(order => order.Status == status.Value);
        if (orderId.HasValue) filtered = filtered.Where(order => order.Id == orderId.Value);
        if (eligibleForPayment)
            filtered = EligibleForPayment(filtered);

        var totalCount = await filtered.CountAsync(cancellationToken);
        var orders = await filtered.OrderByDescending(order => order.OrderDateTime).ThenByDescending(order => order.Id)
            .Skip((pageNumber - 1) * pageSize).Take(pageSize)
            .Select(OrderService.ToDto)
            .ToArrayAsync(cancellationToken);
        return new PaginatedResult<OrderDto>(orders, totalCount, pageNumber, pageSize);
    }

    internal static IQueryable<Order> EligibleForPayment(IQueryable<Order> query) =>
        query.Where(order => order.Total > 0 && !order.Payments.Any() &&
            (order.Type == OrderType.TakeAway && PayableTakeAwayStatuses.Contains(order.Status) ||
             order.Type == OrderType.Table && order.AccountRequested && PayableTableStatuses.Contains(order.Status)));

    internal static IQueryable<Order> KitchenQueue(SIGERDbContext context) =>
        context.Orders.AsNoTracking()
            .Where(order => order.Status == OrderStatus.Pending || order.Status == OrderStatus.InPreparation || order.Status == OrderStatus.Ready);

    public async Task<IReadOnlyCollection<Order>> GetKitchenOrdersAsync(CancellationToken cancellationToken = default)
        => await KitchenQueue(_context)
            .Include(order => order.Table)
            .Include(order => order.Details).ThenInclude(detail => detail.Product)
            .AsSplitQuery()
            .OrderBy(order => order.OrderDateTime)
            .ToArrayAsync(cancellationToken);

    public async Task AddAsync(Order order, CancellationToken cancellationToken = default)
        => await _context.Orders.AddAsync(order, cancellationToken);

    public void Update(Order order) => _context.Orders.Update(order);

    private IQueryable<Order> CompleteOrders()
        => _context.Orders
            .Include(order => order.Table)
            .Include(order => order.User)
            .Include(order => order.Client)
            .Include(order => order.Details).ThenInclude(detail => detail.Product)
            .Include(order => order.Payments);
}
