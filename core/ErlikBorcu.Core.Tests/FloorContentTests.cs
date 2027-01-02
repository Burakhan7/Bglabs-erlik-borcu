using System;
using System.IO;
using System.Linq;
using ErlikBorcu.Core.Combat;
using ErlikBorcu.Core.Confrontations;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Lineage;
using ErlikBorcu.Core.Numerics;
using Xunit;

namespace ErlikBorcu.Core.Tests;

/// <summary>
/// F3-08: Kat 1 içeriği. Goldblack'in savaş tanımı içerikten gelir (F1-09'daki değerlerle birebir), dalgalar derinliği eşit
/// böler, yüzleşmenin hangi satırlarla açılacağı kuşağın inişi ve Blackening kademesinden seçilir.
/// </summary>
public class FloorContentTests
{
    private static readonly ContentPack Real = ContentPack.Load(ContentPackTests.RealPackBytes.Value);

    private static readonly ContentPack Test = ContentPack.Load(File.ReadAllText(ItemGeneratorTests.TestPackPath));

    [Fact]
    public void RealPack_Goldblack_HasTheF109Definition_FromContent()
    {
        var goldblack = Real.Layers.Single(l => l.Order == 1).Boss;
        var d = BattleBalance.For(goldblack);

        Assert.Equal("Goldblack", d.Name);
        Assert.Equal(Fixed.FromInt(16), d.Damage);
        Assert.Equal(Fixed.FromInt(15), d.Toughness);
        Assert.Equal(Fixed.FromInt(7), d.Speed);
        Assert.Equal(450, d.MaxHp);
        Assert.Equal(new[] { "golden_claw", "molten_wave", "ember_hunger" }, d.Moves.Select(m => m.Id));
        Assert.Equal(new[] { "Golden Claw", "Molten Wave", "Ember Hunger" }, d.Moves.Select(m => m.Name));
        Assert.Equal(new[] { BossMoveKind.Strike, BossMoveKind.Wave, BossMoveKind.Empower }, d.Moves.Select(m => m.Kind));
        Assert.Equal(new[] { 50, 30, 20 }, d.Moves.Select(m => m.Weight));
        Assert.Equal(new[] { Fixed.FromPercent(120), Fixed.FromPercent(60), Fixed.FromPercent(15) }, d.Moves.Select(m => m.Power));

        // Yalnızca Goldblack'in tanımı var; Kat 2 ve 3 bu görevde yok.
        Assert.Equal(new[] { goldblack }, Real.Bosses.Where(BattleBalance.HasDefinition));
        Assert.Throws<NotSupportedException>(() => BattleBalance.For(Real.Layers.Single(l => l.Order == 2).Boss));
    }

    [Fact]
    public void RealPack_Kat1_HasThreeKormos_InItsWaves_AndOnlyKat1HasWaves()
    {
        var kat1 = Real.Layers.Single(l => l.Order == 1);

        Assert.Equal(3, Real.Kormos.Count);
        Assert.All(Real.Kormos, k => Assert.Equal(GlossaryKind.Enemy, k.Glossary.Kind));
        Assert.All(Real.Kormos, k => Assert.Equal(kat1.Id, k.LayerId));
        Assert.Equal(Enumerable.Range(1, kat1.Waves.Count), kat1.Waves.Select(w => w.Order));
        Assert.Equal(Real.Kormos.Select(k => k.Id), kat1.Waves.SelectMany(w => w.Kormos).Select(k => k.Id).Distinct().OrderBy(i => i));
        Assert.All(Real.Layers.Where(l => l.Order > 1), l => Assert.Empty(l.Waves));
    }

    [Fact]
    public void RealPack_GoldblacksConfrontation_FirstLineIsCanon_RestArePlaceholders()
    {
        var ancestor = Real.Layers.Single(l => l.Order == 1).Boss.Glossary.Id;
        var scene = Real.ConfrontationOf(ancestor, ConfrontationSection.Scene);
        var summary = Real.ConfrontationOf(ancestor, ConfrontationSection.Summary);
        const string First = "Sen de mi borcu ödemeye geldin? Ben de öyle başladım.";

        Assert.InRange(scene.Count, 6, 10);
        Assert.InRange(summary.Count, 1, 2);
        Assert.Equal(First, scene[0].Text);
        Assert.Equal(First, summary[0].Text);
        Assert.Equal(ancestor, scene[0].Speaker!.Id);
        Assert.All(scene.Skip(1).Concat(summary.Skip(1)), l => Assert.StartsWith("[PH]", l.Text, StringComparison.Ordinal));
        Assert.Equal("Yine mi sen?", Real.ConfrontationOf(ancestor, ConfrontationSection.Greeting, GreetingSituation.SecondDescent)[0].Text);
        Assert.Equal("Sen de benim gibisin.", Real.ConfrontationOf(ancestor, ConfrontationSection.Greeting, GreetingSituation.Resembling)[0].Text);
        // Üçüncü inişte susar: satırlar konuşma değil, sahne notu.
        Assert.All(Real.ConfrontationOf(ancestor, ConfrontationSection.Greeting, GreetingSituation.LaterDescent), l => Assert.Null(l.Speaker));
        // Tekrar savaşı bütçesi 6 satır.
        Assert.Equal(6, Real.ConfrontationLines.Count(l => l.Section == ConfrontationSection.Greeting));
    }

