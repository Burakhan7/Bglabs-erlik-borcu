"""ErlikBorcu.Core.Combat (sıra tabanlı boss savaşı) için bağımsız referans.

boss_seed = H(H(H(kol, GEN, 0), DESCENT, 0), BOSS, kat_no, oturum_no); savaşın bütün çekişleri bu yapraktan kurulan
tek XorShift akışından gelir. Kahraman statları expedition_ref.stat ile (F1-02 sırası, yaralı %20 zayıf) hesaplanır.
Kurallar, çekiş sırası ve olay satırları core/ErlikBorcu.Core/Combat/BattleRules.cs ile aynıdır.

Çıktı core/ErlikBorcu.Core.Tests/BossBattleTests.cs'teki 10 savaşlık vektördür; F1-11 aynılarını IL2CPP'de
karşılaştırır. Satır: sonuç|tur|boss canı|kahraman canları|girdi sayısı|olay sayısı|hash'in ilk 16 hanesi.

Çalıştırma (deponun kökünden): python3 tools/reference/boss_ref.py
"""

import hashlib
import importlib.util
import pathlib

_spec = importlib.util.spec_from_file_location("expedition_ref", pathlib.Path(__file__).with_name("expedition_ref.py"))
e = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(e)
g = e.g
S = e.SCALE
mdr = e.mdr

# BattleBalance (yer tutucu denge değerleri)
HP_PER_TOUGHNESS = 10
ARMOR = 20 * S
VAR_MIN, VAR_MAX = 90, 110
CRIT_PERMILLE = 100
CRIT = 1_500_000
DEFEND = 500_000
TRAP = 500_000
ATTACK = S
AIMED = 2 * S
HEAL = 3 * S
COOLDOWN = 3
TURN_LIMIT = 30
# Goldblack: hasar, dayanıklılık, hız, can; hamleler (ad, tür, ağırlık, güç)
BOSS = (16 * S, 15 * S, 7 * S, 450)
MOVES = [("golden_claw", "Strike", 50, 1_200_000), ("molten_wave", "Wave", 30, 600_000), ("ember_hunger", "Empower", 20, 150_000)]


def mul(a, b):
    return mdr(a, b, S)


def div(a, b):
    return mdr(a, S, b)


def pct(p):
    return mdr(p, S, 100)


def rnd(a):
    return mdr(a, 1, S)


