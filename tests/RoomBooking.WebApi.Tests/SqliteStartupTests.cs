using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RoomBooking.Infrastructure;

namespace RoomBooking.WebApi.Tests;

[TestFixture]
public sealed class SqliteStartupTests
{
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(20);
    private DirectoryInfo _directory = null!;

    [SetUp]
    public void CreateDirectory() => _directory = Directory.CreateTempSubdirectory("room-startup-tests-");

    [TearDown]
    public void DeleteDirectory() => _directory.Delete(recursive: true);

    [TestCase(false, 12)]
    [TestCase(true, 8)]
    public async Task ConcurrentApiProcesses_UseOneCompleteSchema(bool upgrade, int repetitions)
    {
        for (var i = 0; i < repetitions; i++)
        {
            var path = DatabasePath($"parallel-{i}.db");
            if (upgrade)
                CreateMvp02Database(path);

            var secondSource = i == 0 ? new Uri(path).AbsoluteUri + "?mode=rwc" : path;
            using (var first = new ApiProcess(path))
            using (var second = new ApiProcess(secondSource, workingDirectory: _directory.FullName))
            {
                await AssertBothReady(first, second);
                AssertDatabase(path, upgrade ? 1 : 0);
            }

            using var restarted = new ApiProcess(path);
            await AssertReady(restarted);
            AssertDatabase(path, upgrade ? 1 : 0);
        }
    }

    [Test]
    public async Task UnicodePaths_InitializeSharedOrSeparateFiles()
    {
        const string probeName = "probe-caf\u00e9";
        File.WriteAllText(DatabasePath(probeName), "probe");
        var aliasesShareFile = File.Exists(DatabasePath(probeName.Normalize(NormalizationForm.FormD)));

        for (var i = 0; i < 4; i++)
        {
            var name = $"caf\u00e9-{i}.db";
            var composed = DatabasePath(name);
            var decomposed = DatabasePath(name.Normalize(NormalizationForm.FormD));
            using (var first = new ApiProcess(composed))
            using (var second = new ApiProcess(decomposed))
            {
                await AssertBothReady(first, second);
                AssertDatabase(composed, 0);
                AssertDatabase(decomposed, 0);
            }

            Assert.That(RoomBookingDbContext.GetInitializationMutexName(composed),
                Is.EqualTo(RoomBookingDbContext.GetInitializationMutexName(decomposed)));

            using (var database = Open(composed))
                InsertReferenceBooking(database);

            using var restarted = new ApiProcess(decomposed);
            await AssertReady(restarted);
            AssertDatabase(composed, 1);
            AssertDatabase(decomposed, aliasesShareFile ? 1 : 0);
        }
    }

    [Test]
    public void LockedDatabase_TimesOutWhileAnotherDatabaseStarts()
    {
        var path = DatabasePath("blocked.db");
        // Acquire and release on the test thread because a Mutex is thread-affine.
        using var guard = new Mutex(false, RoomBookingDbContext.GetInitializationMutexName(path));
        Assert.That(guard.WaitOne(TimeSpan.Zero), Is.True);
        try
        {
            using var blocked = new ApiProcess(Path.GetFileName(path), workingDirectory: _directory.FullName);
            using var independent = new ApiProcess(DatabasePath("independent.db"));
            AssertReady(independent).GetAwaiter().GetResult();
            Assert.That(File.Exists(path), Is.False);
            blocked.WaitForExit().GetAwaiter().GetResult();
            Assert.That(blocked.ExitCode, Is.Not.EqualTo(0), blocked.Log);
            Assert.That(blocked.Log, Does.Contain("Timed out waiting to initialize the SQLite database."));
            Assert.That(File.Exists(path), Is.False);
        }
        finally
        {
            guard.ReleaseMutex();
        }

        using var recovered = new ApiProcess(path);
        AssertReady(recovered).GetAwaiter().GetResult();
        AssertDatabase(path, 0);
    }

