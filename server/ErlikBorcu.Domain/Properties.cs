using System.Runtime.CompilerServices;

// Karalık sayısı ve oyun kuralı mutasyonları internal'dır. EF Core eşlemesi (Infrastructure) ve onun testleri görür;
// Api ve Application görmez. Liste ArchitectureTests'te sabitlenmiştir.
[assembly: InternalsVisibleTo("ErlikBorcu.Infrastructure")]
[assembly: InternalsVisibleTo("ErlikBorcu.Infrastructure.Tests")]
