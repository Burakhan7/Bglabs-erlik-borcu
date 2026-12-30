namespace ErlikBorcu.Domain.Game;

/// <summary>
/// Kanon (Kurgu İncili › Teknik notlar, purchases): hiçbir ürün ve reklam ödülü karalik, kahraman güveni, Ak Kam
/// (Ysolde) güveni, graveyard, kor, can özü ve story_choices alanlarına yazamaz. Bu alanların tek yazma yolu
/// <see cref="Rules"/> ad alanındaki oyun kuralı sınıflarıdır.
/// <list type="bullet">
/// <item>İşaretli özelliğin setter'ı private'tır.</item>
/// <item>İşaretli metot ve kurucular internal'dır ve yalnızca <c>ErlikBorcu.Domain.Game.Rules</c>'tan çağrılır.</item>
/// <item>İşaretli sınıfın public kurucusu yoktur; bütün setter'ları private'tır.</item>
/// </list>
/// Üçü de mimari testle (Api.Tests › ArchitectureTests) her build'de denetlenir. Sunucunun satın alma tarafı F8-03'te
/// buna bağlanacak.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Property | AttributeTargets.Method | AttributeTargets.Constructor)]
public sealed class RuleProtectedAttribute : Attribute
{
}