    [Test]
    public async Task KilledInitializer_ReleasesMutexAndAllowsRecoveryOfEmptyDatabase()
    {
        var path = DatabasePath("interrupted.db");
        using var blockedConnection = Open(path);
        Execute(blockedConnection, "PRAGMA journal_mode = WAL");
        using var transaction = blockedConnection.BeginTransaction();
        using var observer = new Mutex(false, RoomBookingDbContext.GetInitializationMutexName(path));
        using var first = new ApiProcess(path, sqliteTimeout: 30);
        await WaitForMutexOwner(observer, first);

        using var second = new ApiProcess(path);
        first.Kill();
        Assert.That(first.ExitCode, Is.Not.EqualTo(0), first.Log);
        transaction.Rollback();

        await AssertReady(second);
        AssertDatabase(path, 0);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task IncompatibleOrCorruptFile_IsPreservedAndStartupLockIsReleased(bool corrupt)
    {
        var path = DatabasePath("invalid.db");
        if (corrupt)
        {
            File.WriteAllText(path, "This is not an SQLite database.");
        }
        else
        {
            using var connection = Open(path);
            Execute(connection, "CREATE TABLE BookingRecord (Start TEXT, End TEXT)");
            Execute(connection, "INSERT INTO BookingRecord VALUES ('2027-01-04 10:00', '2027-01-04 11:00')");
        }

        var original = File.ReadAllBytes(path);
        using (var storage = Context(path))
        {
            if (corrupt)
                Assert.That(storage.InitializeUtcStorage, Throws.TypeOf<SqliteException>());
            else
                Assert.That(storage.InitializeUtcStorage, Throws.InvalidOperationException.With.Message.Contains("UTC schema"));
        }

        using var child = new ApiProcess(path);
        await child.WaitForExit();
        Assert.Multiple(() =>
        {
            Assert.That(child.ExitCode, Is.Not.EqualTo(0), child.Log);
            Assert.That(child.Log, Does.Contain(corrupt ? "file is not a database" : "UTC schema"));
            Assert.That(child.Log, Does.Not.Contain("Timed out waiting to initialize"));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(original));
            Assert.That(_directory.GetFiles().Select(file => file.Name), Is.EqualTo(new[] { "invalid.db" }));
        });
    }

    private static async Task WaitForMutexOwner(Mutex observer, ApiProcess server)
    {
        var timeout = Stopwatch.StartNew();
        while (timeout.Elapsed < StartupTimeout && !server.HasExited)
        {
            if (!observer.WaitOne(TimeSpan.Zero))
                return;
            observer.ReleaseMutex();
            await Task.Delay(25);
        }

        Assert.Fail($"Web API did not acquire the initialization mutex. {server.Log}");
    }

    private string DatabasePath(string name) => Path.Combine(_directory.FullName, name);

    private static RoomBookingDbContext Context(string path) =>
        new(new DbContextOptionsBuilder<RoomBookingDbContext>().UseSqlite(ConnectionString(path)).Options);

    private static string ConnectionString(string path, int timeout = 1) =>
        new SqliteConnectionStringBuilder { DataSource = path, DefaultTimeout = timeout, Pooling = false }.ToString();

    private static SqliteConnection Open(string path)
    {
        var connection = new SqliteConnection(ConnectionString(path));
        connection.Open();
        return connection;
    }

    private static object? Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    private static void CreateMvp02Database(string path)
    {
        using (var context = Context(path))
            context.InitializeUtcStorage();

        using var connection = Open(path);
        Execute(connection, "DROP TABLE Notifications");
        InsertReferenceBooking(connection);
    }

    private static void InsertReferenceBooking(SqliteConnection connection)
    {
        Execute(connection, """
            INSERT INTO BookingRecord (Id, RoomId, OwnerId, StartUtcTicks, EndUtcTicks)
            SELECT 'ABBBBBBB-BBBB-4BBB-ABBB-BBBBBBBBBBBB', MIN(Id), (SELECT MIN(Id) FROM Users), 639031860000000007, 639031896000000007
            FROM Rooms;
            """);
    }

    private static void AssertDatabase(string path, int bookings)
    {
        using var connection = Open(path);
        Assert.Multiple(() =>
        {
            Assert.That(Execute(connection, "PRAGMA integrity_check"), Is.EqualTo("ok"));
            Assert.That(Execute(connection, "PRAGMA journal_mode"), Is.EqualTo("wal"));
            Assert.That(Execute(connection, "SELECT COUNT(*) FROM pragma_foreign_key_check"), Is.Zero);
            Assert.That(Execute(connection, "SELECT COUNT(DISTINCT Name) FROM Rooms"), Is.EqualTo(4));
            Assert.That(Execute(connection, "SELECT COUNT(DISTINCT Role) FROM Users"), Is.EqualTo(2));
            Assert.That(Execute(connection, "SELECT COUNT(*) FROM Rooms"), Is.EqualTo(4));
            Assert.That(Execute(connection, "SELECT COUNT(*) FROM Users"), Is.EqualTo(2));
            Assert.That(Execute(connection, "SELECT COUNT(*) FROM BookingRecord"), Is.EqualTo(bookings));
            Assert.That(Execute(connection, "SELECT COUNT(*) FROM Notifications"), Is.Zero);
            Assert.That(Execute(connection, """
                SELECT COUNT(*) FROM sqlite_schema
                WHERE type = 'index' AND name = 'IX_Notifications_RecipientId_CreatedUtcTicks'
                """), Is.EqualTo(1));
            if (bookings > 0)
                Assert.That(Execute(connection, """
                    SELECT COUNT(*) FROM BookingRecord
                    WHERE Id = 'ABBBBBBB-BBBB-4BBB-ABBB-BBBBBBBBBBBB' AND
                          StartUtcTicks = 639031860000000007 AND EndUtcTicks = 639031896000000007
                    """), Is.EqualTo(1));
        });
    }