class Battle:
    def __init__(self, pack, team, difficulty, seed):
        self.rng = g.XorShift(seed)
        self.heroes = []
        for hid, member in team:
            t = e.stat(pack, member, 1)
            hp = max(1, rnd(t * HP_PER_TOUGHNESS))
            self.heroes.append({"id": hid, "class": member["class"], "dmg": e.stat(pack, member, 0), "tough": t,
                                "speed": e.stat(pack, member, 2), "max": hp, "hp": hp, "def": False, "guard": False, "cd": 0})
        self.diff = difficulty
        self.boss_max = max(1, rnd(mul(BOSS[3] * S, difficulty)))
        self.boss_hp = self.boss_max
        self.stacks = 0
        self.trapped = False
        self.round = 0
        self.order = []
        self.index = 0
        self.outcome = "Ongoing"
        self.events = []

    # ---- yardımcılar ----
    def ev(self, kind, actor, target, detail="", amount=0, crit=False):
        self.events.append(f"{self.round}|{kind}|{actor}|{target}|{detail}|{amount}|{int(crit)}")

    def boss_damage(self):
        value = BOSS[0]
        if self.stacks:
            value = mul(value, S + self.stacks * MOVES[2][3])
        return mul(value, self.diff)

    def boss_tough(self):
        return mul(BOSS[1], self.diff)

    def standing(self):
        return sorted([i for i, h in enumerate(self.heroes) if h["hp"] > 0], key=lambda i: self.heroes[i]["id"].encode())

    def roll(self, damage, power, tough, defending, trapped):
        variance = VAR_MIN + self.rng.next_int(VAR_MAX - VAR_MIN + 1)
        crit = self.rng.next_int(1000) < CRIT_PERMILLE
        d = mul(damage, power)
        d = mul(d, pct(variance))
        if crit:
            d = mul(d, CRIT)
        d = div(mul(d, ARMOR), ARMOR + tough)
        if defending:
            d = mul(d, DEFEND)
        if trapped:
            d = mul(d, TRAP)
        return max(1, rnd(d)), crit

    def current(self):
        if self.round == 0 or self.outcome != "Ongoing" or self.order[self.index] == -1:
            return None
        return self.heroes[self.order[self.index]]

    # ---- akış ----
    def new_round(self):
        entries = [i for i, h in enumerate(self.heroes) if h["hp"] > 0] + [-1]

        def key(i):
            if i == -1:
                return (-BOSS[2], 1, b"")
            return (-self.heroes[i]["speed"], 0, self.heroes[i]["id"].encode())

        self.order = sorted(entries, key=key)
        self.round += 1
        self.index = 0
        self.ev("RoundStarted", "-", "-", "", self.round)

    def begin(self):
        self.new_round()
        self.advance(self.index)

    def advance(self, index):
        while self.outcome == "Ongoing":
            if index >= len(self.order):
                if self.round >= TURN_LIMIT:
                    self.ev("Ended", "-", "-", "defeat_turn_limit")
                    self.outcome = "Defeat"
                    return
                self.new_round()
                index = 0
            self.index = index
            slot = self.order[index]
            if slot == -1:
                self.boss_act()
                index += 1
                continue
            h = self.heroes[slot]
            if h["hp"] == 0:
                index += 1
                continue
            h["def"] = False
            h["guard"] = False
            h["cd"] = max(0, h["cd"] - 1)
            return

    def hit_boss(self, hero, power):
        amount, crit = self.roll(hero["dmg"], power, self.boss_tough(), False, False)
        hp = max(0, self.boss_hp - amount)
        self.ev("Hit", hero["id"], "boss", "", self.boss_hp - hp, crit)
        self.boss_hp = hp
        if hp == 0:
            self.ev("Ended", "-", "-", "victory")
            self.outcome = "Victory"

    def hit_hero(self, i, power, trapped):
        h = self.heroes[i]
        amount, crit = self.roll(self.boss_damage(), power, h["tough"], h["def"], trapped)
        hp = max(0, h["hp"] - amount)
        self.ev("Hit", "boss", h["id"], "", h["hp"] - hp, crit)
        if hp == 0:
            self.ev("Downed", "boss", h["id"])
        h["hp"] = hp

    def end_boss_attack(self):
        self.trapped = False
        if not self.standing():
            self.ev("Ended", "-", "-", "defeat_all_down")
            self.outcome = "Defeat"

    def boss_act(self):
        pick = self.rng.next_int(sum(m[2] for m in MOVES))
        move = MOVES[-1]
        for m in MOVES:
            if pick < m[2]:
                move = m
                break
            pick -= m[2]
        standing = self.standing()
        name, kind, _, power = move
        if kind == "Empower":
            self.stacks += 1
            self.ev("Action", "boss", "boss", name)
            self.ev("Empowered", "boss", "boss", name, self.stacks)
        elif kind == "Strike":
            guards = [i for i in standing if self.heroes[i]["guard"]]
            target = guards[0] if guards else standing[self.rng.next_int(len(standing))]
            self.ev("Action", "boss", self.heroes[target]["id"], name)
            self.hit_hero(target, power, self.trapped)
            self.end_boss_attack()
        else:
            self.ev("Action", "boss", "-", name)
            trapped = self.trapped
            for i in standing:
                self.hit_hero(i, power, trapped)
            self.end_boss_attack()

    def resolve(self, actor, action, target):
        h = next(x for x in self.heroes if x["id"] == actor)
        assert h is self.current()
        if action == "Attack":
            self.ev("Action", actor, "boss", "attack")
            self.hit_boss(h, ATTACK)
        elif action == "Defend":
            self.ev("Action", actor, "-", "defend")
            h["def"] = True
        else:
            assert h["cd"] == 0
            h["cd"] = COOLDOWN
            c = h["class"]
            if c == "Vanguard":
                self.ev("Action", actor, "-", "guard")
                h["def"] = True
                h["guard"] = True
            elif c == "Hunter":
                self.ev("Action", actor, "boss", "aimed_shot")
                self.hit_boss(h, AIMED)
            elif c == "Shaman":
                t = next(x for x in self.heroes if x["id"] == target)
                amount = min(t["max"] - t["hp"], rnd(mul(h["dmg"], HEAL)))
                self.ev("Action", actor, target, "heal")
                self.ev("Healed", actor, target, "heal", amount)
                t["hp"] += amount
            else:
                self.ev("Action", actor, "boss", "trap")
                self.trapped = True
        if self.outcome == "Ongoing":
            self.advance(self.index + 1)

    def summary(self):
        return f"{self.outcome}|{self.round}|{self.boss_hp}|{','.join(str(h['hp']) for h in self.heroes)}"

    def digest(self):
        text = "".join(x + "\n" for x in self.events) + self.summary()
        return hashlib.sha256(text.encode()).hexdigest()


