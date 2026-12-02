using System.Data;
using Microsoft.EntityFrameworkCore;
using SIGER.Application.DTOs.Reports;
using SIGER.Application.Interfaces.Repositories;
using SIGER.Domain.Enums;
using SIGER.Infrastructure.Persistence;

namespace SIGER.Infrastructure.Repositories;

public sealed class ReportRepository(SIGERDbContext context) : IReportRepository
{
    public async Task<DashboardSummaryDto> GetDashboardAsync(DateTimeOffset now, DateTimeOffset todayStart,
        DateTimeOffset todayEnd, DateTimeOffset periodStart, CancellationToken cancellationToken = default)
    {
        await using var snapshot = await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var available = TableRepository.OperationallyAvailable(context, now).Select(table => table.Id);
        var floor = await context.Tables.GroupBy(_ => 1).Select(group => new
        {
            Total = group.Count(),
            Available = group.Count(table => available.Contains(table.Id)),
            Occupied = group.Count(table => table.Status == TableStatus.Occupied),
            Reserved = group.Count(table => table.Status == TableStatus.Reserved)
        }).SingleOrDefaultAsync(cancellationToken);
        var floorPreview = await context.Tables.OrderBy(table => table.Number).Take(200)
            .Select(table => new DashboardTableDto(table.Number, table.Status)).ToArrayAsync(cancellationToken);

        var kitchen = OrderRepository.KitchenQueue(context);
        var kitchenCounts = await kitchen.GroupBy(order => order.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.Status, row => row.Count, cancellationToken);
        var oldest = await kitchen.OrderBy(order => order.OrderDateTime).ThenBy(order => order.Id).Take(3)
            .Select(order => new DashboardKitchenOrderDto(order.Id, order.Type, order.Status,
                order.Table == null ? null : order.Table.Number, order.OrderDateTime, order.Details.Sum(detail => detail.Quantity)))
            .ToArrayAsync(cancellationToken);
        var payable = await OrderRepository.EligibleForPayment(context.Orders).CountAsync(cancellationToken);

        var activeReservations = context.Reservations.Where(reservation =>
            reservation.Status == ReservationStatus.Pending || reservation.Status == ReservationStatus.Confirmed);
        var reservationCounts = await activeReservations.GroupBy(_ => 1).Select(group => new
        {
            Pending = group.Count(r => r.Status == ReservationStatus.Pending),
            Confirmed = group.Count(r => r.Status == ReservationStatus.Confirmed),
            Today = group.Count(r => r.ReservationDateTime >= todayStart && r.ReservationDateTime < todayEnd)
        }).SingleOrDefaultAsync(cancellationToken);
        var activeSince = now.AddHours(-2);
        var upcoming = await activeReservations.Where(r => r.ReservationDateTime >= activeSince)
            .OrderBy(r => r.ReservationDateTime).ThenBy(r => r.Id).Take(10)
            .Select(r => new DashboardReservationDto(r.Id, r.UserId, r.TableId, r.Table.Number, r.ReservationDateTime,
                r.NumberOfPeople, r.Status, r.ContactName)).ToArrayAsync(cancellationToken);

        var sales = await CompletedPayments(periodStart, todayEnd).GroupBy(_ => 1).Select(group => new
        {
            TodayOrders = group.Count(payment => payment.PaymentDate >= todayStart),
            TodayRevenue = group.Sum(payment => payment.PaymentDate >= todayStart ? payment.Amount : 0m),
            PeriodOrders = group.Count(),
            PeriodRevenue = group.Sum(payment => payment.Amount)
        }).SingleOrDefaultAsync(cancellationToken);
        var top = await GetTopSellingProductsAsync(periodStart, todayEnd, 6, cancellationToken);
        await snapshot.CommitAsync(cancellationToken);

        var today = new SalesReportDto
        {
            StartDate = todayStart, EndDate = todayEnd, TotalOrders = sales?.TodayOrders ?? 0,
            TotalRevenue = sales?.TodayRevenue ?? 0m
        };
        var period = new SalesReportDto
        {
            StartDate = periodStart, EndDate = todayEnd, TotalOrders = sales?.PeriodOrders ?? 0,
            TotalRevenue = sales?.PeriodRevenue ?? 0m, TopSellingProducts = top
        };
        return new DashboardSummaryDto(today, period,
            new(floor?.Total ?? 0, floor?.Available ?? 0, floor?.Occupied ?? 0, floor?.Reserved ?? 0, floorPreview),
            new(kitchenCounts.GetValueOrDefault(OrderStatus.Pending), kitchenCounts.GetValueOrDefault(OrderStatus.InPreparation),
                kitchenCounts.GetValueOrDefault(OrderStatus.Ready), oldest),
            new(reservationCounts?.Pending ?? 0, reservationCounts?.Confirmed ?? 0, reservationCounts?.Today ?? 0, upcoming), payable);
    }

    public async Task<SalesReportDto> GetSalesReportAsync(
        DateTimeOffset startDate,
        DateTimeOffset endDate,
        CancellationToken cancellationToken = default,
        int productLimit = 10)
    {
        // Revenue, order count and product ranking must describe the same set of paid orders.
        await using var snapshot = await context.Database.BeginTransactionAsync(
            IsolationLevel.RepeatableRead, cancellationToken);
        var totals = await CompletedPayments(startDate, endDate).GroupBy(_ => 1)
            .Select(payments => new { Count = payments.Count(), Revenue = payments.Sum(payment => payment.Amount) })
            .SingleOrDefaultAsync(cancellationToken);
        var topSellingProducts = await GetTopSellingProductsAsync(
            startDate,
            endDate,
            productLimit,
            cancellationToken);
        await snapshot.CommitAsync(cancellationToken);

        return new SalesReportDto
        {
            StartDate = startDate,
            EndDate = endDate,
            TotalOrders = totals?.Count ?? 0,
            TotalRevenue = totals?.Revenue ?? 0m,
            TopSellingProducts = topSellingProducts
        };
    }

    public async Task<IReadOnlyCollection<TopSellingProductDto>> GetTopSellingProductsAsync(
        DateTimeOffset startDate,
        DateTimeOffset endDate,
        int limit,
        CancellationToken cancellationToken = default)
    {
        if (limit <= 0)
        {
            return Array.Empty<TopSellingProductDto>();
        }

        var payments = CompletedPayments(startDate, endDate);
        return await context.OrderDetails
            .AsNoTracking()
            .Where(detail =>
                payments.Any(payment => payment.OrderId == detail.OrderId))
            .GroupBy(detail => new { detail.ProductId, detail.Product.Name })
            .Select(group => new TopSellingProductDto
            {
                ProductId = group.Key.ProductId,
                ProductName = group.Key.Name,
                QuantitySold = group.Sum(detail => detail.Quantity),
                Revenue = group.Sum(detail => detail.Subtotal)
            })
            .OrderByDescending(product => product.QuantitySold)
            .ThenByDescending(product => product.Revenue)
            .ThenBy(product => product.ProductId)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    private IQueryable<SIGER.Domain.Entities.Payment> CompletedPayments(DateTimeOffset startDate, DateTimeOffset endDate) =>
        context.Payments.AsNoTracking().Where(payment => payment.Status == PaymentStatus.Completed
            && payment.PaymentDate >= startDate && payment.PaymentDate < endDate);
}
