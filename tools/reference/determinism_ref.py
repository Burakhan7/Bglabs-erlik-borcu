"""ErlikBorcu.Core.Determinism (F1-11 determinizm seti) için bağımsız referans: 150 senaryoluk alt küme.

Senaryolar: sıradan sefer 0-49, derin sefer 250-274, boss savaşı 400-424, Karalık/güven olay dizisi 950-999.
Parametreler DeterminismSuite.cs'teki aynı indeks aritmetiğinden gelir; simülasyonlar mevcut referanslardır
(expedition_ref, deep_ref, boss_ref, lineage_ref). Kayıt biçimi: "NNNN|Tür|yük". Alt küme hash'i = kayıtların her birinin
sonuna "\\n" eklenip birleştirilmesinin SHA-256'sı; DeterminismSuiteTests.PythonSubsetHash ile aynıdır.

Çalıştırma (deponun kökünden): python3 tools/reference/determinism_ref.py [--records]
"""

import hashlib
import importlib.util
import pathlib
import sys


def _load(name):
    spec = importlib.util.spec_from_file_location(name, pathlib.Path(__file__).with_name(name + ".py"))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


e = _load("expedition_ref")
d = _load("deep_ref")
b = _load("boss_ref")
lin = _load("lineage_ref")
g = e.g
S = e.SCALE

CLASSES = ["Vanguard", "Hunter", "Shaman", "Wolf"]
BLACKENING_EVENTS = ["MeltFallenHero", "BuryFallenHero", "LieToHero", "ExcessiveReroll", "FullAncestorSet",
                     "Floor3Sacrifice", "Floor3Refusal", "Floor6Bargain", "BlackMaidenStoryCompleted", "WriteTheName",
                     "RememberTheName"]
OUTCOMES = {"Applied": 0, "AlreadyApplied": 1, "NotAvailable": 2, "NotArrived": 2}
YSOLDE_EVENTS = ["ListenToYsoldeAtFloor7", "ListenToCrowAtFloor7", "AnswerQuestion", "HeroBuried", "HeroMelted"]
HERO_EVENTS = ["RestScene", "ToldTruth", "ToldLie", "BossVictory"]
SUBSET = [(0, 50), (250, 275), (400, 425), (950, 1000)]


def team(gear, j):
    """DeterminismSuite.Team: 1-4 kişi; her eşya en çok bir kahramanda."""
    blade, mail, ring = gear
    members = []
    for h in range(1, 1 + j % 4 + 1):
        items = []
        if h == 1 and j % 3 != 2:
            items.append(blade)
        if h == 2 and j % 3 != 1:
            items.append(mail)
        if h == 3 and j % 2 == 0:
            items.append(ring)
        members.append((f"hero_{h:04d}", {"class": CLASSES[(h + j) % 4], "items": items, "injured": (j + h) % 5 == 0,
                                          "trust": j * h % 6}))
    return members


def multiplier(j):
    return 1_500_000 if j % 5 == 0 else S


def ordinary(pack, gear, i):
    members = [m for _, m in team(gear, i)]
    return e.run(pack, pack["layers"][i % 3], members, 1 + i * 37 % 120, i * 997 % 10001, 100000 + i, multiplier(i))


def deep(pack, gear, j):
    t = team(gear, j)
    return d.run(pack, pack["layers"][j % 3], [m for _, m in t], [h for h, _ in t], j * 613 % 10001, 200000 + j, multiplier(j))


def boss(pack, gear, j):
    difficulty = 1_200_000 if j % 7 == 0 else S
    policy = b.attack_only if j % 5 == 4 else b.auto
    return b.fight(pack, team(gear, j), difficulty, 1, 300000 + j, policy)


def subject_of(kind, n):
    if kind in ("MeltFallenHero", "BuryFallenHero", "LieToHero"):
        return f"hero_{n:04d}"
    if kind == "ExcessiveReroll":
        return f"{n:016x}"  # eşyanın kendisi (ItemInstanceId), taban tipi değil
    if kind == "FullAncestorSet":
        return f"set_{n:04d}"
    if kind in ("BlackMaidenStoryCompleted", "WriteTheName", "RememberTheName"):
        return f"kat_{n:04d}"
    return ""


def blackening(j):
    rng = g.XorShift(g.H(e.KOL, "GEN", 900000 + j))
    bl = lin.Blackening()
    steps = []
    for _ in range(40):
        r = rng.next_int(24)
        subject = rng.next_int(3) + 1
        if r >= 22:
            bl.next_generation("PayTheDebt" if r == 22 else "TellTheTruth")
            steps.append(f"G{r - 22}:{bl.value}")
            continue
        kind = BLACKENING_EVENTS[r % 11]
        outcome = bl.apply(kind, subject_of(kind, subject))
        steps.append(f"{r % 11}:{OUTCOMES[outcome]}:{bl.value}")

    arrived, value, answers, floor7, burials = False, 0, 0, False, 0
    ys = []
    for _ in range(25):
        r = rng.next_int(6)
        if r == 5:
            if not arrived:
                arrived, value, answers, floor7, burials = True, 0, 0, False, 0
            ys.append(f"A:{value}")
            continue
        event = YSOLDE_EVENTS[r]
        if not arrived:
            outcome = "NotArrived"
        elif event in ("ListenToYsoldeAtFloor7", "ListenToCrowAtFloor7"):
            outcome = "AlreadyApplied" if floor7 else "Applied"
            if not floor7:
                floor7 = True
                value = min(5, value + (2 if event == "ListenToYsoldeAtFloor7" else 0))
        elif event == "AnswerQuestion":
            outcome = "AlreadyApplied" if answers >= 2 else "Applied"
            if answers < 2:
                answers += 1
                value = min(5, value + 1)
        elif event == "HeroBuried":
            outcome = "Applied"
            burials += 1
            if burials % 5 == 0:
                value = min(5, value + 1)
        else:
            outcome = "Applied"
            value = max(0, value - 1)
        ys.append(f"{r}:{OUTCOMES[outcome]}:{value}")

    trust = 0
    hs = []
    for _ in range(10):
        trust = max(0, min(5, trust + lin.HERO_DELTA[HERO_EVENTS[rng.next_int(4)]]))
        hs.append(str(trust))

    return f"B={','.join(steps)};Y={','.join(ys)};H={','.join(hs)};T={lin.tier(bl.value)}"


def records():
    pack = g.load(g.PACK)
    gear = (e.drop(pack, 0, 10), e.drop(pack, 0, 2336), e.drop(pack, 1, 31))
    for start, end in SUBSET:
        for i in range(start, end):
            if i < 250:
                kind, payload = "Ordinary", ordinary(pack, gear, i)
            elif i < 400:
                kind, payload = "Deep", deep(pack, gear, i - 250)
            elif i < 600:
                kind, payload = "Boss", boss(pack, gear, i - 400)
            else:
                kind, payload = "Blackening", blackening(i - 950)
            yield f"{i:04d}|{kind}|{payload}"


def main():
    lines = list(records())
    if "--records" in sys.argv:
        for line in lines:
            print(line)
    print(f"{len(lines)} senaryo, alt küme hash {hashlib.sha256(''.join(x + chr(10) for x in lines).encode()).hexdigest()}")


if __name__ == "__main__":
    main()
