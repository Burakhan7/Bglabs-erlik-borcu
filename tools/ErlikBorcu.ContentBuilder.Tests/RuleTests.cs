using ErlikBorcu.ContentBuilder;

namespace ErlikBorcu.ContentBuilder.Tests;

public class RuleTests
{
    private static ValidationError Single(List<ValidationError> errors, string rule)
    {
        Assert.True(errors.Count == 1, string.Join("\n", errors));
        Assert.Equal(rule, errors[0].Rule);
        return errors[0];
    }

    [Fact]
    public void ValidContent_Passes()
    {
        using var content = new TestContent();
        var errors = content.Validate();
        Assert.True(errors.Count == 0, string.Join("\n", errors));
    }

    [Fact]
    public void LineLength_91Characters_Fails()
    {
        using var content = new TestContent();
        content.Replace("replikler.csv", new string('a', 90), new string('a', 91));

        var error = Single(content.Validate(), Rules.LineLength);
        Assert.Equal("replikler.csv", error.File);
        Assert.Equal(11, error.Line);
        Assert.Contains("91 karakter", error.Message);
    }

    [Fact]
    public void LineLength_CountsEachLineOfAMultilineText()
    {
        using var content = new TestContent();
        // 2. satır 3. satırda devam eden çok satırlı bir lore; uzun olan ikinci satırı.
        content.Replace("esyalar.csv", "Sapı hâlâ sıcak.", "Sapı " + new string('ı', 90));

        var error = Single(content.Validate(), Rules.LineLength);
        Assert.Equal(3, error.Line);
    }

    [Fact]
    public void LinesPerTrigger_Four_Fails()
    {
        using var content = new TestContent();
        content.Replace("replikler.csv", "rep_0005,soz_0001,on_item_melt", "rep_0005,soz_0001,on_item_burn");

        var errors = content.Validate();
        Assert.Equal(2, errors.Count);
        Assert.All(errors, e => Assert.Equal(Rules.LinesPerTrigger, e.Rule));
        Assert.Contains(errors, e => e.Message.Contains("\"on_item_melt\" için 4 replik"));
    }

    [Fact]
    public void Glossary_UnknownNameMidSentence_Fails()
    {
        using var content = new TestContent();
        content.Replace("bosslar.csv", "Koru çalar,", "Koru Morgana için çalar,");

        var error = Single(content.Validate(), Rules.Glossary);
        Assert.Equal("bosslar.csv", error.File);
        Assert.Contains("\"Morgana\"", error.Message);
    }

    [Fact]
    public void Glossary_SentenceStartWithSuffix_Fails()
    {
        using var content = new TestContent();
        content.Replace("replikler.csv", "Tamu’da sessizlik.", "Ötüken’de sessizlik.");

        Assert.Contains("\"Ötüken\"", Single(content.Validate(), Rules.Glossary).Message);
    }

    [Fact]
    public void Glossary_ShortFormOfAMultiWordTerm_Fails()
    {
        using var content = new TestContent();
        content.Replace("replikler.csv", "The Black Crow kanat çırptı.", "Crow kanat çırptı.");

        Assert.Contains("\"Crow\"", Single(content.Validate(), Rules.Glossary).Message);
    }

    [Fact]
    public void Glossary_ReportsAdjacentUnknownWordsAsOnePhrase()
    {
        using var content = new TestContent();
        content.Replace("bosslar.csv", "Koru çalar,", "Koru Iron Gate için çalar,");

        Assert.Contains("\"Iron Gate\"", Single(content.Validate(), Rules.Glossary).Message);
    }

    [Fact]
    public void Glossary_OldNameNoteIsNotChecked_ButTheRestOfTheDefinitionIs()
    {
        using var content = new TestContent();
        // Notun içindeki "Kara Karga" denetlenmez (geçerli veride var); notun dışında denetlenir.
        content.Replace("sozluk.csv", "Erlik’e eşlik eden karga.", "Erlik’e eşlik eden Kara Karga.");

        Assert.Contains("\"Kara Karga\"", Single(content.Validate(), Rules.Glossary).Message);
    }

    [Fact]
    public void Glossary_SentenceStartTermWithNumber_PassesOnlyWhenTermIsInGlossary()
    {
        using var content = new TestContent();
        content.Replace("sozluk.csv", "soz_0009,Kat,yer,Tamu’nun bir katı.,Layer\n", "");
        // Geçerli veride "Kat 1’in efendisi." cümle başında; ardından sayı geldiği için yine aday.
        Assert.Contains("\"Kat\"", Single(content.Validate(), Rules.Glossary).Message);

        content.Append("sozluk.csv", "soz_0009,Kat,yer,Tamu’nun bir katı.,Layer");
        Assert.Empty(content.Validate());
    }

    [Fact]
    public void Glossary_ExemptWordFails_WhenNotExempt()
    {
        using var content = new TestContent();

        var error = Single(content.Validate(exemptions: new[] { "Oath Ring" }), Rules.Glossary);
        Assert.Contains("\"Staff\"", error.Message);
    }

    [Fact]
    public void Required_EmptyColumn_Fails()
    {
        using var content = new TestContent();
        content.Replace("katlar.csv", "tamu,dhv_0001", ",dhv_0001");

        Assert.Contains("bolge boş", Single(content.Validate(), Rules.Required).Message);
    }

    [Fact]
    public void Required_OptionalColumnMayBeEmpty()
    {
        using var content = new TestContent();
        content.Replace("replikler.csv", "on_item_melt,hitap==er,", "on_item_melt,,");

        Assert.Empty(content.Validate());
    }

    [Fact]
    public void UniqueId_Duplicate_Fails()
    {
        using var content = new TestContent();
        content.Replace("sozluk.csv", "soz_0008,", "soz_0007,");

        var error = Single(content.Validate(), Rules.UniqueId);
        Assert.Equal(9, error.Line);
        Assert.Contains("8. satırda da var", error.Message);
    }

    [Fact]
    public void IdFormat_WrongPrefix_Fails()
    {
        using var content = new TestContent();
        content.Replace("affixler.csv", "affix_0001", "afx_0001");

        Assert.Equal(Rules.IdFormat, Single(content.Validate(), Rules.IdFormat).Rule);
    }

    [Fact]
    public void Reference_MissingTarget_Fails()
    {
        using var content = new TestContent();
        content.Replace("katlar.csv", "boss_0001", "boss_0009");

        var error = Single(content.Validate(), Rules.Reference);
        Assert.Equal("katlar.csv", error.File);
        Assert.Contains("bosslar.csv", error.Message);
    }

    [Fact]
    public void Reference_TargetTableDependsOnMarkType()
    {
        using var content = new TestContent();
        // Kahraman izi hero_ tablosuna gider; soz_ kimliği orada yoktur.
        content.Replace("esyalar.csv", "kahraman,hero_0001", "kahraman,soz_0001");

        Assert.Contains("kahramanlar.csv", Single(content.Validate(), Rules.Reference).Message);
    }

    [Fact]
    public void Header_MissingColumn_Fails()
    {
        using var content = new TestContent();
        content.Replace("affixler.csv", ",nadirlik_agirligi", "");

        Assert.Contains("nadirlik_agirligi", Single(content.Validate(), Rules.Header).Message);
    }
}
