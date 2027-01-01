using System;
using System.Collections.Generic;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Random;

namespace ErlikBorcu.Core.Combat
{
    /// <summary>
    /// Kazanılan boss savaşının ödülü (F2-06): kor ve ganimet. Ganimet, oturumun yalnızca sunucuda bilinen ganimet
    /// yaprağından (<see cref="DescentSeed.BossLoot"/>) üretilir; istemcinin bildiği boss_seed'den ve girdi kaydından
    /// bağımsızdır. Değerler yer tutucudur (<see cref="BattleBalance.VictoryEmbersPerLayer"/>,
    /// <see cref="BattleBalance.VictoryLootItems"/>). Kat ilerlemesi (boss yenildi) sunucunun kaydıdır, burada değil.
    /// </summary>
    public sealed class BossReward
    {
        private BossReward(long embers, IReadOnlyList<ItemInstance> loot)
        {
            Embers = embers;
            Loot = loot;
        }

        public long Embers { get; }

        public IReadOnlyList<ItemInstance> Loot { get; }

        /// <param name="emberMultiplier">Kor çarpanı (<see cref="Expeditions.EmberGain.Multiplier"/>): örs ısısı ve Kat 3 reddi.</param>
        public static BossReward Victory(ContentPack pack, Layer layer, BossLootSeed seed, Fixed emberMultiplier)
        {
            if (pack == null)
            {
                throw new ArgumentNullException(nameof(pack));
            }

            if (layer == null)
            {
                throw new ArgumentNullException(nameof(layer));
            }

            if (emberMultiplier <= Fixed.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(emberMultiplier), "Kor çarpanı pozitif olmalı.");
            }

            var embers = (Fixed.FromInt(checked(BattleBalance.VictoryEmbersPerLayer * layer.Order)) * emberMultiplier).RoundToLong();
            var generator = new ItemGenerator(pack);
            var rng = seed.CreateRandom();
            var loot = new List<ItemInstance>();
            for (var i = 0; i < BattleBalance.VictoryLootItems; i++)
            {
                loot.Add(generator.Generate(layer, rng));
            }

            return new BossReward(embers, loot.AsReadOnly());
        }
    }
}
