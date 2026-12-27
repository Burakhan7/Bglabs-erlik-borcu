"""ErlikBorcu.Core.Expeditions (sıradan sefer) için bağımsız referans.

Kuşam ve loot item_generation_ref.py ile üretilir (aynı test paketi). Her dakika kendi yaprağından gelir:
H(sefer_seed, MINUTE, dakika_no). Çıktı core/ErlikBorcu.Core.Tests/ExpeditionTests.cs'teki 10 seferlik vektördür;
F1-11 aynılarını IL2CPP'de karşılaştırır.

Çalıştırma (deponun kökünden): python3 tools/reference/expedition_ref.py
"""

import hashlib
import importlib.util
import pathlib

_spec = importlib.util.spec_from_file_location("item_generation_ref", pathlib.Path(__file__).with_name("item_generation_ref.py"))
g = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(g)

KOL = 20261222
SCALE = 1_000_000

# ExpeditionBalance (yer tutucu denge değerleri)
CLASS_BASE = {"Vanguard": [8, 14, 6], "Hunter": [12, 6, 10], "Shaman": [10, 8, 8], "Wolf": [11, 7, 12]}
DIFFICULTY = [25, 40, 55, 70, 85, 100, 115, 130, 145]
DEPTH_PER_MINUTE = [84, 42, 28, 21, 17, 14, 12, 11, 10]
EMBERS_PER_KILL = [1, 2, 3, 4, 5, 6, 7, 8, 9]
KILLS_AT_PARITY = 4
KILL_RATIO_CAP = 3
LOOT_PERMILLE = 25
DEFEAT_GRACE = 10
INJURED = 800_000  # 0.8 (kanon)
TRUST = [1_000_000, 1_020_000, 1_040_000, 1_060_000, 1_080_000, 1_100_000]  # HeroTrustBalance (yer tutucu, F1-10)
FULL_DEPTH = 10_000
ROLE = {"hasar": 0, "dayaniklilik": 1, "hiz": 2}


def mdr(a, b, c):
    """Int128Math.MulDivRound: a·b/c, en yakına, yarımda sıfırdan uzağa."""
    n = a * b
    q, r = divmod(abs(n), abs(c))
    if 2 * r >= abs(c):
        q += 1
    return q if (n >= 0) == (c > 0) else -q


def chance(rng, numerator, denominator):
    return rng.next_int(denominator) < numerator


def stat(pack, member, s):
    """StatCalculator: yüzdeler toplanıp bir kez, sonra çarpanlar küçükten büyüğe (yaralılık, güven > 0 ise güven)."""
    value = CLASS_BASE[member["class"]][s] * SCALE
    roles = {a["id"]: ROLE[a["rol"]] for a in pack["affixes"]}
    percents = sorted(raw for item in member["items"] for a, raw in item["affixes"] if roles[a] == s)
    if percents:
        value = mdr(value, SCALE + sum(percents), SCALE)
    trust = member.get("trust", 0)
    multipliers = ([INJURED] if member["injured"] else []) + ([TRUST[trust]] if trust > 0 else [])
    for m in sorted(multipliers):
        value = mdr(value, m, SCALE)
    return value


def power(pack, team):
    return sum(stat(pack, m, s) for m in team for s in range(3))


