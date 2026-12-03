using System.Net.Http.Headers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using SIGER.Application.Interfaces.Persistence;
using SIGER.Application.Interfaces.Repositories;
using SIGER.Application.Interfaces.Services;
using SIGER.Infrastructure.Authentication;
using SIGER.Infrastructure.Persistence;
using SIGER.Infrastructure.Repositories;

namespace SIGER.Infrastructure.DependencyInjection;

public static class InfrastructureServiceRegistration
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        bool production = false)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var connectionString = ReadDatabaseConnectionString(configuration, production);

        services.AddDbContext<SIGERDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql => npgsql.MapSIGEREnums()));
        services.TryAddSingleton<IAuditActor, InternalAuditActor>();

        services.AddSingleton<IGuestReservationTokenService, SIGER.Infrastructure.Security.GuestReservationTokenService>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IRoleRepository, RoleRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<ICategoryRepository, CategoryRepository>();
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<ITableRepository, TableRepository>();
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<IReservationRepository, ReservationRepository>();
        services.AddScoped<IPromotionRepository, PromotionRepository>();
        services.AddScoped<IAuditRepository, AuditRepository>();
        services.AddScoped<IReportRepository, ReportRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork.UnitOfWork>();
        services.AddScoped<IUserOperationReporter, UserOperationReporter>();

        var supabaseUrl = configuration["Supabase:Url"]
            ?? throw new InvalidOperationException("Configuration value 'Supabase:Url' is not configured.");
        var serviceRoleKey = configuration["Supabase:ServiceRoleKey"]
            ?? throw new InvalidOperationException(
                "Configuration value 'Supabase:ServiceRoleKey' is not configured.");

        services.AddHttpClient<IAuthProvider, SupabaseAuthService>(client =>
        {
            client.BaseAddress = new Uri($"{supabaseUrl.TrimEnd('/')}/auth/v1/", UriKind.Absolute);
            client.DefaultRequestHeaders.Add("apikey", serviceRoleKey);
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", serviceRoleKey);
        });

        return services;
    }

    private static string ReadDatabaseConnectionString(IConfiguration configuration, bool production)
    {
        var value = configuration.GetConnectionString("SIGERDatabase");
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidOperationException("Connection string 'ConnectionStrings:SIGERDatabase' is not configured.");

        NpgsqlConnectionStringBuilder connection;
        try
        {
            connection = new NpgsqlConnectionStringBuilder(value);
        }
        catch (ArgumentException)
        {
            throw new InvalidOperationException("ConnectionStrings:SIGERDatabase is not a valid PostgreSQL connection string.");
        }

        var supabase = (connection.Host ?? "").Split(',').Any(host =>
        {
            var name = host.Trim().Split(':', 2)[0].TrimEnd('.');
            return name.EndsWith(".supabase.co", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith(".supabase.com", StringComparison.OrdinalIgnoreCase);
        });
        if ((production || supabase) && connection.SslMode != SslMode.VerifyFull)
            throw new InvalidOperationException("ConnectionStrings:SIGERDatabase must use SSL Mode=VerifyFull in Production and for Supabase.");

        if (connection.SslMode == SslMode.VerifyFull)
            connection.GssEncryptionMode = GssEncryptionMode.Disable;

        if ((supabase || !string.IsNullOrWhiteSpace(connection.RootCertificate)) && !File.Exists(connection.RootCertificate))
            throw new InvalidOperationException("ConnectionStrings:SIGERDatabase must reference a readable Root Certificate file for Supabase or when a custom CA is configured.");

        return connection.ConnectionString;
    }

    private sealed class InternalAuditActor : IAuditActor
    {
        public long? UserId => null;
        public string? IpAddress => null;
    }
}