    [Theory]
    [InlineData(0, 1, 4)]
    [InlineData(2499, 1, 4)]
    [InlineData(2500, 2, 3)]
    [InlineData(7500, 4, 1)]
    [InlineData(9999, 4, 1)]
    [InlineData(-5, 1, 4)]
    public void Waves_SplitTheDepthEvenly(int depth, int number, int left)
    {
        var layer = Test.Layers[0];
        var p = ExpeditionWaves.At(layer, depth);

        Assert.Equal(number, p.Number);
        Assert.Equal(4, p.Count);
        Assert.Equal(left, p.Left);
        Assert.Equal(layer.Waves[number - 1], p.Current);
    }

    [Fact]
    public void Waves_AtTheGate_NoneAreLeft_AndALayerWithoutWavesHasNone()
    {
        var gate = ExpeditionWaves.At(Test.Layers[0], ExpeditionBalance.FullDepth);
        Assert.Null(gate.Current);
        Assert.Equal(0, gate.Left);
        Assert.Equal(4, gate.Number);

        var none = ExpeditionWaves.At(Test.Layers[1], 5000);
        Assert.Null(none.Current);
        Assert.Equal(0, none.Count);
    }

    [Theory]
    [InlineData(2, BlackeningTier.Er, GreetingSituation.SecondDescent)]
    [InlineData(2, BlackeningTier.Erlik, GreetingSituation.SecondDescent)]
    [InlineData(3, BlackeningTier.Erlik, GreetingSituation.LaterDescent)]
    [InlineData(7, BlackeningTier.Er, GreetingSituation.LaterDescent)]
    [InlineData(2, BlackeningTier.Master, GreetingSituation.Resembling)]
    [InlineData(3, BlackeningTier.Abyss, GreetingSituation.Resembling)]
    public void Greeting_HighBlackeningFirst_ThenTheDescent(int descent, BlackeningTier tier, GreetingSituation expected) =>
        Assert.Equal(expected, ConfrontationRules.SituationOf(descent, tier));

    [Fact]
    public void FirstDescent_OpensTheScene_AndItsSummary_WhateverTheTier()
    {
        var boss = Test.Bosses[0];
        foreach (var tier in Enum.GetValues<BlackeningTier>())
        {
            var open = ConfrontationRules.Open(Test, boss, 1, tier)!;
            Assert.Equal(ConfrontationKind.Scene, open.Kind);
            Assert.Equal(Enumerable.Range(1, 6), open.Lines.Select(l => l.Order));
            Assert.All(open.Lines, l => Assert.Equal(ConfrontationSection.Scene, l.Section));
            Assert.Equal(new[] { "Summary 1." }, open.Summary.Select(l => l.Text));
        }
    }

    [Fact]
    public void Redescent_OpensTheGreeting_OnBothPlatforms()
    {
        var boss = Test.Bosses[0];
        var second = ConfrontationRules.Open(Test, boss, 2, BlackeningTier.Er)!;
        Assert.Equal(ConfrontationKind.Greeting, second.Kind);
        Assert.Equal(new[] { "Second." }, second.Lines.Select(l => l.Text));
        Assert.Equal(second.Lines, second.Summary);

        Assert.Equal(new[] { "Silent." }, ConfrontationRules.Open(Test, boss, 3, BlackeningTier.Erlik)!.Lines.Select(l => l.Text));
        Assert.Equal(new[] { "Like me.", "Like me 2." }, ConfrontationRules.Open(Test, boss, 4, BlackeningTier.Abyss)!.Lines.Select(l => l.Text));
        Assert.Null(ConfrontationRules.Open(Test, Test.Bosses[1], 1, BlackeningTier.Er));
        Assert.Throws<ArgumentOutOfRangeException>(() => ConfrontationRules.Open(Test, boss, 0, BlackeningTier.Er));
    }
}
