using ErlikBorcu.Application.Sync;
using ErlikBorcu.Domain.Game;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace ErlikBorcu.Infrastructure.Persistence;

/// <summary>
/// Oyun durumu deposu. Oturum bir işlemdir ve hesap satırını <c>SELECT … FOR UPDATE</c> ile kilitler: aynı hesap için
/// eşzamanlı ikinci istek ilk işlem bitene kadar bekler, sonra güncel state_version'ı (ve yinelenen istekte ilk yanıtı)
/// görür. state_version ayrıca EF eşzamanlılık belirtecidir (kilit dışı bir yazım olursa ikinci savunma).
/// </summary>
public sealed class GameStore : IGameStore
{
    /// <summary>Yinelenen istek kayıtlarının saklanma süresi; daha eskiler hesabın sonraki eyleminde silinir.</summary>
    public static readonly TimeSpan RequestRetention = TimeSpan.FromDays(7);

    private readonly ErlikDbContext _db;

    public GameStore(ErlikDbContext db) => _db = db;

    public async Task<IGameSession?> OpenAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var account = await _db.Accounts.FromSqlInterpolated($"SELECT * FROM accounts WHERE id = {accountId} FOR UPDATE")
                .SingleOrDefaultAsync(cancellationToken);
            if (account == null)
            {
                await transaction.DisposeAsync();
                return null;
            }

