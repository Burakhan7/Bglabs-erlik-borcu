using System.Net;
using System.Text.Json.Nodes;
using ErlikBorcu.Api.Tests.Sync;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace ErlikCli.Tests;

/// <summary>
/// CLI'yi süreç içi sunucuya karşı çalıştırır: boş PostgreSQL veritabanı, sahte saat (<see cref="PostgresApiTest.T0"/>'dan
/// başlar), CLI'nin kimlik dosyaları için geçici klasör. CLI sunucuya yalnızca HTTP işleyicisiyle bağlanır
/// (<c>--server inproc</c>); bekleme sahte saati ilerletir (<see cref="FakeClockWait"/>).
/// </summary>
public abstract class CliHarness : PostgresApiTest, IAsyncLifetime
{
    private readonly string _home = Path.Combine(Path.GetTempPath(), "erlikcli-test-" + Guid.NewGuid().ToString("N"));

    /// <summary>Son çalıştırmanın çıktısı.</summary>
    protected string Output { get; private set; } = "";

    /// <summary>
    /// CLI'yi çalıştırır. <paramref name="kol"/> verilirse yeni açılan her misafir hesabın kol_seed'i (ilk /sync'ten önce)
    /// bu değere sabitlenir: senaryo her koşuda aynı seed ağacıyla oynar. Bu yalnızca test host'unun işidir; CLI'nin ve
    /// sunucunun kodu bilmez.
    /// </summary>
    protected async Task<int> CliAsync(ulong? kol, params string[] args)
    {
        var output = new StringWriter();
        var host = new CliHost
        {
            Out = output,
            Error = output,
            CredentialsDirectory = _home,
            InProcess = () => new FixedKolHandler(ConnectionString, kol) { InnerHandler = Api.Server.CreateHandler() },
            Wait = new FakeClockWait(Api.Time),
            Environment = _ => null,
        };
        var code = await CliApp.RunAsync(args.Concat(new[] { "--server", "inproc" }).ToArray(), host);
        Output = output.ToString();
        return code;
    }

    /// <summary>CLI'nin bu profilde yazdığı kimlik dosyası (içeriği testte de basılmaz).</summary>
    protected string CredentialsFile(string profile) => Path.Combine(_home, "inproc", profile + ".json");

    protected Guid AccountOf(string profile) =>
        JsonNode.Parse(File.ReadAllText(CredentialsFile(profile)))!["account_id"]!.GetValue<Guid>();

    async Task IAsyncLifetime.DisposeAsync()
    {
        await DisposeAsync();
        if (Directory.Exists(_home))
        {
            Directory.Delete(_home, recursive: true);
        }
    }

    /// <summary>Sunucunun sahte saatini ilerletir: istemci tarafında "beklemek" budur, sunucuya saat ucu yoktur.</summary>
    private sealed class FakeClockWait : IServerWait
    {
        private readonly FakeTimeProvider _time;

        public FakeClockWait(FakeTimeProvider time)
        {
            _time = time;
        }

        public Task WaitAsync(TimeSpan duration, CancellationToken ct)
        {
            _time.Advance(duration);
            return Task.CompletedTask;
        }
    }

    /// <summary>/auth/guest yanıtından sonra hesabın kol_seed'ini sabitler (yalnızca test host'unda).</summary>
    private sealed class FixedKolHandler : DelegatingHandler
    {
        private readonly string _connectionString;
        private readonly ulong? _kol;

        public FixedKolHandler(string connectionString, ulong? kol)
        {
            _connectionString = connectionString;
            _kol = kol;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var response = await base.SendAsync(request, ct);
            if (_kol is { } kol && request.RequestUri!.AbsolutePath == "/auth/guest" && response.StatusCode == HttpStatusCode.Created)
            {
                var body = await response.Content.ReadAsStringAsync(ct);
                var account = JsonNode.Parse(body)!["account_id"]!.GetValue<Guid>();
                await using var connection = new NpgsqlConnection(_connectionString);
                await connection.OpenAsync(ct);
                await using var command = new NpgsqlCommand("UPDATE accounts SET kol_seed = @kol WHERE id = @id", connection);
                command.Parameters.AddWithValue("kol", unchecked((long)kol));
                command.Parameters.AddWithValue("id", account);
                Assert.Equal(1, await command.ExecuteNonQueryAsync(ct));
                response.Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
            }

            return response;
        }
    }
}
