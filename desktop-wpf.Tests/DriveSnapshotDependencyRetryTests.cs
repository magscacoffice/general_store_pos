using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using KhanBabaPos.Wpf.Data;
using KhanBabaPos.Wpf.Services;
using Xunit;

namespace KhanBabaPos.Wpf.Tests;

/// <summary>
/// Exercises a real schema-v18 merge retry, rather than only testing the
/// predicate which identifies a missing supplier/customer dependency.
/// </summary>
public sealed class DriveSnapshotDependencyRetryTests
{
    private readonly AccessService _access;

    public DriveSnapshotDependencyRetryTests()
    {
        var accessPath = Path.Combine(Path.GetTempPath(),
            "khan-baba-drive-retry-access-" + Guid.NewGuid().ToString("N") + ".dat");
        _access = new AccessService(accessPath);
        _access.ProvisionFirstAdmin("drive-test-admin", "Drive Test Admin", "DriveTest!2026");
        AccessService.RegisterProcess(_access);
    }

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory);
             directory is not null;
             directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "lib", "db_helper.dart")))
                return directory.FullName;
        }

        throw new DirectoryNotFoundException("Could not locate lib/db_helper.dart.");
    }

    private static async Task<string> CreateSchemaV18DatabaseAsync()
    {
        var dart = await File.ReadAllTextAsync(
            Path.Combine(FindRepositoryRoot(), "lib", "db_helper.dart"));
        var createStart = dart.IndexOf("version: 18,", StringComparison.Ordinal);
        var upgradeStart = dart.IndexOf(
            "onUpgrade: (db, oldVersion, newVersion)", createStart, StringComparison.Ordinal);
        Assert.True(createStart >= 0 && upgradeStart > createStart,
            "Could not locate schema-v18 onCreate DDL.");

        var createSection = dart[createStart..upgradeStart];
        var statements = Regex.Matches(createSection, @"'''(?<sql>[\s\S]*?)'''")
            .Select(match => match.Groups["sql"].Value.Trim())
            .Where(sql => sql.StartsWith("CREATE TABLE", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        Assert.Equal(17, statements.Length);

        var path = Path.Combine(Path.GetTempPath(),
            "khan-baba-drive-retry-" + Guid.NewGuid().ToString("N") + ".db");
        await using var connection = new SqliteConnection(
            new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        await connection.OpenAsync();
        foreach (var statement in statements)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = statement;
            await command.ExecuteNonQueryAsync();
        }
        await using var version = connection.CreateCommand();
        version.CommandText = "PRAGMA user_version=18;";
        await version.ExecuteNonQueryAsync();
        return path;
    }

    private static async Task SeedSourcePurchaseAsync(string path)
    {
        await using var connection = new SqliteConnection(
            new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        await using (var product = connection.CreateCommand())
        {
            product.Transaction = (SqliteTransaction)transaction;
            product.CommandText = """
                INSERT INTO products(name,barcode,price,purchasePrice,wholesalePrice,damaged_quantity,quantity,is_active,stock_unit)
                VALUES('Retry Test Product','DEP-RETRY-1',20,10,15,0,8,1,'pcs');
                SELECT last_insert_rowid();
                """;
            var productId = Convert.ToInt64(await product.ExecuteScalarAsync());

            await using var supplier = connection.CreateCommand();
            supplier.Transaction = (SqliteTransaction)transaction;
            supplier.CommandText = """
                INSERT INTO parties(name,phone,type,customer_type,sync_id,balance)
                VALUES('Retry Test Supplier','03000000001','supplier',NULL,'retry-supplier-sync',0);
                SELECT last_insert_rowid();
                """;
            var supplierId = Convert.ToInt64(await supplier.ExecuteScalarAsync());

            await using var purchase = connection.CreateCommand();
            purchase.Transaction = (SqliteTransaction)transaction;
            purchase.CommandText = """
                INSERT INTO purchases
                    (product_id,product_name,barcode,quantity,unit_cost,total_cost,supplier_id,
                     sync_id,supplier_sync_id,date)
                VALUES($product,'Retry Test Product','DEP-RETRY-1',2,10,20,$supplier,
                       'retry-purchase-sync','retry-supplier-sync','2026-12-02 10:00:00');
                """;
            purchase.Parameters.AddWithValue("$product", productId);
            purchase.Parameters.AddWithValue("$supplier", supplierId);
            await purchase.ExecuteNonQueryAsync();
        }

        await transaction.CommitAsync();
    }

    private static ValidatedDriveSnapshot SnapshotWithoutSupplier(
        DriveSnapshotPayload payload, string deviceId)
    {
        var data = payload.Data.ToDictionary(pair => pair.Key, pair => pair.Value,
            StringComparer.Ordinal);
        // Simulate an out-of-order delivery: purchase arrives before its party.
        data["parties"] = new List<object?>();

        var options = new JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            Converters = { new DartCompatibleDoubleConverter() }
        };
        var compactData = JsonSerializer.Serialize(data, options);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(compactData)))
            .ToLowerInvariant();
        var envelope = JsonSerializer.Serialize(new
        {
            schemaVersion = 2,
            deviceId,
            snapshotHash = hash,
            data
        }, options);
        return DriveSnapshotEnvelopeValidator.ValidateDeviceEnvelope(envelope);
    }

    [Fact]
    public async Task PurchaseWaitsForMissingSupplierThenImportsExactlyOnceOnRetry()
    {
        var sourcePath = await CreateSchemaV18DatabaseAsync();
        var targetFixture = await CreateSchemaV18DatabaseAsync();
        var directory = Path.Combine(Path.GetTempPath(),
            "khan-baba-drive-retry-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var targetPath = Path.Combine(directory, "target.db");
        File.Move(targetFixture, targetPath);

        try
        {
            await SeedSourcePurchaseAsync(sourcePath);
            var exported = await new DriveSnapshotExportService().ExportAsync(sourcePath);
            var snapshot = SnapshotWithoutSupplier(exported, "android-out-of-order-device");
            var merge = new DriveSnapshotMergeService();

            var firstAttempt = await merge.MergeAsync(snapshot, snapshot.DeviceId, targetPath,
                autoResolveConflictsKeepWindows: true);

            Assert.False(firstAttempt.SnapshotFullyAccepted);
            await using (var beforeRetry = new SqliteConnection(
                new SqliteConnectionStringBuilder
                { DataSource = targetPath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString()))
            {
                await beforeRetry.OpenAsync();
                await using var count = beforeRetry.CreateCommand();
                count.CommandText = "SELECT COUNT(*) FROM purchases WHERE sync_id='retry-purchase-sync';";
                Assert.Equal(0L, Convert.ToInt64(await count.ExecuteScalarAsync()));
            }

            await using (var addSupplier = new SqliteConnection(
                new SqliteConnectionStringBuilder { DataSource = targetPath, Pooling = false }.ToString()))
            {
                await addSupplier.OpenAsync();
                await using var insert = addSupplier.CreateCommand();
                insert.CommandText = """
                    INSERT INTO parties(name,phone,type,customer_type,sync_id,balance)
                    VALUES('Retry Test Supplier','03000000001','supplier',NULL,'retry-supplier-sync',0);
                    """;
                await insert.ExecuteNonQueryAsync();
            }

            var secondAttempt = await merge.MergeAsync(snapshot, snapshot.DeviceId, targetPath,
                autoResolveConflictsKeepWindows: true);
            Assert.True(secondAttempt.SnapshotFullyAccepted);

            // Re-delivery must remain idempotent after the deferred parent arrives.
            var duplicateAttempt = await merge.MergeAsync(snapshot, snapshot.DeviceId, targetPath,
                autoResolveConflictsKeepWindows: true);
            Assert.True(duplicateAttempt.SnapshotFullyAccepted);

            await using var verify = new SqliteConnection(
                new SqliteConnectionStringBuilder
                { DataSource = targetPath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            await verify.OpenAsync();
            await using var query = verify.CreateCommand();
            query.CommandText = """
                SELECT COUNT(*), MIN(supplier_id), MIN(supplier_sync_id)
                FROM purchases WHERE sync_id='retry-purchase-sync';
                """;
            await using var reader = await query.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(1L, reader.GetInt64(0));
            Assert.True(reader.GetInt64(1) > 0);
            Assert.Equal("retry-supplier-sync", reader.GetString(2));
        }
        finally
        {
            AccessService.ClearProcess(_access);
            _access.Logout();
            if (File.Exists(sourcePath)) File.Delete(sourcePath);
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    private static async Task SeedSourceSaleReturnAsync(string path)
    {
        await using var connection = new SqliteConnection(
            new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        await using var customer = connection.CreateCommand();
        customer.Transaction = (SqliteTransaction)transaction;
        customer.CommandText = """
            INSERT INTO parties(name,phone,type,customer_type,sync_id,balance)
            VALUES('Retry Test Customer','03000000002','customer','Khata','retry-customer-sync',0);
            SELECT last_insert_rowid();
            """;
        var customerId = Convert.ToInt64(await customer.ExecuteScalarAsync());

        await using var sale = connection.CreateCommand();
        sale.Transaction = (SqliteTransaction)transaction;
        sale.CommandText = """
            INSERT INTO sales
                (total_amount,discount,final_amount,payment_type,customer_id,customer_type,
                 received_amount,balance_due,sync_id,customer_sync_id,date)
            VALUES(50,0,50,'Credit',$customer,'Khata',0,50,
                   'retry-return-sale-sync','retry-customer-sync','2026-12-02 11:00:00');
            SELECT last_insert_rowid();
            """;
        sale.Parameters.AddWithValue("$customer", customerId);
        var saleId = Convert.ToInt64(await sale.ExecuteScalarAsync());

        await using var returned = connection.CreateCommand();
        returned.Transaction = (SqliteTransaction)transaction;
        returned.CommandText = """
            INSERT INTO sale_returns
                (sale_id,customer_id,reason,refund_method,refund_amount,date,
                 sync_id,sale_sync_id,party_sync_id)
            VALUES($sale,$customer,'Damaged item','Cash',5,'2026-12-02 11:05:00',
                   'retry-sale-return-sync','retry-return-sale-sync','retry-customer-sync');
            """;
        returned.Parameters.AddWithValue("$sale", saleId);
        returned.Parameters.AddWithValue("$customer", customerId);
        await returned.ExecuteNonQueryAsync();
        await transaction.CommitAsync();
    }

    [Fact]
    public async Task SaleReturnWaitsForMissingCustomerAndSaleThenImportsExactlyOnce()
    {
        var sourcePath = await CreateSchemaV18DatabaseAsync();
        var targetFixture = await CreateSchemaV18DatabaseAsync();
        var directory = Path.Combine(Path.GetTempPath(),
            "khan-baba-return-retry-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var targetPath = Path.Combine(directory, "target.db");
        File.Move(targetFixture, targetPath);

        try
        {
            await SeedSourceSaleReturnAsync(sourcePath);
            var exported = await new DriveSnapshotExportService().ExportAsync(sourcePath);
            var snapshot = SnapshotWithoutSupplier(exported, "android-return-retry-device");
            var merge = new DriveSnapshotMergeService();

            var firstAttempt = await merge.MergeAsync(snapshot, snapshot.DeviceId, targetPath,
                autoResolveConflictsKeepWindows: true);
            Assert.False(firstAttempt.SnapshotFullyAccepted);

            await using (var addCustomer = new SqliteConnection(
                new SqliteConnectionStringBuilder { DataSource = targetPath, Pooling = false }.ToString()))
            {
                await addCustomer.OpenAsync();
                await using var insert = addCustomer.CreateCommand();
                insert.CommandText = """
                    INSERT INTO parties(name,phone,type,customer_type,sync_id,balance)
                    VALUES('Retry Test Customer','03000000002','customer','Khata','retry-customer-sync',0);
                    """;
                await insert.ExecuteNonQueryAsync();
            }

            var secondAttempt = await merge.MergeAsync(snapshot, snapshot.DeviceId, targetPath,
                autoResolveConflictsKeepWindows: true);
            Assert.True(secondAttempt.SnapshotFullyAccepted);

            var duplicateAttempt = await merge.MergeAsync(snapshot, snapshot.DeviceId, targetPath,
                autoResolveConflictsKeepWindows: true);
            Assert.True(duplicateAttempt.SnapshotFullyAccepted);

            await using var verify = new SqliteConnection(
                new SqliteConnectionStringBuilder
                { DataSource = targetPath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            await verify.OpenAsync();
            await using var query = verify.CreateCommand();
            query.CommandText = """
                SELECT
                    (SELECT COUNT(*) FROM sales WHERE sync_id='retry-return-sale-sync'),
                    (SELECT COUNT(*) FROM sale_returns WHERE sync_id='retry-sale-return-sync'),
                    (SELECT COUNT(*) FROM sale_returns
                     WHERE sync_id='retry-sale-return-sync' AND customer_id IS NOT NULL);
                """;
            await using var reader = await query.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(1L, reader.GetInt64(0));
            Assert.Equal(1L, reader.GetInt64(1));
            Assert.Equal(1L, reader.GetInt64(2));
        }
        finally
        {
            AccessService.ClearProcess(_access);
            _access.Logout();
            if (File.Exists(sourcePath)) File.Delete(sourcePath);
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }


    private static ValidatedDriveSnapshot BuildSnapshot(
        string deviceId, string expenseSyncId, string? reminderSyncId)
    {
        var data = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var name in new[]
        {
            "products", "parties", "sales", "sale_items", "purchases",
            "khata_transactions", "expenses", "reminders", "sale_returns",
            "sale_return_items", "tombstones"
        })
            data[name] = new List<object?>();

        data["expenses"] = new List<object?>
        {
            new Dictionary<string, object?>
            {
                ["title"] = "Retry Expense",
                ["amount"] = 12.5,
                ["date"] = "2026-12-02 12:00:00",
                ["sync_id"] = expenseSyncId
            }
        };
        data["reminders"] = new List<object?>
        {
            new Dictionary<string, object?>
            {
                ["title"] = "Retry Reminder",
                ["details"] = "Follow up",
                ["date"] = "2026-12-02 12:30:00",
                ["is_done"] = 0,
                ["sync_id"] = reminderSyncId
            }
        };

        var options = new JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            Converters = { new DartCompatibleDoubleConverter() }
        };
        var compactData = JsonSerializer.Serialize(data, options);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(compactData)))
            .ToLowerInvariant();
        var envelope = JsonSerializer.Serialize(new
        {
            schemaVersion = 2,
            deviceId,
            snapshotHash = hash,
            data
        }, options);
        return DriveSnapshotEnvelopeValidator.ValidateDeviceEnvelope(envelope);
    }

    [Fact]
    public async Task ExpensesAndRemindersWithoutStableIdsKeepSnapshotPendingUntilRetried()
    {
        var targetFixture = await CreateSchemaV18DatabaseAsync();
        var directory = Path.Combine(Path.GetTempPath(),
            "khan-baba-stable-id-retry-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var targetPath = Path.Combine(directory, "target.db");
        File.Move(targetFixture, targetPath);

        try
        {
            var deviceId = "android-missing-stable-id-device";
            var merge = new DriveSnapshotMergeService();
            var incomplete = BuildSnapshot(deviceId, "", null);
            var firstAttempt = await merge.MergeAsync(incomplete, deviceId, targetPath,
                autoResolveConflictsKeepWindows: true);
            Assert.False(firstAttempt.SnapshotFullyAccepted);

            var completed = BuildSnapshot(deviceId, "retry-expense-sync", "retry-reminder-sync");
            var secondAttempt = await merge.MergeAsync(completed, deviceId, targetPath,
                autoResolveConflictsKeepWindows: true);
            Assert.True(secondAttempt.SnapshotFullyAccepted);

            var duplicateAttempt = await merge.MergeAsync(completed, deviceId, targetPath,
                autoResolveConflictsKeepWindows: true);
            Assert.True(duplicateAttempt.SnapshotFullyAccepted);

            await using var verify = new SqliteConnection(
                new SqliteConnectionStringBuilder
                { DataSource = targetPath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            await verify.OpenAsync();
            await using var query = verify.CreateCommand();
            query.CommandText = """
                SELECT
                    (SELECT COUNT(*) FROM expenses WHERE sync_id='retry-expense-sync'),
                    (SELECT COUNT(*) FROM reminders WHERE sync_id='retry-reminder-sync');
                """;
            await using var reader = await query.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(1L, reader.GetInt64(0));
            Assert.Equal(1L, reader.GetInt64(1));
        }
        finally
        {
            AccessService.ClearProcess(_access);
            _access.Logout();
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

}
