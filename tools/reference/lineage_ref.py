"""ErlikBorcu.Core.Lineage (Karalık) ve ErlikBorcu.Core.Trust (Ysolde ve kahraman güveni) için bağımsız referans.

Kanon tablosu, "bir kez" kuralları ve kademe eşikleri core/ErlikBorcu.Core/Lineage/Blackening.cs ile aynıdır. Çıktı
core/ErlikBorcu.Core.Tests/LineageTests.cs'teki olay dizisi vektörüdür (üç kuşak Karalık, Ysolde, bir kahraman).

Karalık satırı: kuşak|olay|sonuç|önceki|sonraki|kademe. Ysolde satırı: olay|sonuç|güven|cevap|gömme.
Kahraman satırı: olay|güven|çarpan ham.

Çalıştırma (deponun kökünden): python3 tools/reference/lineage_ref.py > core/ErlikBorcu.Core.Tests/TestData/lineage-vector.txt
"""

DELTA = {"MeltFallenHero": 4, "BuryFallenHero": -3, "LieToHero": 2, "ExcessiveReroll": 1, "FullAncestorSet": 5,
         "Floor3Sacrifice": 10, "Floor3Refusal": -10, "Floor6Bargain": 15, "BlackMaidenStoryCompleted": -5,
         "WriteTheName": -2, "RememberTheName": -2}
LETTER = {"PayTheDebt": 30, "TellTheTruth": 10}
TIERS = [(25, "Er"), (60, "Erlik"), (85, "Master"), (100, "Abyss")]


def tier(v):
    return next(name for top, name in TIERS if v <= top)


class Blackening:
    def __init__(self):
        self.gen, self.value = 1, 20
        self.rerolled, self.decided, self.written, self.stories = set(), set(), {}, set()
        self.new_generation_sets()

    def new_generation_sets(self):
        self.worn, self.remembered, self.floor3, self.floor6 = set(), set(), False, False

    def next_generation(self, letter):
        self.gen += 1
        self.value = LETTER[letter]
        self.new_generation_sets()

    def apply(self, kind, subject=""):
        once = {"MeltFallenHero": self.decided, "BuryFallenHero": self.decided, "ExcessiveReroll": self.rerolled,
                "FullAncestorSet": self.worn, "BlackMaidenStoryCompleted": self.stories}
        if kind in once:
            if subject in once[kind]:
                return "AlreadyApplied"
            once[kind].add(subject)
        elif kind in ("Floor3Sacrifice", "Floor3Refusal"):
            if self.floor3:
                return "AlreadyApplied"
            self.floor3 = True
        elif kind == "Floor6Bargain":
            if self.floor6:
                return "AlreadyApplied"
            self.floor6 = True
        elif kind == "WriteTheName":
            if subject in self.written:
                return "AlreadyApplied"
            self.written[subject] = self.gen
        elif kind == "RememberTheName":
            if self.written.get(subject, self.gen) >= self.gen:
                return "NotAvailable"
            if subject in self.remembered:
                return "AlreadyApplied"
            self.remembered.add(subject)
        self.value = max(0, min(100, self.value + DELTA[kind]))
        return "Applied"


# (olay, konu) ya da ("NextGeneration", mektup)
BLACKENING = (
    [("LieToHero", "hero_0001"), ("LieToHero", "hero_0001"), ("ExcessiveReroll", "0000000000000005"), ("ExcessiveReroll", "0000000000000005"),
     ("FullAncestorSet", "set_0001"), ("FullAncestorSet", "set_0001"), ("MeltFallenHero", "hero_0002"),
     ("BuryFallenHero", "hero_0002"), ("Floor3Sacrifice", ""), ("Floor3Refusal", ""), ("Floor6Bargain", ""),
     ("MeltFallenHero", "hero_0003"), ("RememberTheName", "kat_0001"), ("WriteTheName", "kat_0001"),
     ("RememberTheName", "kat_0001"), ("WriteTheName", "kat_0001"), ("BlackMaidenStoryCompleted", "kat_0002"),
     ("Floor6Bargain", ""), ("FullAncestorSet", "set_0002"), ("FullAncestorSet", "set_0003")]
    + [("MeltFallenHero", f"hero_{n:04d}") for n in range(4, 9)]
    + [("LieToHero", "hero_0001")] * 8
    + [("NextGeneration", "TellTheTruth"), ("RememberTheName", "kat_0001"), ("RememberTheName", "kat_0001"),
       ("WriteTheName", "kat_0002"), ("RememberTheName", "kat_0002"), ("BuryFallenHero", "hero_0002"),
       ("FullAncestorSet", "set_0001"), ("ExcessiveReroll", "0000000000000005"), ("BuryFallenHero", "hero_0009"),
       ("Floor3Refusal", ""), ("BlackMaidenStoryCompleted", "kat_0002"), ("Floor3Sacrifice", ""),
       ("NextGeneration", "PayTheDebt"), ("RememberTheName", "kat_0002"), ("RememberTheName", "kat_0001")]
)

YSOLDE = (["HeroBuried", "Arrive", "AnswerQuestion", "AnswerQuestion", "AnswerQuestion", "HeroMelted", "HeroMelted",
           "HeroMelted", "ListenToYsoldeAtFloor7", "ListenToCrowAtFloor7"] + ["HeroBuried"] * 20)

HERO = ["RestScene"] * 6 + ["ToldLie", "ToldTruth", "BossVictory"] + ["ToldLie"] * 6
HERO_DELTA = {"RestScene": 1, "ToldTruth": 1, "ToldLie": -1, "BossVictory": 1}
TRUST = [1_000_000, 1_020_000, 1_040_000, 1_060_000, 1_080_000, 1_100_000]


def blackening_lines():
    b = Blackening()
    for kind, subject in BLACKENING:
        before = b.value
        if kind == "NextGeneration":
            b.next_generation(subject)
            yield f"{b.gen}|NextGeneration:{subject}|-|{before}|{b.value}|{tier(b.value)}"
            continue
        outcome = b.apply(kind, subject)
        label = f"{kind}:{subject}" if subject else kind
        yield f"{b.gen}|{label}|{outcome}|{before}|{b.value}|{tier(b.value)}"


def ysolde_lines():
    arrived, value, answers, floor7, burials = False, 0, 0, False, 0
    for event in YSOLDE:
        if event == "Arrive":
            arrived = True
            yield f"Arrive|-|{value}|{answers}|{burials}"
            continue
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
        yield f"{event}|{outcome}|{value}|{answers}|{burials}"


def hero_lines():
    value = 0
    for event in HERO:
        value = max(0, min(5, value + HERO_DELTA[event]))
        yield f"{event}|{value}|{TRUST[value]}"


def main():
    for line in list(blackening_lines()) + list(ysolde_lines()) + list(hero_lines()):
        print(line)


if __name__ == "__main__":
    main()
