using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SIGER.Application.DTOs.Orders;
using SIGER.Application.DTOs.Payments;
using SIGER.Application.DTOs.Reservations;
using SIGER.Application.DTOs.Categories;
using SIGER.Application.DTOs.Reports;
using SIGER.Application.Interfaces.Repositories;
using SIGER.Application.Interfaces.Services;
using SIGER.Application.Services;
using SIGER.Domain.Enums;
using SIGER.Domain.Exceptions;
using SIGER.Infrastructure.DependencyInjection;
using SIGER.Infrastructure.Persistence;
using SIGER.Tests.Application;
using SIGER.Tests.API;
using Xunit.Abstractions;

namespace SIGER.Tests.Infrastructure;

// Opt-in real PostgreSQL tests. Explicit loopback-only connection, never reads API secrets.
public sealed class LocalPostgresFactAttribute : FactAttribute
{
    public LocalPostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SIGER_TEST_POSTGRES")))
            Skip = "Set SIGER_TEST_POSTGRES to a disposable local PostgreSQL server to run SQL and concurrency tests.";
    }
}

public sealed class GuestPreOrderPostgresTests(ITestOutputHelper output) : IAsyncLifetime
{
    private string adminConnection = "";
    private string connection = "";
    private readonly string database = "siger_test_" + Guid.NewGuid().ToString("N");
    private ServiceProvider? provider;
    private readonly TestClock clock = new();
    private readonly ReadCommandCounter readCommands = new();
    private bool created;
    private static string Root => FindRoot();
    private static string Script => File.ReadAllText(Path.Combine(Root, "scripts/database/003_guest_reservations_preorders.sql"));
    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset? Now { get; set; }
        public override DateTimeOffset GetUtcNow() => Now ?? DateTimeOffset.UtcNow;
    }

    private sealed class ReadCommandCounter : DbCommandInterceptor, IMaterializationInterceptor
    {
        private int commands;
        private int entities;
        private long readerTicks;
        public int Count => Volatile.Read(ref commands);
        public int Entities => Volatile.Read(ref entities);
        public double ReaderMilliseconds => TimeSpan.FromTicks(Interlocked.Read(ref readerTicks)).TotalMilliseconds;
        public void Reset()
        {
            Interlocked.Exchange(ref commands, 0);
            Interlocked.Exchange(ref entities, 0);
            Interlocked.Exchange(ref readerTicks, 0);
        }

        public object InitializedInstance(MaterializationInterceptionData materializationData, object entity)
        {
            Interlocked.Increment(ref entities);
            return entity;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.TrimStart().StartsWith("SELECT ", StringComparison.OrdinalIgnoreCase))
                Interlocked.Increment(ref commands);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
            DbDataReader result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.TrimStart().StartsWith("SELECT ", StringComparison.OrdinalIgnoreCase))
                Interlocked.Add(ref readerTicks, eventData.Duration.Ticks);
            return base.ReaderExecutedAsync(command, eventData, result, cancellationToken);
        }
    }
    private static string FindRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "SIGER.slnx"))) return d.FullName;
        throw new InvalidOperationException("Repository root not found.");
    }

    public async Task InitializeAsync()
    {
        var source = Environment.GetEnvironmentVariable("SIGER_TEST_POSTGRES");
        if (string.IsNullOrWhiteSpace(source)) return;
        var builder = new NpgsqlConnectionStringBuilder(source);
        if (builder.Host is not ("127.0.0.1" or "localhost" or "::1")) throw new InvalidOperationException("Tests require a local disposable server.");
        builder.Pooling = false; builder.Database = "postgres"; adminConnection = builder.ConnectionString;
        await using (var c = new NpgsqlConnection(adminConnection))
        {
            await c.OpenAsync(); await new NpgsqlCommand($"CREATE DATABASE {database}", c).ExecuteNonQueryAsync(); created = true;
        }
        builder.Database = database; connection = builder.ConnectionString;
        await Sql(File.ReadAllText(Path.Combine(Root, "SIGER.Tests/Fixtures/guest-preorder-baseline.sql")));
        await Sql(Script);
        var services = new ServiceCollection();
        services.AddInfrastructure(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:SIGERDatabase"] = connection,
            ["Supabase:Url"] = "https://test.invalid", ["Supabase:ServiceRoleKey"] = "synthetic-test-only"
        }).Build());
        services.AddDbContext<SIGERDbContext>(options => options.AddInterceptors(readCommands));
        services.AddScoped<IGuestReservationService, GuestReservationService>();
        services.AddScoped<IPreOrderService, PreOrderService>();
        services.AddScoped<IReservationService, ReservationService>();
        services.AddScoped<IPublicCatalogService, PublicCatalogService>();
        services.AddScoped<IOrderService, OrderService>();
        services.AddScoped<IPaymentService, PaymentService>();
        services.AddScoped<IKitchenService, KitchenService>();
        services.AddSingleton<TimeProvider>(clock);
        provider = services.BuildServiceProvider();
    }

    private async Task<object?> Sql(string sql)
    {
        await using var c = new NpgsqlConnection(connection); await c.OpenAsync();
        return await new NpgsqlCommand(sql, c).ExecuteScalarAsync();
    }
    private IServiceScope Scope() => provider!.CreateScope();
    private static CreateGuestReservationRequestDto Request(DateTimeOffset? date = null) => new()
    {
        Name = "PRIVATE-NAME", Phone = "584121234567", Email = "private@example.invalid", Notes = "PRIVATE-NOTES",
        NumberOfPeople = 2, ReservationDateTime = date ?? GuestFixture.NoonInSantoDomingo(1)
    };
    private async Task<GuestReservationCreatedDto> Reserve(DateTimeOffset? date = null)
    {
        using var scope = Scope(); var result = await scope.ServiceProvider.GetRequiredService<IGuestReservationService>().CreateAsync(Request(date));
        Assert.True(result.IsSuccess, result.Error); return result.Value!;
    }
    private static CreatePreOrderRequestDto Items => new() { Items = [new() { ProductId = 1, Quantity = 2, Notes = "PRIVATE-ITEM" }] };

    [LocalPostgresFact]
    public async Task Order_page_preserves_all_DTO_fields_and_bounds_SQL_and_materialization()
    {
        await Sql("""
            INSERT INTO orden (id_usuario,id_cliente,id_mesa,fecha_hora,estado,notas,total)
            SELECT 1,1,1,'2026-10-06 16:00Z','Servida','Fixture order',75
            FROM generate_series(1, 80);
            INSERT INTO detalle_orden (id_orden,id_producto,cantidad,precio_unitario,subtotal,notas)
            SELECT id_orden, 1, 1, 15, 15, 'Fixture detail'
            FROM orden CROSS JOIN generate_series(1,5) WHERE estado='Servida';
            """);
        async Task Load()
        {
            using var scope = Scope();
            var service = scope.ServiceProvider.GetRequiredService<IOrderService>();
            var page = await service.GetPagedAsync(1, 80, status: OrderStatus.Served);
            Assert.True(page.IsSuccess, page.Error);
            Assert.Equal(80, page.Value!.TotalCount);
            Assert.Equal(Enumerable.Range(2, 80).Reverse().Select(id => (long)id), page.Value.Items.Select(o => o.Id));
            var order = page.Value.Items.First();
            Assert.Equal(1, order.TableNumber);
            Assert.Equal(1, order.UserId);
            Assert.Equal(1, order.ClientId);
            Assert.Equal("Fixture order", order.Notes);
            Assert.Equal(75m, order.Total);
            Assert.Equal(5, order.Details.Count);
            Assert.All(order.Details, item =>
            {
                Assert.Equal("Disponible", item.ProductName);
                Assert.Equal("Fixture detail", item.Note);
            });
        }
        await Load();
        readCommands.Reset();
        var start = GC.GetTotalAllocatedBytes(precise: true);
        await Load();
        output.WriteLine($"SELECT={readCommands.Count}; entity instances={readCommands.Entities}; allocated={GC.GetTotalAllocatedBytes(precise: true) - start} bytes");
        Assert.Equal(2, readCommands.Count);
        Assert.Equal(0, readCommands.Entities);
    }

    [LocalPostgresFact]
    public async Task Dashboard_aggregates_the_full_operational_scope_in_bounded_queries_and_payload()
    {
        clock.Now = DateTimeOffset.Parse("2026-10-07T18:00Z");
        await Sql("""
            INSERT INTO mesa(numero,capacidad,estado)
            SELECT i,4,CASE WHEN i%2=0 THEN 'Ocupada'::estado_mesa ELSE 'Disponible'::estado_mesa END
            FROM generate_series(2,240) i;
            INSERT INTO orden (id_usuario,id_mesa,tipo,estado,fecha_hora,total)
            VALUES (1,1,'Mesa','Pendiente','2026-10-07 15:00Z',25);
            INSERT INTO orden(id_usuario,tipo,estado,fecha_hora,total)
            SELECT 1,'ParaLlevar','Pendiente','2026-10-07 15:30Z'::timestamptz + i * interval '1 minute',25
            FROM generate_series(1,159) i;
            INSERT INTO detalle_orden (id_orden,id_producto,cantidad,precio_unitario,subtotal)
            SELECT id_orden, 1, 2, 12.50, 25 FROM orden WHERE estado='Pendiente';
            INSERT INTO pago (id_orden,id_usuario,monto,metodo,estado,fecha_pago)
            VALUES (1,1,25,'Efectivo','Completado','2026-10-07 16:00Z');
            INSERT INTO reserva (id_usuario,id_mesa,fecha_hora,cantidad_personas,estado)
            SELECT 1,2,'2025-01-01 04:00Z'::timestamptz+i*interval '1 hour',2,'Confirmada'
            FROM generate_series(1,600) i;
            INSERT INTO reserva (id_usuario,id_mesa,fecha_hora,cantidad_personas,estado)
            SELECT 1,2,'2026-10-07 19:00Z'::timestamptz+i*interval '1 minute',2,'Pendiente'
            FROM generate_series(1,15) i;
            """);
        using var factory = new ApiFactory
        {
            DisposablePostgresConnection = connection,
            ConfigureBackend = services =>
            {
                services.AddSingleton<TimeProvider>(clock);
                services.AddDbContext<SIGERDbContext>(options => options.AddInterceptors(readCommands));
            }
        };
        using var admin = factory.Client();
        admin.DefaultRequestHeaders.Authorization =
            new("Bearer", factory.Token(subject: "00000000-0000-0000-0000-000000000001"));
        var legacy = new[]
        {
            "/api/v1/tables?pageSize=200", "/api/v1/kitchen/orders", "/api/v1/orders?pageSize=1&eligibleForPayment=true",
            "/api/v1/reservations?pageSize=1&status=Pending", "/api/v1/reservations?pageSize=1&status=Confirmed",
            "/api/v1/reservations?pageSize=10&status=Pending&startDate=2026-10-07T16:00Z",
            "/api/v1/reservations?pageSize=10&status=Confirmed&startDate=2026-10-07T16:00Z",
            "/api/v1/reports/sales?startDate=2026-10-07T04:00Z&endDate=2026-10-08T04:00Z&limit=6",
            "/api/v1/reports/sales?startDate=2026-10-01T04:00Z&endDate=2026-10-08T04:00Z&limit=6"
        };

        async Task<int> Bytes(string path)
        {
            using var response = await admin.GetAsync(path);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (await response.Content.ReadAsByteArrayAsync()).Length;
        }

        const string dashboard = "/api/v1/reports/dashboard?periodDays=7";
        await Task.WhenAll(legacy.Select(Bytes));
        await Bytes(dashboard);
        var previous = new (int Queries, int Bytes, double Http, double Reader)[5];
        var current = new (int Queries, int Bytes, double Http, double Reader)[5];
        for (var iteration = 0; iteration < previous.Length; iteration++)
        {
            readCommands.Reset();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var oldBytes = (await Task.WhenAll(legacy.Select(Bytes))).Sum();
            previous[iteration] = (readCommands.Count, oldBytes, watch.Elapsed.TotalMilliseconds, readCommands.ReaderMilliseconds);
            readCommands.Reset();
            watch.Restart();
            var newBytes = await Bytes(dashboard);
            current[iteration] = (readCommands.Count, newBytes, watch.Elapsed.TotalMilliseconds, readCommands.ReaderMilliseconds);
        }
        static double Median(IEnumerable<double> values) => values.Order().ElementAt(2);
        output.WriteLine($"Legacy HTTP={legacy.Length}, SELECT={previous[0].Queries}, bytes={previous[0].Bytes}, elapsed median={Median(previous.Select(x => x.Http)):F1} ms, summed reader median={Median(previous.Select(x => x.Reader)):F1} ms");
        output.WriteLine($"Dashboard HTTP=1, SELECT={current[0].Queries}, bytes={current[0].Bytes}, elapsed median={Median(current.Select(x => x.Http)):F1} ms, summed reader median={Median(current.Select(x => x.Reader)):F1} ms");
        // Nine data reads and one local-identity lookup.
        Assert.All(current, result => Assert.Equal(10, result.Queries));
        Assert.True(previous[0].Queries > 2 * current[0].Queries);
        Assert.True(current[0].Bytes < previous[0].Bytes / 3);

        using var response = await admin.GetAsync(dashboard);
        var summary = await ReadHttp<DashboardSummaryDto>(response, HttpStatusCode.OK);
        Assert.Equal(240, summary.Floor.Total);
        Assert.Equal(119, summary.Floor.Available);
        Assert.Equal(120, summary.Floor.Occupied);
        Assert.Equal(160, summary.Kitchen.Pending);
        Assert.Equal(3, summary.Kitchen.OldestOrders.Count);
        Assert.Equal(2, summary.Kitchen.OldestOrders[0].ItemCount);
        Assert.Equal(159, summary.PayableOrders);
        Assert.Equal(600, summary.Reservations.Confirmed);
        Assert.Equal(15, summary.Reservations.Today);
        Assert.Equal(10, summary.Reservations.Upcoming.Count);
        Assert.Equal(25m, summary.Today.TotalRevenue);
        Assert.Equal(1, summary.Period.TotalOrders);

        foreach (var path in legacy)
        {
            readCommands.Reset();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            await Bytes(path);
            output.WriteLine($"{path}: SELECT={readCommands.Count}, reader={readCommands.ReaderMilliseconds:F1} ms, HTTP={watch.Elapsed.TotalMilliseconds:F1} ms");
        }

        using var invalid = await admin.GetAsync("/api/v1/reports/dashboard?periodDays=21");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var anonymous = factory.Client();
        using var unauthorized = await anonymous.GetAsync(dashboard);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
    }

    [LocalPostgresFact]
    public async Task Staff_filtered_lists_reach_old_payable_orders_and_upcoming_reservations_without_history()
    {
        await Sql("""
            INSERT INTO orden (id_usuario,tipo,estado,fecha_hora,total)
            SELECT 1,'ParaLlevar','Pagada','2026-10-04 16:00Z'::timestamptz + i * interval '1 minute',15
            FROM generate_series(1, 650) AS i;
            INSERT INTO orden (id_usuario,tipo,estado,fecha_hora,total)
            SELECT 1,'ParaLlevar','Pendiente','2026-10-03 16:00Z'::timestamptz + i * interval '1 minute',15
            FROM generate_series(1, 205) AS i;
            INSERT INTO orden (id_usuario,id_mesa,tipo,estado,fecha_hora,total,cuenta_solicitada,notas) VALUES
                (1,1,'Mesa','Servida','2020-10-01 16:00Z',25,true,'old payable'),
                (1,1,'Mesa','Servida','2026-10-05 12:00Z',25,false,'not requested'),
                (1,1,'Mesa','Lista','2026-10-05 12:00Z',25,true,'not served'),
                (1,NULL,'ParaLlevar','Pendiente','2026-10-05 12:00Z',0,false,'empty total'),
                (1,NULL,'ParaLlevar','Pendiente','2026-10-05 12:00Z',25,false,'payment exists');
            INSERT INTO pago(id_orden,id_usuario,monto,metodo,estado)
            SELECT id_orden,1,25,'Efectivo','Fallido' FROM orden WHERE notas='payment exists';
            INSERT INTO reserva(id_usuario,id_mesa,fecha_hora,cantidad_personas,estado)
            SELECT 1,1,'2025-01-01 16:00Z'::timestamptz + i * interval '1 hour',2,
                CASE WHEN i % 2 = 0 THEN 'Pendiente'::estado_reserva ELSE 'Confirmada'::estado_reserva END
            FROM generate_series(1, 620) AS i;
            INSERT INTO reserva(id_usuario,id_mesa,fecha_hora,cantidad_personas,estado) VALUES
                (1,1,'2026-10-07 15:59:59Z',2,'Pendiente'),
                (1,1,'2026-10-07 16:00:00Z',2,'Pendiente'),
                (1,1,'2026-10-07 17:00:00Z',2,'Confirmada');
            """);
        using var factory = new ApiFactory { DisposablePostgresConnection = connection };
        using var admin = factory.Client();
        admin.DefaultRequestHeaders.Authorization =
            new("Bearer", factory.Token(subject: "00000000-0000-0000-0000-000000000001"));

        var orderIds = new List<long>();
        for (var page = 1; page <= 3; page++)
        {
            using var response = await admin.GetAsync($"/api/v1/orders?pageNumber={page}&pageSize=100&eligibleForPayment=true");
            var result = await ReadHttp<JsonElement>(response, HttpStatusCode.OK);
            Assert.Equal(206, result.GetProperty("totalCount").GetInt32());
            orderIds.AddRange(result.GetProperty("items").EnumerateArray().Select(o => o.GetProperty("id").GetInt64()));
        }
        Assert.Equal(206, orderIds.Distinct().Count());
        Assert.Equal(Convert.ToInt64(await Sql("SELECT id_orden FROM orden WHERE notas='old payable'")), orderIds[^1]);

        using var original = await admin.GetAsync("/api/v1/reservations?status=Pending&pageSize=1");
        Assert.Equal(312, (await ReadHttp<JsonElement>(original, HttpStatusCode.OK)).GetProperty("totalCount").GetInt32());
        using var pending = await admin.GetAsync("/api/v1/reservations?status=Pending&startDate=2026-10-07T12:00:00-04:00&pageSize=15");
        var upcoming = await ReadHttp<JsonElement>(pending, HttpStatusCode.OK);
        Assert.Equal(1, upcoming.GetProperty("totalCount").GetInt32());
        Assert.Equal(DateTimeOffset.Parse("2026-10-07T16:00Z"), Assert.Single(upcoming.GetProperty("items").EnumerateArray())
            .GetProperty("reservationDateTime").GetDateTimeOffset());
        using var confirmed = await admin.GetAsync("/api/v1/reservations?status=Confirmed&startDate=2026-10-07T16:00:00Z&pageSize=15");
        Assert.Equal(1, (await ReadHttp<JsonElement>(confirmed, HttpStatusCode.OK)).GetProperty("totalCount").GetInt32());

        await Sql("""
            UPDATE reserva SET fecha_creacion = '2031-01-01 00:00Z'
            WHERE fecha_hora IN ('2026-10-07 15:59:59Z', '2026-10-07 16:00:00Z');
            """);
        var expectedDates = new[] { "2026-10-07T16:00:00Z", "2026-10-07T15:59:59Z" };
        for (var page = 1; page <= expectedDates.Length; page++)
        {
            using var response = await admin.GetAsync($"/api/v1/reservations?tableId=1&status=Pending&newestFirst=true&pageSize=1&pageNumber={page}");
            var result = await ReadHttp<JsonElement>(response, HttpStatusCode.OK);
            Assert.Equal(page, result.GetProperty("pageNumber").GetInt32());
            Assert.Equal(312, result.GetProperty("totalCount").GetInt32());
            Assert.Equal(DateTimeOffset.Parse(expectedDates[page - 1]), Assert.Single(result.GetProperty("items").EnumerateArray())
                .GetProperty("reservationDateTime").GetDateTimeOffset());
        }
    }

    [LocalPostgresFact]
    public async Task Script_is_atomic_repeatable_and_preserves_legacy_data_indexes_and_RLS()
    {
        var before = await Sql("SELECT count(*) FROM pg_indexes WHERE schemaname='public'");
        await Sql(Script);
        Assert.Equal(before, await Sql("SELECT count(*) FROM pg_indexes WHERE schemaname='public'"));
        Assert.Equal(1L, await Sql("SELECT count(*) FROM reserva WHERE id_usuario=1 AND nombre_contacto IS NULL"));
        Assert.Equal(1L, await Sql("SELECT count(*) FROM orden WHERE id_usuario=1 AND id_reserva IS NULL AND estado='Pagada'"));
        Assert.Equal(2L, await Sql("SELECT count(*) FROM pg_class WHERE relname IN ('reserva','orden') AND relrowsecurity"));
        Assert.Equal(2L, await Sql("SELECT count(*) FROM pg_indexes WHERE indexname IN ('idx_reserva_fecha','idx_reserva_mesa')"));
        Assert.Equal("YES", await Sql("SELECT is_nullable FROM information_schema.columns WHERE table_name='reserva' AND column_name='id_usuario'"));
        Assert.Equal("NO", await Sql("SELECT is_nullable FROM information_schema.columns WHERE table_name='reserva' AND column_name='id_mesa'"));
    }

    [LocalPostgresFact]
    public async Task Incompatible_existing_column_aborts_and_rolls_back_nullability_changes()
    {
        await Sql("ALTER TABLE reserva ALTER COLUMN id_usuario SET NOT NULL, ALTER COLUMN nombre_contacto TYPE varchar(149); ALTER TABLE orden ALTER COLUMN id_usuario SET NOT NULL;");
        Assert.Equal("P0001", (await Assert.ThrowsAsync<PostgresException>(() => Sql(Script))).SqlState);
        Assert.Equal(2L, await Sql("SELECT count(*) FROM information_schema.columns WHERE table_schema='public' AND table_name IN ('reserva','orden') AND column_name='id_usuario' AND is_nullable='NO'"));
        Assert.Equal(149, await Sql("SELECT character_maximum_length FROM information_schema.columns WHERE table_schema='public' AND table_name='reserva' AND column_name='nombre_contacto'"));
    }

    [LocalPostgresFact]
    public async Task Concurrent_guests_competing_for_one_table_create_only_one_reservation()
    {
        var when = GuestFixture.NoonInSantoDomingo(2);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = Enumerable.Range(0, 8).Select(async _ =>
        {
            using var scope = Scope(); await start.Task;
            return await scope.ServiceProvider.GetRequiredService<IGuestReservationService>().CreateAsync(Request(when));
        }).ToArray();
        start.SetResult(); var results = await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Single(results, r => r.IsSuccess); Assert.Equal(7, results.Count(r => r.IsFailure));
        Assert.Equal(1L, await Sql("SELECT count(*) FROM reserva WHERE id_usuario IS NULL"));
        Assert.Equal("Disponible", await Sql("SELECT estado::text FROM mesa WHERE id_mesa=1"));
    }

    [LocalPostgresFact]
    public async Task Concurrent_preorders_are_unique_persist_after_reload_and_do_not_enter_kitchen()
    {
        var r = await Reserve(); var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = Enumerable.Range(0, 8).Select(async _ =>
        {
            using var scope = Scope(); await start.Task;
            return await scope.ServiceProvider.GetRequiredService<IPreOrderService>().CreateAsync(r.Reservation.Id, r.AccessToken, Items);
        }).ToArray();
        start.SetResult(); var results = await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Single(results, x => x.IsSuccess); Assert.All(results.Where(x => x.IsFailure), x => Assert.Equal("A preorder already exists for this reservation.", x.Error));
        using var read = Scope();
        var saved = await read.ServiceProvider.GetRequiredService<IPreOrderService>().GetAsync(r.Reservation.Id, r.AccessToken);
        Assert.Equal(25m, saved.Value!.Total); Assert.Equal(OrderStatus.PreOrdered, saved.Value.Status);
        var orders = read.ServiceProvider.GetRequiredService<IOrderRepository>();
        Assert.Empty(await orders.GetKitchenOrdersAsync()); Assert.False(await orders.HasActiveOrdersAsync(1, 0));
        Assert.Equal("Disponible", await Sql("SELECT estado::text FROM mesa WHERE id_mesa=1"));
    }

    [LocalPostgresFact]
    public async Task Cancellation_is_transactional_and_preserves_occupied_table_and_history()
    {
        var r = await Reserve();
        using (var scope = Scope()) Assert.True((await scope.ServiceProvider.GetRequiredService<IPreOrderService>().CreateAsync(r.Reservation.Id, r.AccessToken, Items)).IsSuccess);
        await Sql("UPDATE mesa SET estado='Ocupada' WHERE id_mesa=1");
        using (var scope = Scope()) Assert.True((await scope.ServiceProvider.GetRequiredService<IReservationService>().ChangeStatusAsync(r.Reservation.Id, new() { Status = ReservationStatus.Cancelled })).IsSuccess);
        Assert.Equal("Cancelada", await Sql("SELECT estado::text FROM orden WHERE id_reserva IS NOT NULL"));
        Assert.Equal("Ocupada", await Sql("SELECT estado::text FROM mesa WHERE id_mesa=1"));
        Assert.Equal(1L, await Sql("SELECT count(*) FROM detalle_orden"));
    }

    [LocalPostgresFact]
    public async Task Database_enforces_uniqueness_ownership_contact_and_credential_pairs()
    {
        var r = await Reserve();
        using (var scope = Scope()) Assert.True((await scope.ServiceProvider.GetRequiredService<IPreOrderService>().CreateAsync(r.Reservation.Id, r.AccessToken, Items)).IsSuccess);
        var duplicate = await Assert.ThrowsAsync<PostgresException>(() => Sql($"INSERT INTO orden(id_mesa,id_reserva,estado,origen,tipo) VALUES (1,{r.Reservation.Id},'Preordenada','Web','Mesa')"));
        Assert.Equal("23505", duplicate.SqlState);
        foreach (var sql in new[]
        {
            "INSERT INTO orden(id_mesa) VALUES (1)",
            "UPDATE orden SET estado='Pendiente' WHERE id_reserva IS NOT NULL",
            "UPDATE orden SET cuenta_solicitada=true WHERE id_reserva IS NOT NULL",
            "UPDATE reserva SET nombre_contacto=' ' WHERE id_usuario IS NULL",
            "UPDATE reserva SET telefono_contacto=NULL WHERE id_usuario IS NULL",
            "UPDATE reserva SET token_acceso_expira=NULL WHERE id_usuario IS NULL",
            "UPDATE reserva SET token_acceso_hash=NULL,token_acceso_expira=NULL WHERE id_usuario IS NULL"
        }) Assert.Equal("23514", (await Assert.ThrowsAsync<PostgresException>(() => Sql(sql))).SqlState);
        var restrictedDelete = await Assert.ThrowsAsync<PostgresException>(() => Sql("DELETE FROM reserva WHERE id_usuario IS NULL"));
        Assert.Contains(restrictedDelete.SqlState, new[] { "23503", "23001" });
        Assert.Equal("fk_orden_reserva", restrictedDelete.ConstraintName);
    }

    [LocalPostgresFact]
    public async Task Failed_edit_save_rolls_back_both_reservation_and_preorder()
    {
        var r = await Reserve();
        using (var s = Scope()) Assert.True((await s.ServiceProvider.GetRequiredService<IPreOrderService>().CreateAsync(r.Reservation.Id, r.AccessToken, Items)).IsSuccess);
        await Sql("INSERT INTO mesa(numero,capacidad) VALUES (2,12)");
        var before = await Sql("SELECT jsonb_build_object('r',(SELECT jsonb_agg(to_jsonb(r)) FROM reserva r),'o',(SELECT jsonb_agg(to_jsonb(o)) FROM orden o),'a',(SELECT jsonb_agg(to_jsonb(a)) FROM auditoria a))::text");
        // Failure injection only in this disposable local database, deferred until COMMIT.
        await Sql("CREATE FUNCTION reject_test_edit() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'test edit rollback'; END $$; CREATE CONSTRAINT TRIGGER reject_test_edit AFTER UPDATE ON reserva DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION reject_test_edit();");
        using (var s = Scope()) await Assert.ThrowsAsync<PostgresException>(() => s.ServiceProvider.GetRequiredService<IGuestReservationService>().UpdateAsync(r.Reservation.Id, r.AccessToken,
            new() { NumberOfPeople = 8, Notes = "Must roll back" }));
        Assert.Equal(before, await Sql("SELECT jsonb_build_object('r',(SELECT jsonb_agg(to_jsonb(r)) FROM reserva r),'o',(SELECT jsonb_agg(to_jsonb(o)) FROM orden o),'a',(SELECT jsonb_agg(to_jsonb(a)) FROM auditoria a))::text"));
    }

    [LocalPostgresFact]
    public async Task Concurrent_edits_competing_for_one_slot_have_one_winner()
    {
        var date = GuestFixture.NoonInSantoDomingo(6);
        var first = await Reserve(date); var second = await Reserve(date.AddHours(2));
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = new[] { first, second }.Select(async r =>
        {
            using var s = Scope(); await start.Task;
            return await s.ServiceProvider.GetRequiredService<IGuestReservationService>().UpdateAsync(r.Reservation.Id, r.AccessToken, new() { ReservationDateTime = date.AddDays(1) });
        }).ToArray();
        start.SetResult(); var results = await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Single(results, x => x.IsSuccess); Assert.Single(results, x => x.IsFailure);
    }

    [LocalPostgresFact]
    public async Task Availability_uses_real_Postgres_overlap_status_capacity_and_contiguous_intervals()
    {
        var date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(4));
        var start = new DateTimeOffset(date.ToDateTime(new TimeOnly(12, 0)), TimeSpan.FromHours(-4)).ToUniversalTime();
        var r = await Reserve(start);
        async Task<IReadOnlyList<ReservationAvailabilityDto>> Read(DateOnly day, int people = 2, bool own = false)
        {
            using var scope = Scope();
            var result = await scope.ServiceProvider.GetRequiredService<IGuestReservationService>().GetAvailabilityAsync(
                new() { Date = day, NumberOfPeople = people, ReservationId = own ? r.Reservation.Id : null }, own ? r.AccessToken : null);
            Assert.True(result.IsSuccess, result.Error); return result.Value!;
        }
        foreach (var status in new[] { "Pendiente", "Confirmada", "Cancelada", "Completada" })
        {
            await Sql($"UPDATE reserva SET estado='{status}' WHERE id_usuario IS NULL");
            var slots = await Read(date);
            Assert.Equal(status == "Cancelada", slots.Single(s => s.Time == "12:00").Available);
            Assert.Equal(status == "Cancelada", slots.Single(s => s.Time == "13:30").Available);
            Assert.True(slots.Single(s => s.Time == "14:00").Available);
        }
        await Sql("UPDATE reserva SET estado='Pendiente' WHERE id_usuario IS NULL");
        Assert.True((await Read(date, own: true)).Single(s => s.Time == "12:00").Available);
        Assert.All(await Read(date.AddDays(1)), s => Assert.True(s.Available));
        Assert.All(await Read(date, 5), s => Assert.False(s.Available));
        Assert.True((await Read(date)).Single(s => s.Time == "18:00").Available);
        Assert.True((await Reserve(start.AddHours(2))).Reservation.Id > 0);
        // A competing write after the advisory read must still be rejected by creation.
        Assert.True((await Reserve(start.AddHours(6))).Reservation.Id > 0);
        using (var scope = Scope()) Assert.True((await scope.ServiceProvider.GetRequiredService<IGuestReservationService>().CreateAsync(Request(start.AddHours(6)))).IsFailure);
        await Sql("UPDATE mesa SET estado='FueraServicio' WHERE id_mesa=1");
        Assert.All(await Read(date.AddDays(1)), s => Assert.False(s.Available));
    }

    [LocalPostgresFact]
    public async Task Availability_reads_all_slots_in_bulk_and_preserves_early_reception_and_interval_edges()
    {
        clock.Now = DateTimeOffset.Parse("2026-10-05T17:00:00Z");
        await Sql("""
            INSERT INTO mesa(numero,capacidad,estado) VALUES (2,6,'Ocupada'), (3,8,'FueraServicio'), (4,1,'Disponible');
            INSERT INTO reserva(id_usuario,id_mesa,fecha_hora,cantidad_personas,estado,fecha_actualizacion) VALUES
                (1,1,'2026-10-06 10:00-04',2,'Confirmada','2026-10-05 12:00-04'),
                (1,1,'2026-10-06 11:30-04',2,'Pendiente','2026-10-05 12:00-04'),
                (1,2,'2026-10-06 14:00-04',2,'Completada','2026-10-06 11:45-04'),
                (1,1,'2026-10-06 18:00-04',2,'Cancelada','2026-10-05 12:00-04');
            """);
        using var scope = Scope();
        var service = scope.ServiceProvider.GetRequiredService<IGuestReservationService>();
        readCommands.Reset();
        var result = await service.GetAvailabilityAsync(new() { Date = new DateOnly(2026, 10, 6), NumberOfPeople = 2 });

        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal(13, result.Value!.Count);
        Assert.Equal(new[] { "12:00", "12:30", "13:00" }, result.Value.Where(slot => !slot.Available).Select(slot => slot.Time));
        Assert.Equal(2, readCommands.Count);

        await Sql("DELETE FROM reserva WHERE estado = 'Pendiente'");
        var contiguous = await service.GetAvailabilityAsync(new() { Date = new DateOnly(2026, 10, 6), NumberOfPeople = 2 });
        Assert.All(contiguous.Value!, slot => Assert.True(slot.Available));
    }

    [LocalPostgresFact]
    public async Task Concurrent_staff_preorder_activations_have_one_winner_satisfy_checks_and_enter_kitchen()
    {
        var r = await Reserve();
        using (var s = Scope())
            Assert.True((await s.ServiceProvider.GetRequiredService<IPreOrderService>().CreateAsync(r.Reservation.Id, r.AccessToken, Items)).IsSuccess);
        clock.Now = r.Reservation.ReservationDateTime;

        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = Enumerable.Range(0, 8).Select(async _ =>
        {
            using var scope = Scope(); await start.Task;
            return await scope.ServiceProvider.GetRequiredService<IReservationService>().ActivatePreOrderAsync(r.Reservation.Id, 1);
        }).ToArray();
        start.SetResult();
        var results = await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(30));

        var winner = Assert.Single(results, x => x.IsSuccess).Value!;
        Assert.Equal(7, results.Count(x => x.IsFailure));
        Assert.Equal(OrderStatus.Pending, winner.Status);
        Assert.Equal(1L, winner.UserId);
        Assert.Equal(25m, winner.Total);
        Assert.Equal("Completada", await Sql($"SELECT estado::text FROM reserva WHERE id_reserva={r.Reservation.Id}"));
        Assert.Equal("Ocupada", await Sql("SELECT estado::text FROM mesa WHERE id_mesa=1"));
        Assert.Equal("Pendiente", await Sql($"SELECT estado::text FROM orden WHERE id_reserva={r.Reservation.Id}"));
        using var read = Scope();
        Assert.Single(await read.ServiceProvider.GetRequiredService<IOrderRepository>().GetKitchenOrdersAsync());
    }

    [LocalPostgresFact]
    public async Task Early_reception_cannot_displace_previous_booking_and_received_party_keeps_its_slot()
    {
        var start = GuestFixture.NoonInSantoDomingo(1);
        var earlier = await Reserve(start);
        var next = await Reserve(start.AddHours(2));
        clock.Now = start.AddHours(2).AddMinutes(-30);
        using (var scope = Scope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IReservationService>();
            Assert.Equal("The table already has an overlapping reservation.", (await service.ReceiveAsync(next.Reservation.Id, 1)).Error);
            Assert.True((await service.ChangeStatusAsync(earlier.Reservation.Id, new() { Status = ReservationStatus.Cancelled })).IsSuccess);
        }
        using (var scope = Scope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IReservationService>();
            Assert.True((await service.ReceiveAsync(next.Reservation.Id, 1)).IsSuccess);
        }
        using (var scope = Scope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IReservationRepository>();
            Assert.True(await repository.HasOverlapAsync(1, start.AddMinutes(90), start.AddHours(2)));
            Assert.True(await repository.HasOverlapAsync(1, start.AddHours(2), start.AddHours(4)));
            Assert.False(await repository.HasOverlapAsync(1, start.AddHours(4), start.AddHours(6)));
        }
        using (var scope = Scope())
        {
            var orders = scope.ServiceProvider.GetRequiredService<IOrderService>();
            var tables = scope.ServiceProvider.GetRequiredService<ITableRepository>();
            Assert.Empty(await tables.GetAvailableAsync());
            Assert.Equal("The selected table is not available.", (await orders.CreateOrderAsync(TableOrder())).Error);
        }

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var linked = Enumerable.Range(0, 2).Select(async _ =>
        {
            using var scope = Scope(); await gate.Task;
            return await scope.ServiceProvider.GetRequiredService<IOrderService>().CreateOrderAsync(TableOrder(next.Reservation.Id));
        }).ToArray();
        gate.SetResult();
        var results = await Task.WhenAll(linked).WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Single(results, r => r.IsSuccess);
        Assert.Single(results, r => r.Error == "An order already exists for this reservation.");
        Assert.Equal("Ocupada", await Sql("SELECT estado::text FROM mesa WHERE id_mesa=1"));
    }

    [LocalPostgresFact]
    public async Task Early_payment_is_rejected_while_cancellation_and_kitchen_compete()
    {
        long id;
        long version;
        using (var scope = Scope())
        {
            var result = await scope.ServiceProvider.GetRequiredService<IOrderService>().CreateOrderAsync(TableOrder());
            Assert.True(result.IsSuccess, result.Error);
            id = result.Value!.Id;
            version = result.Value.Version;
        }
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<bool> Run(Func<IServiceProvider, Task<bool>> action)
        {
            using var scope = Scope();
            await gate.Task;
            try { return await action(scope.ServiceProvider); }
            catch (Exception e) when (e is DbUpdateConcurrencyException or BusinessRuleException) { return false; }
        }
        var payment = Run(async services => (await services.GetRequiredService<IPaymentService>().ProcessPaymentAsync(
            new ProcessPaymentRequestDto { OrderId = id, UserId = 1, Amount = 12.50m, Method = PaymentMethod.Cash })).IsSuccess);
        var cancel = Run(async services => (await services.GetRequiredService<IOrderService>().UpdateStatusAsync(
            id, new() { Status = OrderStatus.Cancelled, Version = version })).IsSuccess);
        var kitchen = Run(async services => (await services.GetRequiredService<IKitchenService>().MarkInPreparationAsync(id)).IsSuccess);
        gate.SetResult();
        await Task.WhenAll(payment, cancel, kitchen).WaitAsync(TimeSpan.FromSeconds(20));

        var status = await Sql($"SELECT estado::text FROM orden WHERE id_orden={id}");
        var payments = await Sql($"SELECT count(*) FROM pago WHERE id_orden={id}");
        Assert.False(await payment);
        Assert.NotEqual(await cancel, await kitchen);
        Assert.Equal(await cancel ? "Cancelada" : "EnPreparacion", status);
        Assert.Equal(0L, payments);
        Assert.Equal(await cancel ? "Disponible" : "Ocupada", await Sql("SELECT estado::text FROM mesa WHERE id_mesa=1"));
    }

    private static CreateOrderRequestDto TableOrder(long? reservationId = null) => new()
    {
        UserId = 1, TableId = 1, ReservationId = reservationId, Origin = OrderOrigin.Desktop,
        Type = OrderType.Table, Items = [new() { ProductId = 1, Quantity = 1 }]
    };

    [LocalPostgresFact]
    public async Task Concurrent_payments_record_one_sale_and_release_table_once()
    {
        long id;
        using (var scope = Scope())
        {
            var orders = scope.ServiceProvider.GetRequiredService<IOrderService>();
            var order = await orders.CreateOrderAsync(TableOrder());
            Assert.True(order.IsSuccess, order.Error);
            id = order.Value!.Id;
        }
        await Sql($"UPDATE orden SET estado='Servida', cuenta_solicitada=true WHERE id_orden={id}");
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var contenders = Enumerable.Range(0, 4).Select(async _ =>
        {
            using var scope = Scope();
            await gate.Task;
            try
            {
                return (await scope.ServiceProvider.GetRequiredService<IPaymentService>().ProcessPaymentAsync(
                    new() { OrderId = id, UserId = 1, Amount = 12.50m, Method = PaymentMethod.Cash })).IsSuccess;
            }
            catch (DbUpdateConcurrencyException) { return false; }
            catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: "23505" }) { return false; }
        }).ToArray();
        gate.SetResult();
        Assert.Single(await Task.WhenAll(contenders).WaitAsync(TimeSpan.FromSeconds(20)), succeeded => succeeded);
        Assert.Equal(1L, await Sql($"SELECT count(*) FROM pago WHERE id_orden={id} AND estado='Completado'"));
        Assert.Equal("Pagada", await Sql($"SELECT estado::text FROM orden WHERE id_orden={id}"));
        Assert.Equal("Disponible", await Sql("SELECT estado::text FROM mesa WHERE id_mesa=1"));
    }

    [LocalPostgresFact]
    public async Task Sales_use_completed_payment_date_and_half_open_local_days_without_duplicating_revenue()
    {
        await Sql("""
            INSERT INTO orden(id_orden,id_usuario,id_mesa,estado,fecha_hora,total) VALUES
                (101,1,1,'Pagada','2026-11-17 20:00-04',30),
                (102,1,1,'Pagada','2026-11-18 10:00-04',12.50),
                (103,1,1,'Pagada','2026-11-18 10:00-04',90),
                (104,1,1,'Pagada','2026-11-18 10:00-04',80),
                (105,1,1,'Pagada','2026-11-18 10:00-04',70),
                (106,1,1,'Pagada','2026-11-18 10:00-04',60);
            INSERT INTO detalle_orden(id_orden,id_producto,cantidad,precio_unitario,subtotal) VALUES
                (101,1,2,12.50,25), (101,2,1,5,5), (102,1,1,12.50,12.50),
                (103,1,9,10,90), (104,1,8,10,80), (105,1,7,10,70), (106,1,6,10,60);
            INSERT INTO pago(id_orden,id_usuario,monto,metodo,estado,fecha_pago) VALUES
                (101,1,30,'Efectivo','Completado','2026-11-18 00:00-04'),
                (102,1,12.50,'Efectivo','Completado','2026-11-19 00:00-04'),
                (103,1,90,'Efectivo','Fallido','2026-11-18 09:00-04'),
                (104,1,80,'Efectivo','Pendiente','2026-11-18 09:00-04'),
                (105,1,70,'Efectivo','Reembolsado','2026-11-18 09:00-04');
            """);
        var today = DateTimeOffset.Parse("2026-11-18T04:00:00Z");
        using var scope = Scope();
        var reports = scope.ServiceProvider.GetRequiredService<IReportRepository>();
        var sales = await reports.GetSalesReportAsync(today, today.AddDays(1));
        Assert.Equal(1, sales.TotalOrders);
        Assert.Equal(30m, sales.TotalRevenue);
        Assert.Collection(sales.TopSellingProducts,
            first => { Assert.Equal(1, first.ProductId); Assert.Equal(2, first.QuantitySold); Assert.Equal(25m, first.Revenue); },
            second => { Assert.Equal(2, second.ProductId); Assert.Equal(5m, second.Revenue); });
        var top = await reports.GetTopSellingProductsAsync(today, today.AddDays(1), 1);
        Assert.Equal(1, Assert.Single(top).ProductId);
        var limited = await reports.GetSalesReportAsync(today, today.AddDays(1), productLimit: 1);
        Assert.Equal(30m, limited.TotalRevenue);
        Assert.Single(limited.TopSellingProducts);
        var tomorrow = await reports.GetSalesReportAsync(today.AddDays(1), today.AddDays(2));
        Assert.Equal(1, tomorrow.TotalOrders);
        Assert.Equal(12.50m, tomorrow.TotalRevenue);
        var yesterday = await reports.GetSalesReportAsync(today.AddDays(-1), today);
        Assert.Equal(0, yesterday.TotalOrders);
        Assert.Equal(0m, yesterday.TotalRevenue);
        Assert.Empty(yesterday.TopSellingProducts);
    }

    [LocalPostgresFact]
    public async Task Http_workflows_use_real_roles_reservations_orders_payments_and_audit_in_Postgres()
    {
        await Sql("""
            INSERT INTO rol(id_rol,nombre) VALUES (11,'Mesero'),(12,'Cocinero'),(13,'Cajero');
            INSERT INTO usuario(id_usuario,id_rol,auth_user_id,nombre,apellido,email) VALUES
                (11,11,'00000000-0000-0000-0000-000000000011','Waiter','Test','waiter@example.invalid'),
                (12,12,'00000000-0000-0000-0000-000000000012','Kitchen','Test','kitchen@example.invalid'),
                (13,13,'00000000-0000-0000-0000-000000000013','Cashier','Test','cashier@example.invalid');
            """);
        using var factory = new ApiFactory
        {
            DisposablePostgresConnection = connection,
            ConfigureBackend = services => services.AddSingleton<TimeProvider>(clock),
        };
        using var web = factory.Client();
        using var admin = Staff(1);
        using var waiter = Staff(11);
        using var kitchen = Staff(12);
        using var cashier = Staff(13);
        var firstSlot = GuestFixture.NoonInSantoDomingo(1);

        HttpClient Staff(int id)
        {
            var client = factory.Client();
            client.DefaultRequestHeaders.Authorization =
                new("Bearer", factory.Token(subject: $"00000000-0000-0000-0000-{id:D12}"));
            return client;
        }

        async Task<OrderDto> GetOrder(long id) => await ReadHttp<OrderDto>(
            await waiter.GetAsync($"/api/v1/orders/{id}"), HttpStatusCode.OK);

        async Task CookAndPay(OrderDto order)
        {
            using var queue = await kitchen.GetAsync("/api/v1/kitchen/orders");
            Assert.Contains(await ReadHttp<OrderDto[]>(queue, HttpStatusCode.OK), candidate => candidate.Id == order.Id);
            var kitchenPath = $"/api/v1/kitchen/orders/{order.Id}";
            using var starting = await kitchen.PatchAsync(kitchenPath + "/in-preparation", null);
            Assert.Equal(OrderStatus.InPreparation, (await ReadHttp<OrderDto>(starting, HttpStatusCode.OK)).Status);
            using var ready = await kitchen.PatchAsync(kitchenPath + "/ready", null);
            var prepared = await ReadHttp<OrderDto>(ready, HttpStatusCode.OK);
            Assert.Equal(OrderStatus.Ready, prepared.Status);
            Assert.Equal(OrderStatus.Ready, (await GetOrder(order.Id)).Status);
            using var serving = await waiter.PatchAsJsonAsync($"/api/v1/orders/{order.Id}/status",
                new { status = "Served", version = prepared.Version });
            var served = await ReadHttp<OrderDto>(serving, HttpStatusCode.OK);
            using var asking = await waiter.PostAsJsonAsync($"/api/v1/orders/{order.Id}/request-account",
                new { accountRequested = true, version = served.Version });
            Assert.True((await ReadHttp<OrderDto>(asking, HttpStatusCode.OK)).AccountRequested);
            using var payable = await cashier.GetAsync($"/api/v1/orders?eligibleForPayment=true&orderId={order.Id}");
            Assert.Equal(1, (await ReadHttp<JsonElement>(payable, HttpStatusCode.OK)).GetProperty("totalCount").GetInt32());
            using var forbidden = await waiter.PostAsJsonAsync("/api/v1/payments",
                new { orderId = order.Id, amount = order.Total, method = "Cash" });
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
            using var oversizedReference = await cashier.PostAsJsonAsync("/api/v1/payments",
                new { orderId = order.Id, amount = order.Total, method = "Cash", reference = new string('R', 151) });
            Assert.Equal(HttpStatusCode.BadRequest, oversizedReference.StatusCode);
            Assert.Equal(OrderStatus.Served, (await GetOrder(order.Id)).Status);
            var reference = new string('R', 150);
            using var payment = await cashier.PostAsJsonAsync("/api/v1/payments",
                new { orderId = order.Id, amount = order.Total, method = "Cash", reference });
            var paid = await ReadHttp<PaymentDto>(payment, HttpStatusCode.Created);
            Assert.Equal(13, paid.UserId);
            Assert.Equal(order.Total, paid.Amount);
            Assert.Equal(reference, paid.Reference);
            Assert.Equal(OrderStatus.Paid, (await GetOrder(order.Id)).Status);
            using var paidQueue = await cashier.GetAsync($"/api/v1/orders?eligibleForPayment=true&orderId={order.Id}");
            Assert.Equal(0, (await ReadHttp<JsonElement>(paidQueue, HttpStatusCode.OK)).GetProperty("totalCount").GetInt32());
            Assert.Equal("Disponible", await Sql("SELECT estado::text FROM mesa WHERE id_mesa=1"));
        }

        async Task<GuestReservationCreatedDto> Book(DateTimeOffset slot)
        {
            using var response = await web.PostAsJsonAsync("/api/v1/public/reservations", Request(slot));
            return await ReadHttp<GuestReservationCreatedDto>(response, HttpStatusCode.Created);
        }

        // A: public preorder is activated in place, keeping identity, prices and guest access.
        var first = await Book(firstSlot);
        web.DefaultRequestHeaders.Add("X-Reservation-Token", first.AccessToken);
        var firstPath = $"/api/v1/reservations/{first.Reservation.Id}";
        using var preorderResponse = await web.PostAsJsonAsync($"/api/v1/public/reservations/{first.Reservation.Id}/preorder", Items);
        var preorder = await ReadHttp<PreOrderDto>(preorderResponse, HttpStatusCode.Created);
        Assert.Equal(25m, preorder.Total);
        using var queue = await kitchen.GetAsync("/api/v1/kitchen/orders");
        Assert.DoesNotContain(await ReadHttp<OrderDto[]>(queue, HttpStatusCode.OK), order => order.Id == preorder.Id);
        await Sql("UPDATE producto SET precio=99 WHERE id_producto=1");
        clock.Now = firstSlot;
        using var activation = await waiter.PostAsync(firstPath + "/activate-preorder", null);
        var activated = await ReadHttp<OrderDto>(activation, HttpStatusCode.OK);
        Assert.Equal(preorder.Id, activated.Id);
        Assert.Equal(first.Reservation.Id, activated.ReservationId);
        Assert.Equal(preorder.Total, activated.Total);
        Assert.Equal(12.50m, Assert.Single(activated.Details).UnitPrice);
        using var publicPreorder = await web.GetAsync($"/api/v1/public/reservations/{first.Reservation.Id}/preorder");
        Assert.Equal(preorder.Id, (await ReadHttp<PreOrderDto>(publicPreorder, HttpStatusCode.OK)).Id);
        await CookAndPay(activated);

        // B: after reception, only one linked order can be created and it stays internal.
        var second = await Book(firstSlot.AddHours(2));
        var secondPath = $"/api/v1/reservations/{second.Reservation.Id}";
        clock.Now = firstSlot.AddHours(2);
        using var reception = await waiter.PostAsync(secondPath + "/receive", null);
        Assert.Equal(ReservationStatus.Completed, (await ReadHttp<ReservationDto>(reception, HttpStatusCode.OK)).Status);
        var linkedRequest = new
        {
            reservationId = second.Reservation.Id, type = "Table", origin = "Web",
            items = new[] { new { productId = 1, quantity = 1, note = "Staff-only note" } }
        };
        using var linkedResponse = await waiter.PostAsJsonAsync("/api/v1/orders", linkedRequest);
        var linked = await ReadHttp<OrderDto>(linkedResponse, HttpStatusCode.Created);
        Assert.Equal(second.Reservation.Id, linked.ReservationId);
        Assert.Equal(OrderOrigin.Desktop, linked.Origin);
        using var duplicate = await waiter.PostAsJsonAsync("/api/v1/orders", linkedRequest);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        web.DefaultRequestHeaders.Remove("X-Reservation-Token");
        web.DefaultRequestHeaders.Add("X-Reservation-Token", second.AccessToken);
        using var lookup = await web.GetAsync($"/api/v1/public/reservations/{second.Reservation.Id}/preorder");
        Assert.Equal(HttpStatusCode.NotFound, lookup.StatusCode);
        Assert.DoesNotContain("Staff-only note", await lookup.Content.ReadAsStringAsync());
        await CookAndPay(linked);

        // C: invalid inputs return 400 without occupying the table or inserting an order.
        var orderCount = await Sql("SELECT count(*) FROM orden");
        foreach (var items in new[] { "null", "[null]", "[{\"productId\":1,\"quantity\":2147483647}]" })
        {
            using var body = new StringContent($$"""{"tableId":1,"type":"Table","items":{{items}}}""",
                System.Text.Encoding.UTF8, "application/json");
            using var invalid = await waiter.PostAsync("/api/v1/orders", body);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }
        Assert.Equal(orderCount, await Sql("SELECT count(*) FROM orden"));
        Assert.Equal("Disponible", await Sql("SELECT estado::text FROM mesa WHERE id_mesa=1"));
        using var directResponse = await waiter.PostAsJsonAsync("/api/v1/orders",
            new { tableId = 1, type = "Table", items = new[] { new { productId = 1, quantity = 1 } } });
        await CookAndPay(await ReadHttp<OrderDto>(directResponse, HttpStatusCode.Created));

        // D: a takeaway can advance to preparation and be paid before serving, without a table.
        using var takeawayResponse = await waiter.PostAsJsonAsync("/api/v1/orders",
            new { type = "TakeAway", items = new[] { new { productId = 1, quantity = 1 } } });
        var takeaway = await ReadHttp<OrderDto>(takeawayResponse, HttpStatusCode.Created);
        Assert.Null(takeaway.TableId);
        using var preparing = await kitchen.PatchAsync($"/api/v1/kitchen/orders/{takeaway.Id}/in-preparation", null);
        Assert.Equal(OrderStatus.InPreparation, (await ReadHttp<OrderDto>(preparing, HttpStatusCode.OK)).Status);
        using var earlyPayment = await cashier.PostAsJsonAsync("/api/v1/payments",
            new { orderId = takeaway.Id, amount = takeaway.Total, method = "Cash" });
        Assert.Equal(HttpStatusCode.Created, earlyPayment.StatusCode);
        Assert.Equal(OrderStatus.Paid, (await GetOrder(takeaway.Id)).Status);

        // E: real admin writes and audit reads in the disposable database.
        using var denied = await waiter.GetAsync("/api/v1/audits");
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var categoryResponse = await admin.PostAsJsonAsync("/api/v1/categories", new { name = "Audit category" });
        var category = await ReadHttp<CategoryDto>(categoryResponse, HttpStatusCode.Created);
        using var fetched = await admin.GetAsync($"/api/v1/categories/{category.Id}");
        Assert.Equal(category.Name, (await ReadHttp<CategoryDto>(fetched, HttpStatusCode.OK)).Name);
        using var audit = await admin.GetAsync("/api/v1/audits?entity=Category");
        Assert.Equal(HttpStatusCode.OK, audit.StatusCode);
        Assert.Contains("Category", await audit.Content.ReadAsStringAsync());
    }

    private static readonly JsonSerializerOptions HttpJson = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private static async Task<T> ReadHttp<T>(HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.True(response.StatusCode == expected,
            $"Expected {expected}, received {response.StatusCode} from {response.RequestMessage?.RequestUri?.AbsolutePath}.");
        return (await response.Content.ReadFromJsonAsync<T>(HttpJson))!;
    }

    public async Task DisposeAsync()
    {
        if (provider is not null) await provider.DisposeAsync();
        if (!created) return;
        // Only the random database created by this fixture on the validated local host.
        await using var c = new NpgsqlConnection(adminConnection); await c.OpenAsync();
        await new NpgsqlCommand($"DROP DATABASE {database} WITH (FORCE)", c).ExecuteNonQueryAsync();
    }
}
