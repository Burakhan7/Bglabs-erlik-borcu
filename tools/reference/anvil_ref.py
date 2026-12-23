"""ErlikBorcu.Core.Anvil.BlackAnvil (eritme ve reroll) için bağımsız referans.

Eşyaları item_generation_ref.py ile üretir (aynı test paketi). Reroll RNG'si seed ağacının yaprağından gelir:
reroll_seed = H(kol_seed, REROLL, item_id, reroll_sayısı). Çıktı core/ErlikBorcu.Core.Tests/BlackAnvilTests.cs'teki
reroll vektörüdür; F1-11 aynılarını IL2CPP'de karşılaştırır.

Çalıştırma (deponun kökünden): python3 tools/reference/anvil_ref.py
"""

import importlib.util
import pathlib

_spec = importlib.util.spec_from_file_location("item_generation_ref", pathlib.Path(__file__).with_name("item_generation_ref.py"))
g = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(g)

KOL = 20261222
EXCESSIVE = 20

# AnvilBalance (yer tutucu denge değerleri)
MELT = [
    [2, 5, 12, 30, 75], [2, 6, 14, 36, 90], [3, 7, 17, 42, 105], [3, 8, 19, 48, 120], [4, 9, 22, 54, 135],
    [4, 10, 24, 60, 150], [4, 11, 26, 66, 165], [5, 12, 29, 72, 180], [5, 13, 31, 78, 195],
]
REROLL_COST = [0, 4, 10, 25, 50]


def reroll_rng(item):
    return g.XorShift(g.H(KOL, "REROLL", item["id"], item["rerolls"]))


def pool_size(pack, slot, excluded):
    slot_key = [k for k, v in g.SLOT_KEYS.items() if v == slot][0]
    return sum(1 for a in pack["affixes"] if int(a["nadirlik_agirligi"]) > 0
               and slot_key in a["izin_verilen_yuvalar"].split("|") and a["id"] not in excluded)


def reroll(pack, item, locked=()):
    """Yeni eşya ve olaylar. Kilitli affix yerinde kalır; kalan yerler sırayla yeni çekişlerle dolar."""
    draw = min(g.AFFIX_COUNT[item["rarity"]] - len(locked), pool_size(pack, item["slot"], locked))
    if draw <= 0:
        raise ValueError("yeniden dövülecek affix yok")
    drawn = g.roll_affixes(pack, item["slot"], draw, reroll_rng(item), locked)
    affixes = []
    for affix in item["affixes"]:
        if affix[0] in locked:
            affixes.append(affix)
        elif drawn:
            affixes.append(drawn.pop(0))
    affixes.extend(drawn)
    new = dict(item, affixes=affixes, rerolls=item["rerolls"] + 1)
    events = ["ExcessiveReroll"] if new["rerolls"] == EXCESSIVE + 1 else []
    return new, events


def melt(item):
    return MELT[int(item["layer"]["sira"]) - 1][item["rarity"]]


def line(item, cost, events):
    return f"{item['rerolls']}|{g.describe(item)}|cost={cost}|{','.join(events) or '-'}"


# (kat, dakika) item_generation_ref.VECTOR'dan: Ancestral parça, elle yazılmış Epic, Wrought, genel Epic.
ITEMS = [(0, 2336), (0, 10), (0, 1), (1, 0)]


def main():
    pack = g.load(g.PACK)
    for layer_index, minute in ITEMS:
        item = g.generate_item(pack, pack["layers"][layer_index], g.minute_rng(KOL, 0, 0, 1, minute))
        print(f"melt={melt(item)}|{g.describe(item)}")
        for _ in range(3):
            cost = REROLL_COST[item["rarity"]]
            item, events = reroll(pack, item)
            print(line(item, cost, events))

    # Kilit: elle yazılmış Epic'in ikinci affix'i kilitli; bir reroll.
    item = g.generate_item(pack, pack["layers"][0], g.minute_rng(KOL, 0, 0, 1, 10))
    locked = (item["affixes"][1][0],)
    item, events = reroll(pack, item, locked)
    print(f"lock={locked[0]}|" + line(item, REROLL_COST[item["rarity"]], events))

    # 25 reroll: olay yalnızca 21.'de.
    item = g.generate_item(pack, pack["layers"][1], g.minute_rng(KOL, 0, 0, 1, 31))
    fired = []
    for _ in range(25):
        item, events = reroll(pack, item)
        if events:
            fired.append(item["rerolls"])
    print(f"events_at={fired}|" + line(item, REROLL_COST[item["rarity"]], []))


if __name__ == "__main__":
    main()
