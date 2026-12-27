"""ErlikBorcu.Core.Expeditions.Deep (derin sefer) için bağımsız referans.

Simülasyon expedition_ref.run'dır; yalnızca dakika yaprağı H(deep_seed, MINUTE, dakika_no), süre 120 dakika, loot şansı
ve kor 3 kat. Ölüm zarı sefer başına bir kez: XorShift(H(deep_seed, DEATH, 0)).next_int(1000) < 60. Ölüm varsa kurban
XorShift(H(deep_seed, VICTIM, 0)).next_int(n) ile, kahraman kimliğine göre (ordinal) sıralı takımdan seçilir.
deep_seed = H(H(H(kol, GEN, 0), DESCENT, 0), DEEP, derin_sefer_id).

Çıktı core/ErlikBorcu.Core.Tests/DeepExpeditionTests.cs'teki 10 derin seferlik vektördür; F1-11 aynılarını IL2CPP'de
karşılaştırır. Satır: sıradan sefer satırı | öldü | kurban (yoksa -).

Çalıştırma (deponun kökünden): python3 tools/reference/deep_ref.py
"""

import importlib.util
import pathlib

_spec = importlib.util.spec_from_file_location("expedition_ref", pathlib.Path(__file__).with_name("expedition_ref.py"))
e = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(e)
g = e.g

# DeepRules (kanon)
DURATION = 120
DEATH_PERMILLE = 60
LOOT_MULTIPLIER = 3


def deep_seed(kol, deep_id):
    return g.H(g.H(g.H(kol, "GEN", 0), "DESCENT", 0), "DEEP", deep_id)


def run(pack, layer, team, ids, start_depth, deep_id, multiplier):
    deep = deep_seed(e.KOL, deep_id)
    line = e.run(pack, layer, team, DURATION, start_depth, None, multiplier,
                 minute_rng=lambda m: g.XorShift(g.H(deep, "MINUTE", m)), loot_factor=LOOT_MULTIPLIER)
    dies = g.XorShift(g.H(deep, "DEATH", 0)).next_int(1000) < DEATH_PERMILLE
    victim = "-"
    if dies:
        ordered = sorted(ids, key=lambda h: h.encode())
        victim = ordered[g.XorShift(g.H(deep, "VICTIM", 0)).next_int(len(ordered))]
    return f"{line}|{int(dies)}|{victim}"


# (kat, başlangıç derinliği onbinde bir, derin sefer no, kor çarpanı ham, takım) — takım expedition_ref biçiminde
DEEP = [
    (0, 0, 300, e.SCALE, [("hero_0001", "Shaman", [], False)]),
    (0, 0, 301, e.SCALE, [("hero_0001", "Vanguard", [(0, 2336)], False), ("hero_0002", "Hunter", [(0, 10)], False)]),
    (1, 2000, 302, e.SCALE, [("hero_0001", "Vanguard", [(0, 2336)], False), ("hero_0002", "Hunter", [(0, 10)], True),
                             ("hero_0003", "Wolf", [(1, 31)], False)]),
    (2, 0, 303, e.SCALE, [("hero_0001", "Hunter", [], False)]),
    (1, 0, 304, e.SCALE, [("hero_0001", "Vanguard", [(0, 2336)], False), ("hero_0002", "Hunter", [(0, 10)], False),
                          ("hero_0003", "Wolf", [(1, 31)], False), ("hero_0004", "Shaman", [(2, 0)], False)]),
    (0, 9000, 305, e.SCALE, [("hero_0001", "Wolf", [(1, 31)], True)]),
    (0, 0, 306, 1_500_000, [("hero_0001", "Vanguard", [], False), ("hero_0002", "Hunter", [], False)]),
    (0, 0, 371, e.SCALE, [("hero_0001", "Shaman", [], False)]),
    (0, 0, 383, e.SCALE, [("hero_0003", "Wolf", [], False), ("hero_0001", "Vanguard", [], False),
                          ("hero_0002", "Hunter", [], False)]),
    (2, 0, 386, e.SCALE, [("hero_0001", "Vanguard", [], False), ("hero_0002", "Hunter", [], False),
                          ("hero_0003", "Shaman", [], False), ("hero_0004", "Wolf", [], True)]),
]


def main():
    pack = g.load(g.PACK)
    for layer_index, start, deep_id, multiplier, team in DEEP:
        members = [{"class": c, "items": [e.drop(pack, *d) for d in items], "injured": inj} for _, c, items, inj in team]
        print(run(pack, pack["layers"][layer_index], members, [h for h, *_ in team], start, deep_id, multiplier))


if __name__ == "__main__":
    main()
