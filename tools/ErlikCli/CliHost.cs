namespace ErlikCli;

/// <summary>
/// CLI'nin dış dünyası: çıktı, kimlik dosyalarının klasörü, bekleme ve (yalnızca testte) süreç içi sunucu. Gerçek
/// kullanımda hepsinin varsayılanı vardır; testler süreç içi host'u ve sahte saati ilerleten beklemeyi verir.
/// </summary>
public sealed class CliHost
{
    public TextWriter Out { get; init; } = Console.Out;

    public TextWriter Error { get; init; } = Console.Error;

    /// <summary>
    /// Kimlik dosyalarının (kurulum sırrı, jetonlar) klasörü. Varsayılan: çalışılan klasördeki <c>.erlikcli/</c>
    /// (depoda .gitignore'da). <c>ERLIK_CLI_HOME</c> ortam değişkeniyle değiştirilebilir.
    /// </summary>
    public string CredentialsDirectory { get; init; } =
        System.Environment.GetEnvironmentVariable("ERLIK_CLI_HOME") is { Length: > 0 } home
            ? home
            : Path.Combine(Directory.GetCurrentDirectory(), ".erlikcli");

    /// <summary><c>--server inproc</c> için süreç içi sunucunun HTTP işleyicisi; yalnızca testler verir.</summary>
    public Func<HttpMessageHandler>? InProcess { get; init; }

    /// <summary>
    /// Sunucu saatinin ilerlemesini bekler. Gerçek sunucuda gerçek zaman geçer (<see cref="RealTimeWait"/>); testte
    /// süreç içi sunucunun sahte saati ilerletilir. İstemci sunucunun saatini değiştiremez: bu yalnızca beklemedir.
    /// </summary>
    public IServerWait Wait { get; init; } = new RealTimeWait();

    /// <summary>Ortam değişkeni okuyucu (testte sabitlenebilir).</summary>
    public Func<string, string?> Environment { get; init; } = System.Environment.GetEnvironmentVariable;

    /// <summary>İçerik paketinin yolu; verilmezse çıktı klasöründeki content/content.json.</summary>
    public string ContentPath { get; init; } = Path.Combine(AppContext.BaseDirectory, "content", "content.json");
}

/// <summary>Sunucunun saatinde <paramref name="duration"/> kadar zaman geçmesini bekler.</summary>
public interface IServerWait
{
    Task WaitAsync(TimeSpan duration, CancellationToken ct);
}

/// <summary>Gerçek sunucu: gerçek zaman geçer. Sunucu saati istemciden ileri alınamaz.</summary>
public sealed class RealTimeWait : IServerWait
{
    public Task WaitAsync(TimeSpan duration, CancellationToken ct) => duration <= TimeSpan.Zero ? Task.CompletedTask : Task.Delay(duration, ct);
}

/// <summary>Kullanıcıya gösterilecek hata (yığın izi basılmaz).</summary>
public sealed class CliException : Exception
{
    public CliException(string message)
        : base(message)
    {
    }
}
