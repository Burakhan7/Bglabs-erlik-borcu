using ErlikBorcu.Core.Content;
using Microsoft.Extensions.Configuration;

namespace ErlikBorcu.Infrastructure.Content;

/// <summary>
/// Sunucunun içerik paketi. İstemcinin kullandığı paketle aynı dosyadır (client/Assets/Resources/Content/content.json;
/// Api yayınına content/content.json olarak kopyalanır), böylece sunucu ile istemci aynı kuralları aynı veriyle işler.
/// Yol <c>Content:PackPath</c> ile değiştirilebilir; göreli yol uygulama klasörüne göredir.
/// </summary>
internal static class ContentPackLoader
{
    public const string DefaultPath = "content/content.json";

    public static ContentPack Load(IConfiguration configuration)
    {
        var path = configuration["Content:PackPath"];
        path = string.IsNullOrWhiteSpace(path) ? DefaultPath : path;
        var full = Path.IsPathRooted(path) ? path : Path.Combine(AppContext.BaseDirectory, path);
        if (!File.Exists(full))
        {
            throw new InvalidOperationException($"İçerik paketi bulunamadı: {path}. Ayar: Content:PackPath");
        }

        return ContentPack.Load(File.ReadAllBytes(full));
    }
}
