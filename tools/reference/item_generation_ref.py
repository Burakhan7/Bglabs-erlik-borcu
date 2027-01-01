"""ErlikBorcu.Core.Items.ItemGenerator için bağımsız referans.

Seed ağacını (F1-01), xorshift128+'nın reddetme yöntemli tamsayı çekişlerini ve eşya üretiminin çekiş
sırasını yeniden kurar; içerik olarak core/ErlikBorcu.Core.Tests/TestData/item-pack.json'u okur.
Çıktısı core/ErlikBorcu.Core.Tests/ItemGeneratorTests.cs'teki 10 eşyalık vektördür; F1-11 aynılarını
IL2CPP'de karşılaştırır.

Çalıştırma (deponun kökünden): python3 tools/reference/item_generation_ref.py
"""

import json
import pathlib

M64 = (1 << 64) - 1
GAMMA = 0x9E3779B97F4A7C15
PACK = pathlib.Path(__file__).resolve().parents[2] / "core/ErlikBorcu.Core.Tests/TestData/item-pack.json"

RARITIES = ["Common", "Wrought", "Rare", "Epic", "Ancestral"]
RARITY_KEYS = {"siradan": 0, "islenmis": 1, "nadir": 2, "destan": 3, "ata": 4}
SLOTS = ["Weapon", "Armor", "Ring"]
SLOT_KEYS = {"silah": 0, "zirh": 1, "yuzuk": 2}

# ItemBalance (yer tutucu denge değerleri)
RARITY_WEIGHTS = [
    [6000, 2800, 1000, 180, 20], [5600, 2950, 1150, 270, 30], [5200, 3050, 1300, 400, 50],
    [4800, 3100, 1450, 570, 80], [4400, 3150, 1600, 740, 110], [4000, 3150, 1750, 950, 150],
    [3600, 3150, 1900, 1150, 200], [3200, 3100, 2050, 1400, 250], [2800, 3000, 2200, 1700, 300],
]
AFFIX_COUNT = [0, 1, 2, 3, 3]