def run(pack, layer, team, duration, start_depth, sefer, multiplier, minute_rng=None, loot_factor=1):
    """Bir seferi koşar. Derin sefer (deep_ref.py) dakika yaprağını minute_rng ile, 3 katı loot_factor ile verir."""
    if minute_rng is None:
        minute_rng = lambda m: g.minute_rng(KOL, 0, 0, sefer, m)
    order = int(layer["sira"])
    p = power(pack, team)
    d = DIFFICULTY[order - 1] * SCALE
    defeat = min(duration, max(1, DEFEAT_GRACE * max(0, p) // d)) if p < d else None
    minutes = defeat if defeat is not None else duration
    effective = max(0, min(p, d * KILL_RATIO_CAP))
    expected = mdr(effective * KILLS_AT_PARITY, SCALE, d)

    kills = embers = 0
    depth = start_depth
    loot = []
    for m in range(minutes):
        rng = minute_rng(m)
        k = expected // SCALE + (1 if chance(rng, expected % SCALE, SCALE) else 0)
        for _ in range(k):
            if chance(rng, LOOT_PERMILLE * loot_factor, 1000):
                loot.append(g.generate_item(pack, layer, rng))
        kills += k
        # (Fixed.FromInt(öldürme × kor) × çarpan).RoundToLong()
        embers += mdr(mdr(k * EMBERS_PER_KILL[order - 1] * loot_factor * SCALE, multiplier, SCALE), 1, SCALE)
        depth = min(FULL_DEPTH, depth + DEPTH_PER_MINUTE[order - 1])

    digest = hashlib.sha256("\n".join(g.describe(i) for i in loot).encode()).hexdigest()[:16]
    injured_after = "".join("1" if defeat is not None else "0" for _ in team)
    return "|".join(str(x) for x in [
        p, defeat if defeat is not None else "-", minutes, kills, len(loot), digest, embers, depth,
        int(depth >= FULL_DEPTH), int(defeat is not None), injured_after,
    ])


def drop(pack, layer_index, minute):
    return g.generate_item(pack, pack["layers"][layer_index], g.minute_rng(KOL, 0, 0, 1, minute))


# (kat, süre, başlangıç derinliği onbinde bir, sefer no, kor çarpanı ham, takım)
# takım: (kahraman, sınıf, kuşam [(kat, dakika) item_generation_ref.VECTOR'dan], yaralı)
EXPEDITIONS = [
    (0, 30, 0, 200, SCALE, [("hero_0001", "Shaman", [], False)]),
    (0, 60, 9500, 201, SCALE, [("hero_0001", "Vanguard", [(0, 2336)], False), ("hero_0002", "Hunter", [(0, 10)], False)]),
    (1, 45, 0, 202, SCALE, [("hero_0001", "Shaman", [], False)]),
    (1, 90, 1000, 203, SCALE, [("hero_0001", "Vanguard", [(0, 2336)], False), ("hero_0002", "Hunter", [(0, 10)], True),
                               ("hero_0003", "Wolf", [(1, 31)], False)]),
    (2, 120, 0, 204, SCALE, [("hero_0001", "Vanguard", [], False), ("hero_0002", "Hunter", [], False),
                             ("hero_0003", "Shaman", [], False), ("hero_0004", "Wolf", [], False)]),
    (0, 120, 0, 205, SCALE, [("hero_0001", "Wolf", [(1, 31)], True)]),
    (0, 200, 5000, 206, SCALE, [("hero_0001", "Vanguard", [], False), ("hero_0002", "Hunter", [], False),
                                ("hero_0003", "Wolf", [], False)]),
    (1, 60, 0, 207, SCALE, [("hero_0001", "Vanguard", [(0, 2336)], False), ("hero_0002", "Hunter", [(0, 10)], False),
                            ("hero_0003", "Wolf", [(1, 31)], False), ("hero_0004", "Shaman", [(2, 0)], False)]),
    (2, 15, 0, 208, SCALE, [("hero_0001", "Hunter", [], False)]),
    (0, 60, 0, 209, 1_500_000, [("hero_0001", "Vanguard", [], False)]),
]


def main():
    pack = g.load(g.PACK)
    for layer_index, duration, start, sefer, multiplier, team in EXPEDITIONS:
        members = [{"class": c, "items": [drop(pack, *d) for d in items], "injured": inj} for _, c, items, inj in team]
        print(run(pack, pack["layers"][layer_index], members, duration, start, sefer, multiplier))


if __name__ == "__main__":
    main()
