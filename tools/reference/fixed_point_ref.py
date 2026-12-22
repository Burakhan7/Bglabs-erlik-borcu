"""ErlikBorcu.Core.Numerics.Fixed ve StatCalculator için bağımsız referans.

Python'un sınırsız tamsayılarıyla yazılmıştır; C#'taki 128 bit ara hesabı kullanmaz. Çıktısı
core/ErlikBorcu.Core.Tests/FixedVectorTests.cs ve StatCalculatorTests.cs'teki sabit değerlerdir; F1-11
aynı değerleri IL2CPP'de karşılaştırır.

Çalıştırma (deponun kökünden): python3 tools/reference/fixed_point_ref.py
"""

SCALE = 1_000_000
LONG_MIN, LONG_MAX = -(1 << 63), (1 << 63) - 1
M64 = (1 << 64) - 1
GAMMA = 0x9E3779B97F4A7C15


class Overflow(Exception):
    pass


def check(v):
    if v < LONG_MIN or v > LONG_MAX:
        raise Overflow(v)
    return v


def mul_div_round(a, b, d):
    """round(a*b/d), yarımda sıfırdan uzağa."""
    if d == 0:
        raise ZeroDivisionError
    n = a * b
    negative = (n < 0) != (d < 0)
    q, r = divmod(abs(n), abs(d))
    if 2 * r >= abs(d):
        q += 1
    return check(-q if negative else q)


def add(a, b): return check(a + b)
def sub(a, b): return check(a - b)
def mul(a, b): return mul_div_round(a, b, SCALE)
def div(a, b): return mul_div_round(a, SCALE, b)
def from_int(v): return check(v * SCALE)
def from_ratio(n, d): return mul_div_round(n, SCALE, d)
def round_to_long(raw): return mul_div_round(raw, 1, SCALE)


def stat(base, flats=(), percents=(), multipliers=()):
    value = base
    for f in sorted(flats):
        value = add(value, f)
    if percents:
        total = 0
        for p in sorted(percents):
            total = add(total, p)
        value = mul(value, add(SCALE, total))
    for m in sorted(multipliers):
        value = mul(value, m)
    return value


# --- xorshift128+ ve SplitMix64 (F1-01 ile aynı), zincir testi için ---

def mix(x):
    z = (x + GAMMA) & M64
    z = ((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9) & M64
    z = ((z ^ (z >> 27)) * 0x94D049BB133111EB) & M64
    return z ^ (z >> 31)


class XorShift:
    def __init__(self, seed):
        s0, s1 = mix(seed), mix((seed + GAMMA) & M64)
        if s0 == 0 and s1 == 0:
            s1 = GAMMA
        self.s = [s0, s1]

    def next(self):
        s1, s0 = self.s
        r = (s0 + s1) & M64
        self.s[0] = s0
        s1 ^= (s1 << 23) & M64
        self.s[1] = s1 ^ s0 ^ (s1 >> 18) ^ (s0 >> 5)
        return r


def to_signed(u):
    return u - (1 << 64) if u >= 1 << 63 else u


def chain(seed, steps):
    """Rastgele işlenenlerle toplama/çıkarma/çarpma/bölme; her sonuç bir özete karıştırılır."""
    rng = XorShift(seed)
    digest = 0
    span = 1 << 41  # işlenenler ±2^40 ham değer: çarpım ve bölüm taşmaz
    for _ in range(steps):
        a = (rng.next() % span) - (span >> 1)
        b = (rng.next() % span) - (span >> 1)
        op = rng.next() % 4
        if op == 0:
            r = add(a, b)
        elif op == 1:
            r = sub(a, b)
        elif op == 2:
            r = mul(a, b)
        else:
            if -1000 < b < 1000:
                b = 1000 if b >= 0 else -1000
            r = div(a, b)
        digest = mix(digest ^ (r & M64))
    return digest


OVERFLOW_MARK = 0x4F564552464C4F57  # "OVERFLOW"
DIVZERO_MARK = 0x4449565A45524F00  # "DIVZERO"


def chain_wide(seed, steps):
    """Tam 64 bit aralığında çarpma, bölme ve oran; taşma ve sıfıra bölme de özete girer."""
    rng = XorShift(seed)
    digest = 0
    for _ in range(steps):
        a = to_signed(rng.next()) >> (rng.next() % 64)
        b = to_signed(rng.next()) >> (rng.next() % 64)
        op = rng.next() % 3
        try:
            r = (mul, div, from_ratio)[op](a, b) & M64
        except Overflow:
            r = OVERFLOW_MARK
        except ZeroDivisionError:
            r = DIVZERO_MARK
        digest = mix(digest ^ r)
    return digest


def main():
    cases = [
        ("mul", 2_500_000, 1_500_000), ("mul", -2_500_000, 1_500_000),
        ("mul", 1, 500_000), ("mul", -1, 500_000), ("mul", 1, 499_999),
        ("mul", 123_456_789, 987_654_321), ("mul", -7_000_001, 3),
        ("div", 1_000_000, 3_000_000), ("div", 2_000_000, 3_000_000), ("div", -2_000_000, 3_000_000),
        ("div", 5, 10_000_000), ("div", -5, 10_000_000), ("div", 7, 2_000_000),
        ("div", 123_456_789_012, 777),
        ("ratio", 2, 3), ("ratio", -1, 8_000_000), ("ratio", 150, 1000), ("ratio", 1, 3),
        ("round", 2_500_000, 0), ("round", -2_500_000, 0), ("round", 2_499_999, 0), ("round", -1_500_001, 0),
    ]
    funcs = {"mul": mul, "div": div, "ratio": from_ratio, "round": lambda a, _: round_to_long(a)}
    for op, a, b in cases:
        print(f"{op:5} {a:>16} {b:>16} -> {funcs[op](a, b)}")

    print("chain(20261223, 10000) = 0x%016XUL" % chain(20261223, 10000))
    print("chain_wide(20261224, 10000) = 0x%016XUL" % chain_wide(20261224, 10000))

    one = SCALE
    print("stat ornekleri:")
    print(" A", stat(100 * one, [20 * one, 5 * one], [from_ratio(10, 100), from_ratio(15, 100)], [from_ratio(3, 2), from_ratio(11, 10)]))
    print(" B", stat(from_ratio(333, 10), [from_ratio(1, 3)], [from_ratio(-25, 100)], [from_ratio(7, 3), from_ratio(2, 3)]))
    print(" C", stat(7 * one, [], [], [from_ratio(1, 3), from_ratio(3, 1), from_ratio(1, 7)]))
    print(" D", stat(-(10 * one), [-(5 * one)], [from_ratio(1, 2)], [from_ratio(9, 10)]))


if __name__ == "__main__":
    main()