    private static async Task AssertBothReady(ApiProcess first, ApiProcess second)
    {
        try
        {
            await Task.WhenAll(AssertReady(first), AssertReady(second));
        }
        catch (Exception error)
        {
            Assert.Fail($"Pair failed: {error.Message}\nFirst process:\n{first.Log}\nSecond process:\n{second.Log}");
        }
    }

    private static async Task AssertReady(ApiProcess api)
    {
        try
        {
            var address = await api.WaitForListening();
            using var client = new HttpClient { BaseAddress = address, Timeout = TimeSpan.FromSeconds(5) };
            var users = await client.GetFromJsonAsync<JsonElement[]>("/users");
            var rooms = await client.GetFromJsonAsync<JsonElement[]>("/rooms");
            Assert.That(users, Has.Length.EqualTo(2));
            Assert.That(rooms, Has.Length.EqualTo(4));
        }
        catch (Exception error)
        {
            Assert.Fail($"Web API did not become ready: {error.Message}\n{api.Log}");
        }
    }

    private sealed class ApiProcess : IDisposable
    {
        private const string ListeningPrefix = "Now listening on: ";
        private readonly Process _process;
        private readonly ConcurrentQueue<string> _output = new();
        private readonly TaskCompletionSource<Uri> _listening = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ApiProcess(string path, string? workingDirectory = null, int sqliteTimeout = 1)
        {
            var app = typeof(Program).Assembly.Location;
            var start = new ProcessStartInfo
            {
                FileName = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet",
                WorkingDirectory = workingDirectory ?? Path.GetDirectoryName(path)!,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            start.ArgumentList.Add(app);
            start.ArgumentList.Add("--urls");
            start.ArgumentList.Add("http://127.0.0.1:0");
            start.Environment["ConnectionStrings__RoomBooking"] = ConnectionString(path, sqliteTimeout);
            start.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
            start.Environment["University__TimeZoneId"] = "Asia/Yekaterinburg";
            start.Environment["Logging__LogLevel__Microsoft.Hosting.Lifetime"] = "Information";

            _process = new Process { StartInfo = start };
            _process.OutputDataReceived += (_, args) => ReadLine(args.Data);
            _process.ErrorDataReceived += (_, args) => ReadLine(args.Data);
            _process.Start();
            _process.BeginOutputReadLine();
            _process.BeginErrorReadLine();
        }

        public bool HasExited => _process.HasExited;
        public int ExitCode => _process.ExitCode;
        public string Log => string.Join(Environment.NewLine, _output);

        private void ReadLine(string? line)
        {
            if (line is null)
                return;
            _output.Enqueue(line);
            var index = line.IndexOf(ListeningPrefix, StringComparison.Ordinal);
            if (index >= 0 && Uri.TryCreate(line[(index + ListeningPrefix.Length)..].Trim(), UriKind.Absolute, out var address))
                _listening.TrySetResult(address);
        }

        public async Task<Uri> WaitForListening()
        {
            var exited = _process.WaitForExitAsync();
            var completed = await Task.WhenAny(_listening.Task, exited).WaitAsync(StartupTimeout);
            if (completed == exited)
                throw new InvalidOperationException($"Process exited with code {ExitCode}.");
            return await _listening.Task;
        }

        public Task WaitForExit() => _process.WaitForExitAsync().WaitAsync(StartupTimeout);

        public void Kill()
        {
            if (!_process.HasExited)
                _process.Kill(entireProcessTree: true);
            if (!_process.WaitForExit((int)StartupTimeout.TotalMilliseconds))
                throw new TimeoutException("Could not terminate the test Web API.");
            _process.WaitForExit();
        }

        public void Dispose()
        {
            try
            {
                Kill();
            }
            finally
            {
                _process.Dispose();
            }
        }
    }
}
