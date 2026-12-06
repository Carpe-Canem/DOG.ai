using DogAI.Core.Voice;
using Microsoft.EntityFrameworkCore;

namespace DogAI.Data;

/// <summary>
/// The owner's cloned voices (M30 step 4), in their own table. A clip reaches the disk only through
/// <see cref="AddAsync"/>, and only as a WAV that passes <see cref="ClonedVoices.Problem"/>: inside the database, so
/// encrypted with it when the lock is on, and never as a file of its own.
/// </summary>
public sealed class SqliteClonedVoiceStore(IDbContextFactory<DogDbContext> factory, DatabaseTidy? tidy = null, VoiceSpeeds? speeds = null) : IClonedVoiceStore
{
    public event Action? Changed;

    public async Task<IReadOnlyList<ClonedVoice>> ListAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        // The clip column is never read for a list.
        return await db.ClonedVoices.AsNoTracking().OrderBy(v => v.Id)
            .Select(v => new ClonedVoice { Id = v.Id, Name = v.Name, Seconds = v.Seconds, CreatedAt = v.CreatedAt })
            .ToListAsync(ct);
    }

    public async Task<byte[]?> ClipAsync(long id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.ClonedVoices.AsNoTracking().Where(v => v.Id == id).Select(v => v.Clip).FirstOrDefaultAsync(ct);
    }

    public async Task<ClonedVoice> AddAsync(string name, byte[] clip, CancellationToken ct = default)
    {
        if (ClonedVoices.NameProblem(name) is { } bad) throw new InvalidOperationException(bad);
        if (ClonedVoices.Problem(clip) is { } problem) throw new InvalidOperationException(problem);
        var row = new ClonedVoice
        {
            Name = ClonedVoices.CleanName(name)!,
            Seconds = Math.Round(ClonedVoices.SecondsOf(clip), 2),
            CreatedAt = DateTime.UtcNow,
            Clip = clip,
        };
        await using (var db = await factory.CreateDbContextAsync(ct))
        {
            db.ClonedVoices.Add(row);
            await db.SaveChangesAsync(ct);
        }
        Changed?.Invoke();
        return new ClonedVoice { Id = row.Id, Name = row.Name, Seconds = row.Seconds, CreatedAt = row.CreatedAt };
    }

    public async Task RenameAsync(long id, string name, CancellationToken ct = default)
    {
        if (ClonedVoices.NameProblem(name) is { } bad) throw new InvalidOperationException(bad);
        var clean = ClonedVoices.CleanName(name)!;
        await using (var db = await factory.CreateDbContextAsync(ct))
        {
            var changed = await db.ClonedVoices.Where(v => v.Id == id).ExecuteUpdateAsync(set => set.SetProperty(v => v.Name, clean), ct);
            if (changed == 0) throw new InvalidOperationException("That voice isn’t in DOG.ai anymore.");
        }
        // SQLite writes the whole row again, the clip with it: the old name leaves the files as a delete's would.
        tidy?.Deleted();
        Changed?.Invoke();
    }

    public async Task DeleteAsync(long id, CancellationToken ct = default)
    {
        await using (var db = await factory.CreateDbContextAsync(ct))
            await db.ClonedVoices.Where(v => v.Id == id).ExecuteDeleteAsync(ct);
        // Its own speed goes with it (M36). Ids are never used again, so a stale entry could reach no other voice: a
        // failed write leaves the voice deleted and the entry behind, never a delete that throws after the row is gone.
        // Not cancelled once the row is gone (step 4, after the review): a cancel here skipped Changed, and the voice
        // box kept the deleted voice's clip.
        if (speeds is not null)
            try { await speeds.RemoveAsync(VoiceId.Cloned(id), CancellationToken.None); }
            catch (Exception e) when (e is not OutOfMemoryException) { }
        Changed?.Invoke();
    }
}
