using ErlikBorcu.Application.Sync;
using ErlikBorcu.Domain.Game;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace ErlikBorcu.Infrastructure.Persistence;

/// <summary>
/// Oyun durumu deposu. Oturum bir işlemdir ve hesap satırını <c>SELECT … FOR UPDATE</c> ile kilitler: aynı hesap için
/// eşzamanlı ikinci istek ilk işlem bitene kadar bekler, sonra güncel state_version'ı görür. state_version ayrıca EF
/// eşzamanlılık belirtecidir (kilit dışı bir yazım olursa ikinci savunma).
/// </summary>
public sealed class GameStore : IGameStore
{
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

            var generation = await _db.Generations.SingleOrDefaultAsync(g => g.AccountId == accountId && g.EndedAt == null, cancellationToken);
            var karalik = generation == null ? null : await _db.Karalik.SingleOrDefaultAsync(k => k.GenerationId == generation.Id, cancellationToken);
            var heroes = generation == null
                ? new List<Hero>()
                : await _db.Heroes.Where(h => h.GenerationId == generation.Id).ToListAsync(cancellationToken);
            var resources = await _db.AccountResources.SingleOrDefaultAsync(r => r.AccountId == accountId, cancellationToken);
            var queues = await _db.DailyBudgets.Where(b => b.AccountId == accountId).ToListAsync(cancellationToken);
            var expeditions = await _db.OrdinaryExpeditions.Where(e => e.AccountId == accountId).ToListAsync(cancellationToken);
            return new Session(_db, transaction, new GameState(account, generation, karalik, resources, queues, expeditions, heroes));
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

        public async Task<long?> CommitAsync(CancellationToken cancellationToken)
        {
            foreach (var entity in State.Added)
            {
                _db.Add(entity);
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

        public ValueTask DisposeAsync()
        {
            _db.ChangeTracker.Clear();
            return _transaction.DisposeAsync();
        }
    }
}
