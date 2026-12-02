using SIGER.Application.DTOs.Reports;

namespace SIGER.Application.Interfaces.Repositories;

public interface IReportRepository
{
    Task<DashboardSummaryDto> GetDashboardAsync(DateTimeOffset now, DateTimeOffset todayStart, DateTimeOffset todayEnd,
        DateTimeOffset periodStart, CancellationToken cancellationToken = default);
    Task<SalesReportDto> GetSalesReportAsync(
        DateTimeOffset startDate,
        DateTimeOffset endDate,
        CancellationToken cancellationToken = default, int productLimit = 10);
    Task<IReadOnlyCollection<TopSellingProductDto>> GetTopSellingProductsAsync(
        DateTimeOffset startDate,
        DateTimeOffset endDate,
        int limit,
        CancellationToken cancellationToken = default);
}
