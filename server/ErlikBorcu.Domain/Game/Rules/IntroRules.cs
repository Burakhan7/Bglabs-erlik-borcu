namespace ErlikBorcu.Domain.Game.Rules;

/// <summary>
/// Girişin adım makinesi (F3-04, Kurgu İncili › Night of Inheritance): death → name → first_hero → tutorial_expedition →
/// first_melt → done. Her geçiş yalnızca kendi adımından bir sonrakine gider: adım atlanmaz, geri alınmaz. Geçişi
/// çağıran <see cref="GameState"/>'tir; burada yalnızca sıra denetlenir ve alanlar yazılır (yanlış adım programlama
/// hatasıdır, istemcinin yanlış niyeti GameState'te 409 olur).
/// </summary>
public static class IntroRules
{
    /// <summary>Adımlar, sırasıyla.</summary>
    public static readonly IReadOnlyList<IntroStep> Steps = new[]
    {
        IntroStep.Death, IntroStep.Name, IntroStep.FirstHero, IntroStep.TutorialExpedition, IntroStep.FirstMelt, IntroStep.Done,
    };

    /// <summary>Bir sonraki adım (done'dan sonrası yok).</summary>
    public static IntroStep Next(IntroStep step) => step switch
    {
        IntroStep.Done => throw new InvalidOperationException("Giriş bitti; sonraki adım yok."),
        _ => Steps[Steps.ToList().IndexOf(step) + 1],
    };

    /// <summary>
    /// Yeni kuşağın girişi. Yalnızca ilk kuşak sürümü açık; sonraki kuşakların kısa girişi F6'da (<see cref="IntroVariant"/>).
    /// </summary>
    public static void Begin(Generation generation, IntroVariant variant)
    {
        if (variant != IntroVariant.FirstGeneration || generation.Number != 1)
        {
            throw new NotSupportedException("Yalnızca ilk kuşağın girişi açık; sonraki kuşakların kısa girişi F6'da.");
        }

        generation.SetIntro(IntroStep.Death, variant, null, null, null, null);
    }

    /// <summary>
    /// Girişsiz açılış: kuşak girişi bitmiş sayılır (F3-04'ten önceki hesaplar gibi; sonraki kuşaklar F6'ya kadar ve
    /// girişin kapalı olduğu test sunucusu). Bitiş anı ve dönüşü boştur: hikâye anı yoktur.
    /// </summary>
    public static void Skip(Generation generation) =>
        generation.SetIntro(IntroStep.Done, IntroVariant.FirstGeneration, null, null, null, null);

    /// <summary>death → name ve name → first_hero.</summary>
    public static void Advance(Generation generation, IntroStep from)
    {
        if (from is not (IntroStep.Death or IntroStep.Name))
        {
            throw new InvalidOperationException($"{from} adımı kendi geçişiyle ilerler.");
        }

        Expect(generation, from);
        generation.SetIntro(Next(from), generation.IntroVariant, null, null, null, null);
    }

    /// <summary>first_hero → tutorial_expedition: kapıdaki hikâyeli kahraman kadroya alındı.</summary>
    public static void AdmitHero(Generation generation, Guid heroId)
    {
        Expect(generation, IntroStep.FirstHero);
        generation.SetIntro(IntroStep.TutorialExpedition, generation.IntroVariant, heroId, null, null, null);
    }

    /// <summary>Öğretici sefer başlar (adım değişmez; bir kez).</summary>
    public static void StartTutorial(Generation generation, DateTimeOffset now)
    {
        Expect(generation, IntroStep.TutorialExpedition);
        if (generation.TutorialStartedAt != null)
        {
            throw new InvalidOperationException("Öğretici sefer zaten başladı.");
        }

        generation.SetIntro(IntroStep.TutorialExpedition, generation.IntroVariant, generation.IntroHeroId, now, null, null);
    }

    /// <summary>tutorial_expedition → first_melt: öğretici seferin dönüşü toplandı.</summary>
    public static void CollectTutorial(Generation generation)
    {
        Expect(generation, IntroStep.TutorialExpedition);
        if (generation.TutorialStartedAt == null)
        {
            throw new InvalidOperationException("Öğretici sefer başlamadı.");
        }

        generation.SetIntro(IntroStep.FirstMelt, generation.IntroVariant, generation.IntroHeroId, generation.TutorialStartedAt, null, null);
    }

    /// <summary>first_melt → done: ilk eritme yapıldı. <paramref name="returns"/>: o ana kadar sayılmış Ata Yurdu dönüşü.</summary>
    public static void Complete(Generation generation, long returns, DateTimeOffset now)
    {
        Expect(generation, IntroStep.FirstMelt);
        generation.SetIntro(IntroStep.Done, generation.IntroVariant, generation.IntroHeroId, generation.TutorialStartedAt, now, returns);
    }

    private static void Expect(Generation generation, IntroStep step)
    {
        if (generation.IntroStep != step)
        {
            throw new InvalidOperationException($"Giriş {generation.IntroStep} adımında; {step} beklendi.");
        }
    }
}
