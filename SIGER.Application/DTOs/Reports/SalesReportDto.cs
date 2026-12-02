using SIGER.Domain.Enums;

namespace SIGER.Application.DTOs.Reports;

public sealed class SalesReportDto
{
    public DateTimeOffset StartDate { get; set; }
    public DateTimeOffset EndDate { get; set; }
    public int TotalOrders { get; set; }
    public decimal TotalRevenue { get; set; }
    public IReadOnlyCollection<TopSellingProductDto> TopSellingProducts { get; set; } = Array.Empty<TopSellingProductDto>();
}

public sealed record DashboardSummaryDto(SalesReportDto Today, SalesReportDto Period, DashboardFloorDto Floor,
    DashboardKitchenDto Kitchen, DashboardReservationsDto Reservations, int PayableOrders);

public sealed record DashboardFloorDto(int Total, int Available, int Occupied, int Reserved,
    IReadOnlyList<DashboardTableDto> Tables);

public sealed record DashboardTableDto(int Number, TableStatus Status);

public sealed record DashboardKitchenDto(int Pending, int InPreparation, int Ready,
    IReadOnlyList<DashboardKitchenOrderDto> OldestOrders);

public sealed record DashboardKitchenOrderDto(long Id, OrderType Type, OrderStatus Status, int? TableNumber,
    DateTimeOffset OrderDateTime, int ItemCount);

public sealed record DashboardReservationsDto(int Pending, int Confirmed, int Today,
    IReadOnlyList<DashboardReservationDto> Upcoming);

public sealed record DashboardReservationDto(long Id, long? UserId, long TableId, int? TableNumber,
    DateTimeOffset ReservationDateTime, int NumberOfPeople, ReservationStatus Status, string? ContactName);
