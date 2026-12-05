using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using FaizaDistribution.Infrastructure.Services;
using Npgsql;

if (args.Length != 1) throw new ArgumentException("Usage: FaizaDistribution.Restore <cash-...dump>. Set FAIZA_BACKUP_KEY and FAIZA_RESTORE_DB in the environment.");

var file = Path.GetFullPath(args[0]);
var id = Path.GetFileNameWithoutExtension(file);
if (!Regex.IsMatch(id, "^cash-[a-zA-Z0-9-]+$", RegexOptions.CultureInvariant) || !File.Exists(file))
    throw new ArgumentException("Provide an existing FAIZA Distribution Company (Faiza Cash) backup file.");
var key = BackupCrypto.Key(Environment.GetEnvironmentVariable("FAIZA_BACKUP_KEY"))
    ?? throw new InvalidOperationException("FAIZA_BACKUP_KEY is required.");
var target = Environment.GetEnvironmentVariable("FAIZA_RESTORE_DB")
    ?? throw new InvalidOperationException("FAIZA_RESTORE_DB is required.");
var connection = new NpgsqlConnectionStringBuilder(target);
if (!Regex.IsMatch(connection.Database ?? "", "^faiza_[a-z0-9_]+_(restore|recovered)$", RegexOptions.CultureInvariant))
    throw new InvalidOperationException("Target database must have a faiza_..._restore or faiza_..._recovered name.");
if (!BackupCrypto.IsEncrypted(file)) throw new InvalidOperationException("This utility accepts encrypted FZB1 backups only.");

var manifest = JsonSerializer.Deserialize<BackupManifest>(await File.ReadAllTextAsync(file + ".json"))
    ?? throw new InvalidDataException("Backup manifest is missing.");
await using (var stream = File.OpenRead(file))
    BackupService.ValidateManifest(manifest, id, stream.Length,
        Convert.ToHexString(await SHA256.HashDataAsync(stream)).ToLowerInvariant());

await using (var db = new NpgsqlConnection(target))
{
    await db.OpenAsync();
    await using var check = new NpgsqlCommand("SELECT count(*) FROM pg_tables WHERE schemaname NOT IN ('pg_catalog','information_schema')", db);
    if ((long)(await check.ExecuteScalarAsync() ?? 0L) != 0)
        throw new InvalidOperationException("Target database is not empty; restoration was refused.");
}

var temp = Directory.CreateTempSubdirectory("faiza-restore-");
try
{
    var plain = Path.Combine(temp.FullName, "backup.dump");
    BackupCrypto.Decrypt(file, plain, key);
    var bin = Environment.GetEnvironmentVariable("FAIZA_PG_BIN");
    var executable = Path.Combine(bin ?? "", "pg_restore" + (OperatingSystem.IsWindows() ? ".exe" : ""));
    var process = new ProcessStartInfo(executable)
    {
        UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
        CreateNoWindow = true
    };
    foreach (var arg in new[] {"--no-password", "--exit-on-error", "--single-transaction", "--no-owner", "--no-privileges", "--dbname", connection.Database!, plain})
        process.ArgumentList.Add(arg);
    process.Environment["PGHOST"] = connection.Host;
    process.Environment["PGPORT"] = connection.Port.ToString();
    process.Environment["PGUSER"] = connection.Username;
    process.Environment["PGPASSWORD"] = connection.Password;
    process.Environment["PGDATABASE"] = connection.Database;
    process.Environment["PGSSLMODE"] = connection.SslMode.ToString().ToLowerInvariant().Replace("verifyca", "verify-ca").Replace("verifyfull", "verify-full");
    using var child = Process.Start(process) ?? throw new InvalidOperationException("pg_restore could not start.");
    var stdout = child.StandardOutput.ReadToEndAsync();
    var stderr = child.StandardError.ReadToEndAsync();
    using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(30));
    try { await child.WaitForExitAsync(timeout.Token); }
    catch { if (!child.HasExited) child.Kill(entireProcessTree: true); throw; }
    await stdout;
    var error = await stderr;
    if (child.ExitCode != 0) throw new InvalidOperationException($"pg_restore failed ({child.ExitCode}): {error}");

    await using var db = new NpgsqlConnection(target);
    await db.OpenAsync();
    await using var query = new NpgsqlCommand("SELECT \"MigrationId\" FROM \"__EFMigrationsHistory\" ORDER BY \"MigrationId\"", db);
    await using var reader = await query.ExecuteReaderAsync();
    var migrations = new List<string>();
    while (await reader.ReadAsync()) migrations.Add(reader.GetString(0));
    if (!migrations.SequenceEqual(manifest.Migrations)) throw new InvalidDataException("Restored migrations differ from the manifest.");
    await reader.CloseAsync();
    // Format 2 manifests carry control totals read in the dump's snapshot: money, stock and debts must match exactly.
    if (manifest.Controls is { } expected)
    {
        var differences = BackupControls.Compare(expected, await BackupControls.ReadAsync(db, null, CancellationToken.None));
        if (differences.Count > 0) throw new InvalidDataException("Control totals differ: " + string.Join("; ", differences));
        Console.WriteLine($"Control totals match: operations {expected.Operations}, cash {string.Join(", ", expected.CashByCurrency.Select(x => x.Key + " " + x.Value))}, stock {expected.StockOnHand?.ToString() ?? "n/a"}.");
    }
    else Console.WriteLine("Manifest format 1: no control totals to compare.");
    Console.WriteLine($"Restored {id} into {connection.Database}; migrations: {migrations.Count}.");
}
finally
{
    CryptographicOperations.ZeroMemory(key);
    temp.Delete(recursive: true);
}
