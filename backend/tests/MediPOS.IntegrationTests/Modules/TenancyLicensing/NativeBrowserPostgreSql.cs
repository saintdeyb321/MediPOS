using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Npgsql;

namespace MediPOS.IntegrationTests.Modules.TenancyLicensing;

// Opt-in adapter for the SAME browser fixture on hosts with PostgreSQL 18 already installed.
// Accepts binaries only, never a database address or operational credentials.
internal sealed class NativeBrowserPostgreSql : IAsyncDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("medipos-e2e-pg-");
    private string? _bin;
    private bool _started;
    private Process? _server;
    private Task<string>? _output;
    private Task<string>? _error;
    internal string Database { get; } = "medipos_e2e_" + Guid.NewGuid().ToString("N");

    internal async Task<string> StartAsync(string bin, CancellationToken token)
    {
        if (!Path.IsPathFullyQualified(bin) || !File.Exists(Path.Combine(bin, "initdb.exe")) ||
            !File.Exists(Path.Combine(bin, "pg_ctl.exe")))
            throw new InvalidOperationException("Native E2E requires explicit, installed PostgreSQL 18 binaries.");
        _bin = Path.GetFullPath(bin);
        var version = await RunAsync("initdb", ["--version"], token);
        if (!version.StartsWith("initdb (PostgreSQL) 18.", StringComparison.Ordinal))
            throw new InvalidOperationException("Native E2E requires PostgreSQL 18.");
        var password = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
        var passwordFile = Path.Combine(_root.FullName, "bootstrap.password");
        await File.WriteAllTextAsync(passwordFile, password, token);
        try
        {
            await RunAsync("initdb", ["-D", Data, "-U", "postgres", "-A", "scram-sha-256", "--pwfile=" + passwordFile,
                "--encoding=UTF8", "--locale=C"], token);
        }
        finally { File.Delete(passwordFile); }
        var listener = new TcpListener(IPAddress.Loopback, 0);
        int port;
        try { listener.Start(); port = ((IPEndPoint)listener.LocalEndpoint).Port; }
        finally { listener.Stop(); }
        if (port < 49152) throw new InvalidOperationException("Native E2E requires an ephemeral high port.");
        // Every interface is explicitly loopback; no service, trust change or pre-existing cluster.
        _started = true;
        var serverStart = new ProcessStartInfo(Path.Combine(_bin, "postgres.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        foreach (var argument in new[] { "-D", Data, "-h", "127.0.0.1", "-p", port.ToString(System.Globalization.CultureInfo.InvariantCulture), "-c", "ssl=off" })
            serverStart.ArgumentList.Add(argument);
        _server = Process.Start(serverStart) ?? throw new InvalidOperationException("Native E2E server did not start.");
        _output = _server.StandardOutput.ReadToEndAsync(CancellationToken.None);
        _error = _server.StandardError.ReadToEndAsync(CancellationToken.None);
        var target = new NpgsqlConnectionStringBuilder
        {
            Host = "127.0.0.1", Port = port, Database = "postgres", Username = "postgres", Password = password,
            SslMode = SslMode.Disable, Pooling = false, Timeout = 5,
        };
        await using var connection = new NpgsqlConnection(target.ConnectionString);
        for (var attempt = 0; ; attempt++)
        {
            try { await connection.OpenAsync(token); break; }
            catch (NpgsqlException) when (attempt < 30 && !_server.HasExited) { await Task.Delay(100, token); }
        }
        await using var identity = new NpgsqlCommand("SELECT current_setting('data_directory')", connection);
        var directory = (string)(await identity.ExecuteScalarAsync(token))!;
        if (!Path.GetFullPath(directory).Equals(Data, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Native E2E data directory differs from its newly created fixture.");
        await using var create = new NpgsqlCommand($"CREATE DATABASE {Database}", connection);
        await create.ExecuteNonQueryAsync(token);
        target.Database = Database;
        return target.ConnectionString;
    }

    private string Data => Path.Combine(_root.FullName, "data");

    private async Task<string> RunAsync(string executable, string[] arguments, CancellationToken token)
    {
        var start = new ProcessStartInfo(Path.Combine(_bin!, executable + ".exe"))
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        // libpq environment must not redirect this disposable process to another cluster.
        foreach (var key in start.Environment.Keys.Where(key => key.StartsWith("PG", StringComparison.OrdinalIgnoreCase)).ToArray())
            start.Environment.Remove(key);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Native E2E process did not start.");
        var stdout = process.StandardOutput.ReadToEndAsync(token);
        var stderr = process.StandardError.ReadToEndAsync(token);
        await process.WaitForExitAsync(token);
        var result = await stdout;
        _ = await stderr; // Never expose raw server output or generated credentials through assertion failures.
        if (process.ExitCode != 0) throw new InvalidOperationException($"Native E2E {executable} failed with exit code {process.ExitCode}.");
        return result;
    }

    public async ValueTask DisposeAsync()
    {
        if (_started && File.Exists(Path.Combine(Data, "postmaster.pid")))
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
            await RunAsync("pg_ctl", ["-D", Data, "-w", "-t", "20", "-m", "fast", "stop"], timeout.Token);
        }
        if (_server is not null)
        {
            await _server.WaitForExitAsync();
            if (_output is not null) _ = await _output;
            if (_error is not null) _ = await _error;
            _server.Dispose();
        }
        NpgsqlConnection.ClearAllPools();
        var root = Path.GetFullPath(_root.FullName);
        var temp = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())) + Path.DirectorySeparatorChar;
        if (!root.StartsWith(temp, StringComparison.OrdinalIgnoreCase) || !_root.Name.StartsWith("medipos-e2e-pg-", StringComparison.Ordinal))
            throw new InvalidOperationException("Native E2E cleanup path is outside its own temporary directory.");
        _root.Delete(recursive: true);
    }
}
