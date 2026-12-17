using DogAI.Core.Images;
using Microsoft.EntityFrameworkCore;

namespace DogAI.Data;

/// <summary>
/// Kept pictures' lettering (M34), in its own table: one row per picture, keyed by the picture's id, removed with the
/// picture by the trigger <c>Letterings_picture_ad</c>. A layer is written only beside a picture that is kept (the row is
/// refused for a picture that is gone or of another size), inside the database, so encrypted with it when the lock is on.
/// Every read is cleaned again (<see cref="Lettering.Read"/>).
/// </summary>
public sealed class SqliteLetteringStore(IDbContextFactory<DogDbContext> factory, DatabaseTidy? tidy = null) : ILetteringStore
{
    public event Action<long>? Changed;

    public async Task<Lettering?> GetAsync(long pictureId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var row = await db.Letterings.AsNoTracking().FirstOrDefaultAsync(l => l.PictureId == pictureId, ct);
        return row is null ? null : Lettering.Read(row.Width, row.Height, row.Pieces);
    }

    public async Task<IReadOnlySet<long>> LetteredAsync(IReadOnlyCollection<long> pictureIds, CancellationToken ct = default)
    {
        if (pictureIds.Count == 0) return new HashSet<long>();
        var ids = pictureIds.Distinct().ToList();
        await using var db = await factory.CreateDbContextAsync(ct);
        return (await db.Letterings.AsNoTracking().Where(l => ids.Contains(l.PictureId)).Select(l => l.PictureId).ToListAsync(ct)).ToHashSet();
    }

    public async Task SetAsync(long pictureId, Lettering layer, CancellationToken ct = default)
    {
        if (layer.Problem() is { } problem) throw new InvalidOperationException(problem);
        if (layer.Pieces.Count == 0)
        {
            await DeleteAsync(pictureId, ct);
            return;
        }
        var pieces = layer.PiecesJson();
        if (Lettering.Read(layer.Width, layer.Height, pieces) is null)
            throw new InvalidOperationException("The lettering couldn’t be saved as it is.");
        int written;
        await using (var db = await factory.CreateDbContextAsync(ct))
        {
            // One statement: the row is written only while the picture is there, at the layer's size, so a picture
            // removed meanwhile never leaves lettering behind.
            written = await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO "Letterings" ("PictureId", "Width", "Height", "ChangedAt", "Pieces")
                SELECT {pictureId}, {layer.Width}, {layer.Height}, {DateTime.UtcNow}, {pieces}
                WHERE EXISTS (SELECT 1 FROM "Pictures" WHERE "Id" = {pictureId} AND "ImageWidth" = {layer.Width} AND "ImageHeight" = {layer.Height})
                ON CONFLICT ("PictureId") DO UPDATE SET "Width" = excluded."Width", "Height" = excluded."Height",
                    "ChangedAt" = excluded."ChangedAt", "Pieces" = excluded."Pieces"
                """, ct);
            if (written == 0)
            {
                var exists = await db.Pictures.AsNoTracking().AnyAsync(p => p.Id == pictureId, ct);
                throw new InvalidOperationException(exists
                    ? "The lettering was made for a picture of another size."
                    : "That picture isn’t saved anymore, so its lettering can’t be saved.");
            }
        }
        // A changed layer's old words are removed data: they leave the files as a delete's would.
        tidy?.Deleted();
        Changed?.Invoke(pictureId);
    }

    public async Task DeleteAsync(long pictureId, CancellationToken ct = default)
    {
        int removed;
        await using (var db = await factory.CreateDbContextAsync(ct))
            removed = await db.Letterings.Where(l => l.PictureId == pictureId).ExecuteDeleteAsync(ct);
        if (removed > 0) Changed?.Invoke(pictureId);
    }
}
