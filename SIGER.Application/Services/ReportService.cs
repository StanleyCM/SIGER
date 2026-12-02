using SIGER.Application.Base;
using SIGER.Application.DTOs.Reports;
using SIGER.Application.Interfaces.Repositories;
using SIGER.Application.Interfaces.Services;

namespace SIGER.Application.Services;

public class ReportService : IReportService
{
    private readonly IReportRepository _reportRepository;
    private readonly TimeProvider _clock;

    public ReportService(IReportRepository reportRepository, TimeProvider? clock = null)
    {
        _reportRepository = reportRepository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<Result<DashboardSummaryDto>> GetDashboardAsync(int periodDays, CancellationToken cancellationToken = default)
    {
        if (periodDays is not (1 or 7 or 30))
            return Result<DashboardSummaryDto>.Failure("Dashboard period must be 1, 7 or 30 days.");

        var now = _clock.GetUtcNow();
        var today = GuestReservationSchedule.Today(now).ToDateTime(TimeOnly.MinValue);
        DateTimeOffset StartOfDay(DateTime day) =>
            new DateTimeOffset(day, GuestReservationSchedule.Zone.GetUtcOffset(day)).ToUniversalTime();

        var summary = await _reportRepository.GetDashboardAsync(now, StartOfDay(today), StartOfDay(today.AddDays(1)),
            StartOfDay(today.AddDays(1 - periodDays)), cancellationToken);
        return Result<DashboardSummaryDto>.Success(summary);
    }

    public async Task<Result<SalesReportDto>> GetSalesReportAsync(DateTimeOffset startDate, DateTimeOffset endDate, CancellationToken cancellationToken = default, int productLimit = 10)
    {
        if (endDate < startDate) return Result<SalesReportDto>.Failure("End date cannot be earlier than start date.");
        if (productLimit is < 1 or > 200) return Result<SalesReportDto>.Failure("Limit must be between 1 and 200.");
        var report = await _reportRepository.GetSalesReportAsync(startDate, endDate, cancellationToken, productLimit);
        return Result<SalesReportDto>.Success(report);
    }

    public async Task<Result<IReadOnlyCollection<TopSellingProductDto>>> GetTopSellingProductsAsync(DateTimeOffset startDate, DateTimeOffset endDate, int limit = 10, CancellationToken cancellationToken = default)
    {
        if (endDate < startDate) return Result<IReadOnlyCollection<TopSellingProductDto>>.Failure("End date cannot be earlier than start date.");
        if (limit <= 0) return Result<IReadOnlyCollection<TopSellingProductDto>>.Failure("Limit must be greater than zero.");
        var products = await _reportRepository.GetTopSellingProductsAsync(startDate, endDate, limit, cancellationToken);
        return Result<IReadOnlyCollection<TopSellingProductDto>>.Success(products);
    }
}