def weakest(b, except_id):
    best = None
    for i in b.standing():
        h = b.heroes[i]
        if h["id"] == except_id or h["hp"] * 2 >= h["max"]:
            continue
        if best is None or h["hp"] * best["max"] < best["hp"] * h["max"]:
            best = h
    return best


def auto(b):
    h = b.current()
    if h["cd"] == 0:
        c = h["class"]
        if c == "Shaman":
            w = weakest(b, None)
            if w is not None:
                return (h["id"], "Skill", w["id"])
        elif c == "Vanguard":
            if weakest(b, h["id"]) is not None:
                return (h["id"], "Skill", "-")
        elif c == "Hunter":
            return (h["id"], "Skill", "boss")
        else:
            return (h["id"], "Skill", "-")
    return (h["id"], "Attack", "boss")


def attack_only(b):
    return (b.current()["id"], "Attack", "boss")


def boss_seed(kol, layer, session):
    return g.H(g.H(g.H(kol, "GEN", 0), "DESCENT", 0), "BOSS", layer, session)


def fight(pack, team, difficulty, layer, session, policy):
    b = Battle(pack, team, difficulty, boss_seed(e.KOL, layer, session))
    b.begin()
    log = []
    while b.outcome == "Ongoing":
        step = policy(b)
        log.append(step)
        b.resolve(*step)
    hps = ",".join(str(h["hp"]) for h in b.heroes)
    return f"{b.outcome}|{b.round}|{b.boss_hp}|{hps}|{len(log)}|{len(b.events)}|{b.digest()[:16]}"


# (oturum no, zorluk ham, politika, takım) — takım expedition_ref biçiminde; kat_no hep 1
BATTLES = [
    (0, S, "auto", [("hero_0001", "Vanguard", [], False), ("hero_0002", "Hunter", [], False),
                    ("hero_0003", "Shaman", [], False), ("hero_0004", "Wolf", [], False)]),
    (1, S, "auto", [("hero_0001", "Vanguard", [(0, 2336)], False), ("hero_0002", "Hunter", [(0, 10)], False),
                    ("hero_0003", "Shaman", [(2, 0)], False), ("hero_0004", "Wolf", [(1, 31)], False)]),
    (2, S, "attack", [("hero_0001", "Vanguard", [], False), ("hero_0002", "Hunter", [], False),
                      ("hero_0003", "Shaman", [], False), ("hero_0004", "Wolf", [], False)]),
    (3, S, "auto", [("hero_0001", "Vanguard", [], True), ("hero_0002", "Hunter", [], True),
                    ("hero_0003", "Shaman", [], True), ("hero_0004", "Wolf", [], True)]),
    (4, S, "auto", [("hero_0001", "Hunter", [], False)]),
    (5, S, "auto", [("hero_0003", "Shaman", [], False), ("hero_0001", "Vanguard", [], False)]),
    (6, 1_500_000, "auto", [("hero_0001", "Vanguard", [(0, 2336)], False), ("hero_0002", "Hunter", [(0, 10)], False),
                            ("hero_0003", "Shaman", [(2, 0)], False), ("hero_0004", "Wolf", [(1, 31)], False)]),
    (7, S, "attack", [("hero_0002", "Wolf", [], False), ("hero_0001", "Hunter", [], True)]),
    (8, S, "auto", [("hero_0001", "Vanguard", [], False), ("hero_0002", "Vanguard", [], False),
                    ("hero_0003", "Shaman", [], False)]),
    (9, S, "auto", [("hero_0004", "Wolf", [(1, 31)], False), ("hero_0003", "Hunter", [], False),
                    ("hero_0002", "Shaman", [], True)]),
]


def main():
    pack = g.load(g.PACK)
    for session, difficulty, policy, team in BATTLES:
        members = [(h, {"class": c, "items": [e.drop(pack, *d) for d in items], "injured": inj}) for h, c, items, inj in team]
        print(fight(pack, members, difficulty, 1, session, auto if policy == "auto" else attack_only))


if __name__ == "__main__":
    main()
