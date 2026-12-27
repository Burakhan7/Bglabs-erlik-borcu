using System;

namespace ErlikBorcu.Core.Expeditions.DailyBudget
{
    /// <summary>
    /// Oyun günü. Gün dönümü sabittir: Türkiye saatiyle 04:00, yani UTC 01:00 (Türkiye 2016'dan beri yaz/kış saati
    /// uygulamaz, UTC+3 sabittir). Zaman her zaman dışarıdan, sunucu saatinden gelir: Unix zamanı, UTC saniye.
    /// Cihaz saati hiçbir hesapta kullanılmaz.
    ///
    /// <para>Gün numarasını UTC'den hesaplayan tek yer <see cref="FromUtcSeconds"/>'tır. Günlük bütçe, günlük
    /// sayaçlar (<see cref="DailyCounter"/>) ve seed ağacındaki gün_no (door_seed, bark_seed:
    /// <c>kol.Door(gün.SeedValue)</c>) bunu kullanır.</para>
    /// </summary>
    public readonly struct GameDay : IEquatable<GameDay>, IComparable<GameDay>
    {
        /// <summary>Gün dönümünün UTC'deki saniyesi: 01:00 UTC = 04:00 TR.</summary>
        public const long RolloverUtcOffsetSeconds = 60 * 60;

        public const long SecondsPerDay = 24 * 60 * 60;

        public const int MinutesPerDay = 24 * 60;

        public GameDay(long number)
        {
            Number = number;
        }

        /// <summary>Gün 0, 1970-01-01 04:00 TR'de başlar.</summary>
        public long Number { get; }

        /// <summary>Seed ağacındaki gün_no (door_seed, bark_seed) için.</summary>
        public ulong SeedValue => unchecked((ulong)Number);

        /// <summary>Günün başladığı an (04:00 TR), UTC saniye.</summary>
        public long StartUtcSeconds => checked(Number * SecondsPerDay + RolloverUtcOffsetSeconds);

        /// <summary>Bir sonraki gün dönümü, UTC saniye.</summary>
        public long EndUtcSeconds => checked(StartUtcSeconds + SecondsPerDay);

        public GameDay Next => new GameDay(checked(Number + 1));

        /// <summary>UTC saniyenin düştüğü oyun günü (04:00 TR'den 04:00 TR'ye).</summary>
        public static GameDay FromUtcSeconds(long utcSeconds) =>
            new GameDay(FloorDiv(checked(utcSeconds - RolloverUtcOffsetSeconds), SecondsPerDay));

        /// <summary>Mutlak UTC dakikanın (utc saniye / 60) düştüğü oyun günü.</summary>
        internal static GameDay FromUtcMinute(long utcMinute) =>
            new GameDay(FloorDiv(checked(utcMinute - RolloverUtcOffsetSeconds / 60), MinutesPerDay));

        /// <summary>Günün başladığı mutlak UTC dakika.</summary>
        internal long StartUtcMinute => StartUtcSeconds / 60;

        private static long FloorDiv(long a, long b)
        {
            var q = a / b;
            return (a % b != 0 && (a < 0) != (b < 0)) ? q - 1 : q;
        }

        public bool Equals(GameDay other) => Number == other.Number;

        public override bool Equals(object? obj) => obj is GameDay other && Equals(other);

        public override int GetHashCode() => Number.GetHashCode();

        public int CompareTo(GameDay other) => Number.CompareTo(other.Number);

        public override string ToString() => $"Gün {Number}";

        public static bool operator ==(GameDay a, GameDay b) => a.Equals(b);

        public static bool operator !=(GameDay a, GameDay b) => !a.Equals(b);

        public static bool operator <(GameDay a, GameDay b) => a.Number < b.Number;

        public static bool operator >(GameDay a, GameDay b) => a.Number > b.Number;

        public static bool operator <=(GameDay a, GameDay b) => a.Number <= b.Number;

        public static bool operator >=(GameDay a, GameDay b) => a.Number >= b.Number;
    }

    /// <summary>
    /// Günlük sıfırlanan sayaç: oyun gününe (04:00 TR) bağlıdır, gün değişince kendiliğinden sıfırdan başlar.
    /// Değişmezdir. Kuyruğun günlük yol bütçesi (dakika) bunu kullanır; reklam (günde 3), Kuyu Kandili'nin günlük
    /// tütsüsü ve kapıya gelen şablon kahraman sonraki görevlerde buna bağlanacak.
    /// </summary>
    public readonly struct DailyCounter : IEquatable<DailyCounter>
    {
        private DailyCounter(GameDay day, long used)
        {
            Day = day;
            Used = used;
        }

        /// <summary>Sayacın son yazıldığı gün.</summary>
        public GameDay Day { get; }

        /// <summary><see cref="Day"/> günündeki kullanım.</summary>
        public long Used { get; }

        public static DailyCounter Start(GameDay day) => new DailyCounter(day, 0);

        /// <summary><paramref name="day"/> günündeki kullanım; sayaç daha eski bir güne aitse 0.</summary>
        public long UsedOn(GameDay day)
        {
            CheckNotBefore(day);
            return day == Day ? Used : 0;
        }

        /// <summary><paramref name="limit"/>'ten kalan; en az 0.</summary>
        public long RemainingOn(GameDay day, long limit) => Math.Max(0, limit - UsedOn(day));

        /// <summary><paramref name="day"/> gününe <paramref name="amount"/> ekler; yeni gün ise önce sıfırlanır.</summary>
        public DailyCounter Add(GameDay day, long amount)
        {
            if (amount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(amount), "Kullanım negatif olamaz.");
            }

            return new DailyCounter(day, checked(UsedOn(day) + amount));
        }

        private void CheckNotBefore(GameDay day)
        {
            if (day < Day)
            {
                throw new ArgumentException($"{day}, sayacın günü {Day}'den önce: zaman geri gidemez.", nameof(day));
            }
        }

        public bool Equals(DailyCounter other) => Day == other.Day && Used == other.Used;

        public override bool Equals(object? obj) => obj is DailyCounter other && Equals(other);

        public override int GetHashCode() => Day.GetHashCode() * 31 + Used.GetHashCode();

        public override string ToString() => $"{Day}: {Used}";
    }
}
