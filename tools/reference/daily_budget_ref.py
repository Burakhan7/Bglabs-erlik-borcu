"""ErlikBorcu.Core.Expeditions.DailyBudget (günlük yol bütçesi, çevrimdışı sınır, Yol Tütsüsü) için bağımsız referans.

Zaman Unix UTC saniyedir; gün dönümü 04:00 TR = 01:00 UTC (Türkiye UTC+3 sabit). Bir günlük olay dizisini işler
ve her olaydan sonra kuyruğun durumunu yazar; seferin özeti expedition_ref.py ile hesaplanır. Çıktı
core/ErlikBorcu.Core.Tests/DailyBudgetTests.cs'teki vektördür.

Çalıştırma (deponun kökünden): python3 tools/reference/daily_budget_ref.py
"""

import calendar
import importlib.util
import pathlib

_spec = importlib.util.spec_from_file_location("expedition_ref", pathlib.Path(__file__).with_name("expedition_ref.py"))
e = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(e)

DAY_MINUTES = 1440
ROLLOVER_MINUTE = 60  # 01:00 UTC
OFFLINE_CAP = {False: 720, True: 1440}
INCENSE = 120


def utc(y, mo, d, h, mi):
    """Türkiye saati (UTC+3) → Unix UTC saniye."""
    return calendar.timegm((y, mo, d, h, mi, 0)) - 3 * 3600


def day_of_minute(minute):
    return (minute - ROLLOVER_MINUTE) // DAY_MINUTES


class Queue:
    def __init__(self, now_seconds, duration):
        self.tick = self.visit_at = now_seconds // 60
        self.day, self.used = day_of_minute(self.tick), 0
        self.duration, self.elapsed, self.running = duration, 0, False

    def used_on(self, day):
        return self.used if day == self.day else 0

    def add(self, day, amount):
        self.used = self.used_on(day) + amount
        self.day = day

    def advance(self, now_seconds, lamp):
        now = now_seconds // 60
        end = min(now, self.visit_at + OFFLINE_CAP[lamp])
        cursor = self.tick
        while cursor < end:
            day = day_of_minute(cursor)
            seg_end = min(end, (day + 1) * DAY_MINUTES + ROLLOVER_MINUTE)
            run = min(seg_end - cursor, DAY_MINUTES - self.used_on(day))
            run = min(run, self.duration - self.elapsed) if self.running else 0
            self.elapsed += run
            self.add(day, run)
            cursor = seg_end
        self.add(day_of_minute(now), 0)
        self.tick = max(now, self.tick)

    def visit(self, now_seconds, lamp):
        self.advance(now_seconds, lamp)
        self.visit_at = self.tick

    def start(self, now_seconds, lamp):
        self.visit(now_seconds, lamp)
        self.running = True

    def incense(self, now_seconds, lamp):
        self.visit(now_seconds, lamp)
        today = day_of_minute(self.tick)
        remaining = DAY_MINUTES - self.used_on(today)
        if not self.running or self.elapsed >= self.duration:
            return "Closed:NoRunningExpedition"
        if remaining <= 0:
            return "Closed:BudgetExhausted"
        minutes = min(INCENSE, remaining, self.duration - self.elapsed)
        self.elapsed += minutes
        self.add(today, minutes)
        return ("Completed" if minutes == INCENSE else "Partial") + f":{minutes}"


# Günde iki kez bakan oyuncu, Kandil yok. 2026-12-28 (TR saati). Sefer: Kat 1, 2000 dakika, güçlü takım (yenilmez).
EVENTS = [
    ("start", (2026, 12, 28, 8, 0)),
    ("visit", (2026, 12, 28, 22, 0)),     # 08:00 + 12 saat = 20:00'de durdu, 2 saat kayıp
    ("incense", (2026, 12, 28, 22, 0)),
    ("incense", (2026, 12, 28, 22, 0)),
    ("incense", (2026, 12, 28, 22, 0)),   # kayıp 2 saat + 4 saat daha öne çekildi
    ("incense", (2026, 12, 28, 22, 5)),
    ("advance", (2026, 12, 29, 3, 59)),   # bütçe 02:05'te doldu
    ("incense", (2026, 12, 29, 3, 59)),   # kapalı: bütçe dolu
    ("incense", (2026, 12, 29, 4, 0)),    # yeni gün: bütçe sıfırlandı
    ("advance", (2026, 12, 29, 9, 30)),
]
DURATION = 2000
TEAM = [("hero_0001", "Vanguard"), ("hero_0002", "Hunter"), ("hero_0003", "Wolf")]


def main():
    q = Queue(utc(2026, 12, 28, 8, 0), DURATION)
    for kind, when in EVENTS:
        t = utc(*when)
        result = "-"
        if kind == "start":
            q.start(t, False)
        elif kind == "visit":
            q.visit(t, False)
        elif kind == "advance":
            q.advance(t, False)
        else:
            result = q.incense(t, False)
        print(f"{kind}|{t}|day={day_of_minute(t // 60)}|used={q.used_on(day_of_minute(t // 60))}|elapsed={q.elapsed}|{result}")

    pack = e.g.load(e.g.PACK)
    members = [{"class": c, "items": [], "injured": False} for _, c in TEAM]
    print(e.run(pack, pack["layers"][0], members, q.elapsed, 0, 400, e.SCALE))


if __name__ == "__main__":
    main()
