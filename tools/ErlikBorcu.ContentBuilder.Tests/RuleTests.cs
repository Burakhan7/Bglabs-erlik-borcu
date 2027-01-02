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
    public void Memory_AncestorMustBeALord_OrderMustStartAtOneWithoutGaps_NameInventedIsEvet()
    {
        using (var content = new TestContent())
        {
            content.Append("anilar.csv", "ani_0002,soz_0003,3,Goldblack bir anı daha.");
            var error = Single(content.Validate(), Rules.Memory);
            Assert.Equal(("anilar.csv", 3), (error.File, error.Line));
            Assert.Contains("2 beklenirken 3", error.Message);
        }

        using (var content = new TestContent())
        {
            content.Append("anilar.csv", "ani_0002,soz_0002,1,Erlik bir anı.");
            Assert.Contains("hiçbir boss'un sözlük kaydı değil", Single(content.Validate(), Rules.Memory).Message);
        }

        using (var content = new TestContent())
        {
            content.Replace("anilar.csv", "soz_0003,1,", "soz_0003,0,");
            Assert.Contains("1 ya da büyük", Single(content.Validate(), Rules.Memory).Message);
        }

        using (var content = new TestContent())
        {
            content.Replace("bosslar.csv", "[PH] Gerçek ad,", "[PH] Gerçek ad,hayir");
            var error = Single(content.Validate(), Rules.Memory);
            Assert.Equal("bosslar.csv", error.File);
            Assert.Contains("boş ya da evet", error.Message);
        }

        using (var content = new TestContent())
        {
            content.Replace("bosslar.csv", "[PH] Gerçek ad,", "[PH] Gerçek ad,evet");
            Assert.Empty(content.Validate());
        }
    }

    [Fact]
    public void Floor_BossStatsAndMovesTogether_KormosInTheirLayer_ConfrontationSectionsCounted()
    {
        void Fails(Action<TestContent> change, string file, string message)
        {
            using var content = new TestContent();
            change(content);
            var error = Single(content.Validate(), Rules.Floor);
            Assert.Equal(file, error.File);
            Assert.Contains(message, error.Message);
        }

        Fails(c => c.Replace("bosslar.csv", ",16,15,7,450", ",16,15,7,"), "bosslar.csv", "birlikte dolu ya da birlikte boş");
        Fails(c => c.Replace("bosslar.csv", ",16,15,7,450", ",16,15,7,0"), "bosslar.csv", "1 ya da büyük");
        Fails(c => c.Replace("boss_hamleleri.csv", ",vurus,", ",kacis,"), "boss_hamleleri.csv", "vurus, dalga, guclenme");
        Fails(c => c.Replace("boss_hamleleri.csv", "boss_0001,1,", "boss_0001,2,"), "boss_hamleleri.csv", "1 beklenirken 2");
        Fails(c => c.Replace("boss_hamleleri.csv", "bhm_0001,boss_0001,1,golden_claw,soz_0011,vurus,50,120\n", ""), "bosslar.csv", "en az bir hamlesi");
        Fails(c => c.Replace("kormoslar.csv", "krm_0001,soz_0010", "krm_0001,soz_0011"), "kormoslar.csv", "bir düşman (tur dusman) değil");
        Fails(c => c.Replace("dalgalar.csv", "krm_0001|krm_0001", "krm_0001|krm_0009"), "dalgalar.csv", "kormoslar.csv'de yok");
        Fails(c => c.Replace("dalgalar.csv", "dhv_0001,1", "dhv_0009,1"), "dalgalar.csv", "hiçbir katın düşman havuzu değil");
        Fails(c => c.Replace("yuzlesmeler.csv", "yzl_0006,soz_0003,sahne,,6,,Savaş başlar.\n", ""), "yuzlesmeler.csv", "PC sahnesi 6-10 satır");
        Fails(c => c.Replace("yuzlesmeler.csv", "ozet,,1", "ozet,,2"), "yuzlesmeler.csv", "1 beklenirken 2");
        Fails(c => c.Append("yuzlesmeler.csv", "yzl_0011,soz_0003,karsilama,karanlik,1,,Goldblack bakar."), "yuzlesmeler.csv", "karşılamada ikinci_inis");
        Fails(c => c.Replace("yuzlesmeler.csv", "karsilama,benzer,1,", "karsilama,ikinci_inis,2,"), "yuzlesmeler.csv", "benzer karşılaması yok");
        Fails(c => c.Replace("yuzlesmeler.csv", "sahne,,2,", "sahne,benzer,2,"), "yuzlesmeler.csv", "yalnızca karşılamada");

        using var valid = new TestContent();
        Assert.Empty(valid.Validate());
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

    // ---- Replikler (F3-03) ----

    [Fact]
    public void Condition_UnknownAddress_Fails()
    {
        using var content = new TestContent();
        content.Replace("replikler.csv", "rep_0001,soz_0001,on_item_melt,hitap==er,", "rep_0001,soz_0001,on_item_melt,hitap==efendim,");

        var error = Single(content.Validate(), Rules.Condition);
        Assert.Equal(2, error.Line);
        Assert.Contains("efendim", error.Message);
    }

    [Theory]
    [InlineData("karalik>=50", "bilinmeyen koşul anahtarı")]
    [InlineData("kat==ikinci", "tamsayı")]
    [InlineData("hitap>=er", "yalnızca ==")]
    [InlineData("hitap==er&hitap==erlik", "bir kez")]
    public void Condition_BadSyntax_Fails(string condition, string message)
    {
        using var content = new TestContent();
        content.Replace("replikler.csv", "rep_0001,soz_0001,on_item_melt,hitap==er,", $"rep_0001,soz_0001,on_item_melt,{condition},");

        Assert.Contains(message, Single(content.Validate(), Rules.Condition).Message);
    }

    [Fact]
    public void Sales_OnAStoryCharacter_Fails()
    {
        using var content = new TestContent();
        content.Replace("replikler.csv", "Tamu’da sessizlik.,kural4", "Tamu’da sessizlik.,kural4|satis");

        var error = Single(content.Validate(), Rules.Sales);
        Assert.Equal(7, error.Line);
        Assert.Contains("kural 16", error.Message);
    }

    [Fact]
    public void Sales_OnANonStorySpeaker_Passes()
    {
        using var content = new TestContent();
        content.Replace("replikler.csv", "rep_0006,soz_0001,", "rep_0006,soz_0004,")
            .Replace("replikler.csv", "Tamu’da sessizlik.,kural4", "Tamu’da sessizlik.,kural4|satis");

        Assert.Empty(content.Validate());
    }

    // Kural kimliğe bakar: Crow, BarkEngine.Crow (soz_0003). Test sözlüğünde soz_0003 başka bir adla durur; kural için önemsiz.

    [Fact]
    public void MissingAddress_CrowTriggerWithOnlyEr_FailsForErlikAndMaster()
    {
        using var content = new TestContent();
        AppendCrow(content, "on_test", "hitap==er", "hitap==er", "hitap==er", "hitap==er", "hitap==er");

        var errors = content.Validate();
        Assert.Equal(2, errors.Count);
        Assert.All(errors, e => Assert.Equal(Rules.MissingAddress, e.Rule));
        Assert.Contains(errors, e => e.Message.Contains("\"on_test\" için Crow'un \"erlik\" hitabında satır yok"));
        Assert.Contains(errors, e => e.Message.Contains("\"master\""));
        Assert.All(errors, e => Assert.Equal(12, e.Line));
    }

    [Fact]
    public void MissingAddress_AnyLineCoversEveryAddress()
    {
        using var content = new TestContent();
        AppendCrow(content, "on_test", "hitap==er", "hitap==er", "", "hitap==er", "hitap==er");

        Assert.Empty(content.Validate());
    }

    [Fact]
    public void MissingAddress_EachAddressOnce_Passes()
    {
        using var content = new TestContent();
        AppendCrow(content, "on_test", "hitap==er", "hitap==erlik", "hitap==master&kat>=2", "hitap==er", "hitap==er");

        Assert.Empty(content.Validate());
    }

    [Fact]
    public void MissingAddress_OtherSpeakersAreNotChecked()
    {
        // Test içeriğinin tüm replikleri soz_0001'e ait ve yalnızca "er" hitabında: Crow değil, kural bakmaz.
        using var content = new TestContent();

        Assert.DoesNotContain(content.Validate(), e => e.Rule == Rules.MissingAddress);
    }

    // ---- Hikâye anı tetikleyicileri (F3-04) ----

    [Fact]
    public void StoryTrigger_OneCrowLineForEr_IsExemptFromLineCountAndAddresses()
    {
        // Girişin kanon satırı: tetikleyici başına tek satır, tek hitap. replik-sayisi ve eksik-hitap uygulanmaz.
        using var content = new TestContent();
        AppendCrow(content, "on_intro_name", "hitap==er");

        Assert.Empty(content.Validate());
    }

    [Fact]
    public void StoryTriggerPrefix_IsNotAWayAroundTheRulesForOtherTriggers()
    {
        using var content = new TestContent();
        AppendCrow(content, "on_introduction", "hitap==er");

        var rules = content.Validate().Select(e => e.Rule).ToArray();
        Assert.Contains(Rules.LinesPerTrigger, rules);
        Assert.Contains(Rules.MissingAddress, rules);
    }

    private static void AppendCrow(TestContent content, string trigger, params string[] conditions)
    {
        for (var i = 0; i < conditions.Length; i++)
        {
            content.Append("replikler.csv", $"rep_{20 + i:D4},soz_0003,{trigger},{conditions[i]},10,0,2,Test satırı.,kural8");
        }
    }
}