            var generations = await _db.Generations.Where(g => g.AccountId == accountId).OrderBy(g => g.Number).ToListAsync(cancellationToken);
            var generation = generations.SingleOrDefault(g => g.EndedAt == null);
            var id = generation?.Id;
            // Sıralar sabit: yanıttaki liste sırası ve Domain'in gezdiği sıra her okumada aynı (kadro paket sırasıyla doğar).
            var records = new GameRecords
            {
                Generation = generation,
                PastGenerations = generations.Where(g => g.EndedAt != null).ToList(),
                Karalik = id == null ? null : await _db.Karalik.SingleOrDefaultAsync(k => k.GenerationId == id, cancellationToken),
                KaralikLog = await _db.KaralikLog.Where(e => e.AccountId == accountId).OrderBy(e => e.Sequence).ThenBy(e => e.Id).ToListAsync(cancellationToken),
                Stats = id == null ? null : await _db.GenerationStats.SingleOrDefaultAsync(s => s.GenerationId == id, cancellationToken),
                Heroes = id == null ? new List<Hero>() : await _db.Heroes.Where(h => h.GenerationId == id).OrderBy(h => h.CreatedAt).ThenBy(h => h.ContentId).ThenBy(h => h.Id).ToListAsync(cancellationToken),
                Items = id == null ? new List<InventoryItem>() : await _db.Items.Where(i => i.GenerationId == id).OrderBy(i => i.CreatedAt).ThenBy(i => i.InstanceId).ToListAsync(cancellationToken),
                StoryChoices = id == null ? new List<StoryChoice>() : await _db.StoryChoices.Where(c => c.GenerationId == id).OrderBy(c => c.ChosenAt).ThenBy(c => c.Id).ToListAsync(cancellationToken),
                Resources = await _db.AccountResources.SingleOrDefaultAsync(r => r.AccountId == accountId, cancellationToken),
                Queues = await _db.DailyBudgets.Where(b => b.AccountId == accountId).OrderBy(b => b.QueueIndex).ToListAsync(cancellationToken),
                Expeditions = await _db.OrdinaryExpeditions.Where(e => e.AccountId == accountId).OrderBy(e => e.QueueIndex).ToListAsync(cancellationToken),
                Deep = await _db.DeepExpeditions.SingleOrDefaultAsync(d => d.AccountId == accountId, cancellationToken),
                Floors = id == null ? new List<FloorProgress>() : await _db.FloorProgress.Where(f => f.GenerationId == id).OrderBy(f => f.DescentNumber).ThenBy(f => f.LayerId).ToListAsync(cancellationToken),
                // En son oturum: açık oturum (varsa) her zaman en sonuncudur, yeni oturum yalnızca açık oturum yokken açılır.
                BossSession = await _db.BossSessions.Where(b => b.AccountId == accountId).OrderByDescending(b => b.OpenedAt).ThenByDescending(b => b.Number)
                    .FirstOrDefaultAsync(cancellationToken),
                Lodge = await _db.LodgeStates.SingleOrDefaultAsync(l => l.AccountId == accountId, cancellationToken),
                Counters = await _db.DailyCounters.Where(c => c.AccountId == accountId).OrderByDescending(c => c.GameDay).FirstOrDefaultAsync(cancellationToken),
                Door = id == null ? new List<DoorHero>() : await _db.DoorHeroes.Where(d => d.AccountId == accountId && d.GenerationId == id).OrderBy(d => d.Number).ToListAsync(cancellationToken),
                // Mezarlık hesaba bağlıdır: bütün kuşakların taşları ve taşların kahramanlarının adı (kahraman satırı yalnızca okunur).
                LedgerPages = await _db.LedgerPages.Where(p => p.AccountId == accountId).OrderBy(p => p.Number).ToListAsync(cancellationToken),
                LedgerPaid = await _db.LedgerPaid.Where(r => r.AccountId == accountId).OrderBy(r => r.Number).ToListAsync(cancellationToken),
                Confrontations = await _db.Confrontations.Where(c => c.AccountId == accountId).OrderBy(c => c.OpenedAt).ThenBy(c => c.Id)
                    .ToListAsync(cancellationToken),
                Graveyard = await _db.Graveyard.Where(g => g.AccountId == accountId).OrderBy(g => g.BuriedAt).ThenBy(g => g.Id).ToListAsync(cancellationToken),
                GraveNames = await (from g in _db.Graveyard
                                    where g.AccountId == accountId
                                    join h in _db.Heroes on g.HeroId equals h.Id
                                    select new { h.Id, h.Name, h.Class }).AsNoTracking()
                    .Select(h => new GraveName(h.Id, h.Name, h.Class)).ToListAsync(cancellationToken),
            };
            return new Session(_db, transaction, new GameState(account, records));
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    private sealed class Session : IGameSession
    {
        private readonly ErlikDbContext _db;
        private readonly IDbContextTransaction _transaction;

        public Session(ErlikDbContext db, IDbContextTransaction transaction, GameState state)
        {
            _db = db;
            _transaction = transaction;
            State = state;
        }

        public GameState State { get; }

        public async Task<StoredAction?> FindActionAsync(Guid requestId, CancellationToken cancellationToken)
        {
            var row = await _db.ActionRequests.AsNoTracking()
                .SingleOrDefaultAsync(r => r.AccountId == State.Account.Id && r.RequestId == requestId, cancellationToken);
            return row == null ? null : new StoredAction(row.RequestId, row.Action, (ActionStatus)row.Status, row.Body, row.CreatedAt);
        }

        public async Task<long?> CommitAsync(StoredAction? action, CancellationToken cancellationToken)
        {
            foreach (var entity in State.Added)
            {
                _db.Add(entity);
            }

            foreach (var entity in State.Removed)
            {
                _db.Remove(entity);
            }

            if (action != null)
            {
                await AddActionAsync(action, cancellationToken);
            }

            try
            {
                await _db.SaveChangesAsync(cancellationToken);
                await _transaction.CommitAsync(cancellationToken);
                return null;
            }
            catch (DbUpdateConcurrencyException)
            {
                await _transaction.RollbackAsync(cancellationToken);
                _db.ChangeTracker.Clear();
                return await _db.Accounts.Where(a => a.Id == State.Account.Id).Select(a => a.StateVersion).SingleAsync(cancellationToken);
            }
        }

        public async Task RecordOnlyAsync(StoredAction action, CancellationToken cancellationToken)
        {
            // Oyun durumundaki bütün değişiklikler (süre işleme dahil) atılır; yalnızca yanıt yazılır.
            _db.ChangeTracker.Clear();
            await AddActionAsync(action, cancellationToken);
            await _db.SaveChangesAsync(cancellationToken);
            await _transaction.CommitAsync(cancellationToken);
        }

        public ValueTask DisposeAsync()
        {
            _db.ChangeTracker.Clear();
            return _transaction.DisposeAsync();
        }

        private async Task AddActionAsync(StoredAction action, CancellationToken cancellationToken)
        {
            var cutoff = action.CreatedAt - RequestRetention;
            await _db.ActionRequests.Where(r => r.AccountId == State.Account.Id && r.CreatedAt < cutoff).ExecuteDeleteAsync(cancellationToken);
            _db.ActionRequests.Add(new ActionRecord
            {
                AccountId = State.Account.Id,
                RequestId = action.RequestId,
                Action = action.Action,
                Status = (int)action.Status,
                Body = action.Body,
                CreatedAt = action.CreatedAt,
            });
        }
    }
}
