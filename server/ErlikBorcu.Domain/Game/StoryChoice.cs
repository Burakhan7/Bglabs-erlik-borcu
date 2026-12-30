namespace ErlikBorcu.Domain.Game;

/// <summary>Büyük seçimler (kanon kimlikleri: kat3, kat6, kat8, final). Kuşak başına birer kez.</summary>
public enum StoryChoiceId
{
    Floor3 = 0,
    Floor6 = 1,
    Floor8 = 2,
    Final = 3,
}

/// <summary>Verilmiş bir büyük seçim. Veritabanında (kuşak, seçim) benzersizdir.</summary>
[RuleProtected]
public sealed class StoryChoice
{
    private StoryChoice()
    {
        Outcome = "";
    }

    internal StoryChoice(Guid id, Guid accountId, Guid generationId, StoryChoiceId choice, string outcome, DateTimeOffset now)
    {
        Id = id;
        AccountId = accountId;
        GenerationId = generationId;
        Choice = choice;
        Outcome = outcome;
        ChosenAt = now;
    }

    public Guid Id { get; private set; }

    public Guid AccountId { get; private set; }

    public Guid GenerationId { get; private set; }

    public StoryChoiceId Choice { get; private set; }

    /// <summary>Sonuç kimliği (ör. kat3: kurban / ret). Değerler içerikte, F3'te.</summary>
    public string Outcome { get; private set; }

    public DateTimeOffset ChosenAt { get; private set; }

    /// <summary>Kanondaki kimlik: kat3, kat6, kat8, final.</summary>
    public static string CanonId(StoryChoiceId choice) => choice switch
    {
        StoryChoiceId.Floor3 => "kat3",
        StoryChoiceId.Floor6 => "kat6",
        StoryChoiceId.Floor8 => "kat8",
        StoryChoiceId.Final => "final",
        _ => throw new ArgumentOutOfRangeException(nameof(choice)),
    };

    public static StoryChoiceId FromCanonId(string id) => id switch
    {
        "kat3" => StoryChoiceId.Floor3,
        "kat6" => StoryChoiceId.Floor6,
        "kat8" => StoryChoiceId.Floor8,
        "final" => StoryChoiceId.Final,
        _ => throw new ArgumentOutOfRangeException(nameof(id), id, "Bilinmeyen büyük seçim."),
    };
}
