using ErlikBorcu.ContentBuilder;

namespace ErlikBorcu.ContentBuilder.Tests;

/// <summary>TestData/valid'in geçici bir kopyası; testler ondan bozuk örnekler türetir.</summary>
public sealed class TestContent : IDisposable
{
    private static readonly string Valid = Path.Combine(AppContext.BaseDirectory, "TestData", "valid");

    public static readonly string[] Exemptions = { "Oath Ring", "Staff", "Hammer" };

    public TestContent()
    {
        Directory = Path.Combine(Path.GetTempPath(), "erlik-content-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(Directory);
        foreach (var file in System.IO.Directory.GetFiles(Valid, "*.csv"))
        {
            File.Copy(file, Path.Combine(Directory, Path.GetFileName(file)));
        }
    }

    public string Directory { get; }

    public TestContent Replace(string file, string oldText, string newText)
    {
        var path = Path.Combine(Directory, file);
        var text = File.ReadAllText(path);
        Assert.Contains(oldText, text);
        File.WriteAllText(path, text.Replace(oldText, newText));
        return this;
    }

    public TestContent Append(string file, string line)
    {
        File.AppendAllText(Path.Combine(Directory, file), line + "\n");
        return this;
    }

    public List<ValidationError> Validate(IEnumerable<string>? exemptions = null) =>
        Validator.Validate(Validator.Load(Directory, ""), exemptions ?? Exemptions);

    public void Dispose() => System.IO.Directory.Delete(Directory, recursive: true);
}