def mix(x):
    z = (x + GAMMA) & M64
    z = ((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9) & M64
    z = ((z ^ (z >> 27)) * 0x94D049BB133111EB) & M64
    return z ^ (z >> 31)


def tag(name):
    return int.from_bytes(name.encode("ascii"), "big")


def H(parent, t, *params):
    h = mix(parent ^ tag(t))
    h = mix(h ^ len(params))
    for p in params:
        h = mix(h ^ p)
    return h


class XorShift:
    def __init__(self, seed):
        s0, s1 = mix(seed), mix((seed + GAMMA) & M64)
        if s0 == 0 and s1 == 0:
            s1 = GAMMA
        self.s = [s0, s1]

    def next_ulong(self):
        s1, s0 = self.s
        r = (s0 + s1) & M64
        self.s[0] = s0
        s1 ^= (s1 << 23) & M64
        self.s[1] = s1 ^ s0 ^ (s1 >> 18) ^ (s0 >> 5)
        return r

    def _below(self, rng):
        limit = M64 - (M64 % rng)
        while True:
            v = self.next_ulong()
            if v < limit:
                return v % rng

    def next_int(self, max_exclusive):
        return self._below(max_exclusive)

    def next_long_inclusive(self, lo, hi):
        rng = (hi - lo + 1) & M64
        if rng == 0:
            v = self.next_ulong()
        else:
            v = ((lo & M64) + self._below(rng)) & M64
        return v - (1 << 64) if v >= 1 << 63 else v


def minute_rng(kol, gen, descent, sefer, minute):
    s = H(H(H(H(kol, "GEN", gen), "DESCENT", descent), "SEFER", sefer), "MINUTE", minute)
    return XorShift(s)


def load(path):
    t = json.loads(path.read_text(encoding="utf-8"))["tables"]
    by_id = lambda rows: sorted(rows, key=lambda r: r["id"].encode())
    return {
        "items": by_id(t["esyalar"]),
        "affixes": by_id(t["affixler"]),
        "layers": by_id(t["katlar"]),
        "bosses": {b["id"]: b for b in t["bosslar"]},
    }


def roll_affixes(pack, slot, count, rng, excluded=()):
    """AffixPools.Roll: (affix_id, ham değer) listesi; excluded havuza girmez (reroll'da kilitliler)."""
    slot_key = [k for k, v in SLOT_KEYS.items() if v == slot][0]
    pool = [a for a in pack["affixes"] if int(a["nadirlik_agirligi"]) > 0
            and slot_key in a["izin_verilen_yuvalar"].split("|") and a["id"] not in excluded]
    rolled = []
    while len(rolled) < count and pool:
        r = rng.next_int(sum(int(a["nadirlik_agirligi"]) for a in pool))
        index = 0
        while r >= int(pool[index]["nadirlik_agirligi"]):
            r -= int(pool[index]["nadirlik_agirligi"])
            index += 1
        a = pool.pop(index)
        raw = rng.next_long_inclusive(int(a["deger_min"]) * 10_000, int(a["deger_max"]) * 10_000)
        rolled.append((a["id"], raw))
    return rolled


def generate_item(pack, layer, rng):
    item_id = rng.next_ulong()
    weights = RARITY_WEIGHTS[int(layer["sira"]) - 1]
    r = rng.next_int(sum(weights))
    rarity = 0
    while r >= weights[rarity]:
        r -= weights[rarity]
        rarity += 1

    boss = pack["bosses"][layer["boss_id"]]
    ancestor = boss["sozluk_id"]
    base = None
    if rarity == 4:
        pieces = [i for i in pack["items"] if i["set_id"] == boss["set_id"]]
        if not pieces:
            rarity = 3
        else:
            base = pieces[rng.next_int(len(pieces))]
    if rarity == 3:
        epics = [i for i in pack["items"] if i["nadirlik"] == "destan" and i["set_id"] == ""
                 and i["iz_turu"] == "ata" and i["iz_sahibi"] == ancestor]
        if epics:
            base = epics[rng.next_int(len(epics))]

    slot = SLOT_KEYS[base["yuva"]] if base else rng.next_int(3)
    return {
        "id": item_id, "rarity": rarity, "slot": slot, "base": base, "ancestor": ancestor, "layer": layer,
        "affixes": roll_affixes(pack, slot, AFFIX_COUNT[rarity], rng), "rerolls": 0,
    }


def generate_common(pack, layer, rng):
    """ItemGenerator.GenerateCommon (F3-04, girişin öğretici seferi): nadirlik çekişi yok, Common, affix yok."""
    boss = pack["bosses"][layer["boss_id"]]
    item_id = rng.next_ulong()
    slot = rng.next_int(3)
    return {
        "id": item_id, "rarity": 0, "slot": slot, "base": None, "ancestor": boss["sozluk_id"], "layer": layer,
        "affixes": roll_affixes(pack, slot, AFFIX_COUNT[0], rng), "rerolls": 0,
    }


def describe(item):
    base = item["base"]
    return "|".join([
        f"{item['id']:016x}", RARITIES[item["rarity"]], SLOTS[item["slot"]], base["id"] if base else "-",
        (base["set_id"] or "-") if base else "-", item["ancestor"],
        ",".join(f"{a}={raw}" for a, raw in item["affixes"]),
    ])


def generate(pack, layer, rng):
    return describe(generate_item(pack, layer, rng))


# (kat sırası listede, dakika): kol 20261222, kuşak 0, iniş 0, sefer 1. İlk beşi bütün dalları kapsar:
# Ancestral set parçası (iki set), elle yazılmış Epic (iki kat), genel Epic; kalanlar sıradan dakikalar.
VECTOR = [(0, 2336), (1, 31), (0, 10), (2, 0), (1, 0), (0, 1), (1, 2), (2, 3), (0, 4), (2, 5)]


def main():
    pack = load(PACK)
    for layer_index, minute in VECTOR:
        layer = pack["layers"][layer_index]
        print(generate(pack, layer, minute_rng(20261222, 0, 0, 1, minute)))
    # Öğretici seferin garanti Common eşyası: kol 20261222, kuşak 1..3, intro = H(gen, INTRO), kat listede 0.
    for gen in (1, 2, 3):
        rng = XorShift(H(H(20261222, "GEN", gen), "INTRO"))
        print(describe(generate_common(pack, pack["layers"][0], rng)))


if __name__ == "__main__":
    main()
