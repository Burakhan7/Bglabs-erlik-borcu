using System;

namespace ErlikBorcu.Core.Lodge
{
    /// <summary>
    /// Kapasite (kanon): Tamu'ya aynı anda inen sefer sayısı ve bir seferin takım büyüklüğü. Sıradan kuyruklar Borç
    /// Defteri ilerlemesiyle açılır; tek derin sefer yuvası kuyruk sayısına girmez ve sıradan seferle aynı anda yürür.
    /// Kahraman yuvası (Konak Odası) kapasite değildir.
    /// </summary>
    public static class ExpeditionCapacity
    {
        /// <summary>Yer tutucu: bir seferdeki en fazla kahraman (kanonda sayı yok; dört sınıf). Sıradan ve derin sefer aynı.</summary>
        public const int MaxTeamSize = 4;

        /// <summary>Derin sefer yuvası sayısı (kanon: tek yuva).</summary>
        public const int DeepSlots = 1;

        /// <summary>
        /// Temel sayı (kadronun alt sınırı, kanon): bütün açık sefer yuvalarını, yani sıradan kuyrukları ve derin sefer
        /// yuvasını, aynı anda tam takımla dolduracak kadar kahraman:
        /// <c>(açık sıradan kuyruk + derin yuva) × takım sınırı</c>. Konak yuvalarından hesaplanmaz.
        /// </summary>
        public static int BaseRoster(int openOrdinaryQueues)
        {
            if (openOrdinaryQueues < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(openOrdinaryQueues), "En az bir sıradan kuyruk açıktır.");
            }

            return checked((openOrdinaryQueues + DeepSlots) * MaxTeamSize);
        }

        /// <summary>
        /// Kadro alt sınırı (kanon): kadro temel sayının altındaysa bu Ata Yurdu dönüşünde kapıya bir şablon kahraman
        /// gelir. Kapıda bekleyen alt sınır kahramanları da sayılır, yani kapıda açık kadar kahraman birikir, fazlası
        /// birikmez. Kadro yaralılarla sayılır; ölen, gömülen ve eritilen sayılmaz.
        /// </summary>
        public static bool FloorHeroDue(int roster, int waitingFloorHeroes, int openOrdinaryQueues)
        {
            if (roster < 0 || waitingFloorHeroes < 0)
            {
                throw new ArgumentOutOfRangeException(roster < 0 ? nameof(roster) : nameof(waitingFloorHeroes));
            }

            return checked(roster + waitingFloorHeroes) < BaseRoster(openOrdinaryQueues);
        }
    }

    /// <summary>
    /// Konak: kahramanların kaldığı yer. Konak Odası konağa 2 kahraman yuvası ekler, en fazla 4 oda (kanon). Eşzamanlı sefer
    /// sayısını ve takım büyüklüğünü artırmaz.
    /// </summary>
    public static class LodgeCapacity
    {
        /// <summary>
        /// Yer tutucu: odasız konağın yuvası, temel sayı (bugün 8) + 2. Kapıya gelen günlük kahramana da yer kalır.
        /// Temel sayı büyürse (ikinci kuyruk) konak da büyür: alt sınır kahramanı her zaman konağa sığar.
        /// </summary>
        public const int SpareSlots = 2;

        /// <summary>Kanon: bir Konak Odası 2 yuva ekler.</summary>
        public const int SlotsPerRoom = 2;

        /// <summary>Kanon: en fazla 4 oda.</summary>
        public const int MaxRooms = 4;

        /// <summary>Konaktaki kahraman yuvası: temel sayı + yedek + odalar.</summary>
        public static int Slots(int openOrdinaryQueues, int rooms)
        {
            if (rooms < 0 || rooms > MaxRooms)
            {
                throw new ArgumentOutOfRangeException(nameof(rooms));
            }

            return checked(ExpeditionCapacity.BaseRoster(openOrdinaryQueues) + SpareSlots + rooms * SlotsPerRoom);
        }
    }
}
