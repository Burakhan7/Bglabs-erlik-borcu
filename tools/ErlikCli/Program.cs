namespace ErlikCli;

/// <summary>Giriş noktası. Bütün iş <see cref="CliApp"/>'te; testler onu süreç içi sunucuyla çağırır.</summary>
internal static class Program
{
    private static Task<int> Main(string[] args)
    {
        // Türkçe karakterler Windows konsolunda (OEM kod sayfası) bozulmasın.
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        return CliApp.RunAsync(args, new CliHost());
    }
}
