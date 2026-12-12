using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DogAI.Data.Migrations
{
    /// <summary>
    /// A kept video records whether DOG.ai made it in pieces (M41 step 2): its row is then the first piece's (seed, first
    /// frame), so the whole video can be made again, where a clip joined by hand keeps its last part's. Off on every
    /// clip kept before.
    /// <para>
    /// The table is rebuilt, not altered, exactly as ClipsFaster, ClipsParts and ClipsModelKind did it and for the same
    /// reason: a column added with ALTER TABLE lands behind the video, and SQLite walks a large value's whole chain of
    /// pages to reach any column behind it. The three large values stay last, in their order: Still, StartFrame, Video.
    /// The next column on Clips is added the same way.
    /// </para>
    /// </summary>
    public partial class ClipsInPieces : Migration
    {
        /// <summary>Every column of the table as it was, up to and including Parts.</summary>
        private const string Before =
            "\"Id\", \"OwnerKind\", \"OwnerId\", \"Prompt\", \"NegativePrompt\", \"Width\", \"Height\", \"Frames\", \"Fps\", \"Seed\", " +
            "\"Steps\", \"Sampler\", \"Guidance\", \"FlowShift\", \"Decoder\", \"Compression\", \"Faster\", \"Parts\"";

        private const string After =
            "\"Kind\", \"HighNoise\", \"HighNoiseSteps\", \"Loras\", \"Model\", \"Vae\", \"TextEncoder\", \"FastDecoder\", \"VideoBytes\", \"StartFrameBytes\", \"CreatedAt\", " +
            "\"Still\", \"StartFrame\", \"Video\"";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The triggers on Messages, Characters and Personas name the table; they are put back at the end.
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS Clips_message_ad;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS Clips_character_ad;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS Clips_persona_ad;");

            migrationBuilder.Sql(
                "CREATE TABLE \"Clips_new\" (" +
                "\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_Clips\" PRIMARY KEY AUTOINCREMENT, " +
                "\"OwnerKind\" TEXT NOT NULL, " +
                "\"OwnerId\" INTEGER NOT NULL, " +
                "\"Prompt\" TEXT NOT NULL, " +
                "\"NegativePrompt\" TEXT NOT NULL, " +
                "\"Width\" INTEGER NOT NULL, " +
                "\"Height\" INTEGER NOT NULL, " +
                "\"Frames\" INTEGER NOT NULL, " +
                "\"Fps\" INTEGER NOT NULL, " +
                "\"Seed\" INTEGER NOT NULL, " +
                "\"Steps\" INTEGER NOT NULL, " +
                "\"Sampler\" TEXT NOT NULL, " +
                "\"Guidance\" REAL NOT NULL, " +
                "\"FlowShift\" REAL NOT NULL, " +
                "\"Decoder\" INTEGER NOT NULL, " +
                "\"Compression\" INTEGER NOT NULL, " +
                "\"Faster\" INTEGER NOT NULL DEFAULT 0, " +
                "\"Parts\" INTEGER NOT NULL DEFAULT 1, " +
                "\"InPieces\" INTEGER NOT NULL DEFAULT 0, " +
                "\"Kind\" TEXT NOT NULL DEFAULT 'Wan22Ti2v5B', " +
                "\"HighNoise\" TEXT NULL, " +
                "\"HighNoiseSteps\" INTEGER NOT NULL DEFAULT 0, " +
                "\"Loras\" TEXT NULL, " +
                "\"Model\" TEXT NOT NULL, " +
                "\"Vae\" TEXT NOT NULL, " +
                "\"TextEncoder\" TEXT NOT NULL, " +
                "\"FastDecoder\" TEXT NOT NULL, " +
                "\"VideoBytes\" INTEGER NOT NULL, " +
                "\"StartFrameBytes\" INTEGER NOT NULL, " +
                "\"CreatedAt\" TEXT NOT NULL, " +
                "\"Still\" BLOB NULL, " +
                "\"StartFrame\" BLOB NULL, " +
                "\"Video\" BLOB NOT NULL);");
            // No clip there is was made in pieces: a joined one was joined by hand.
            migrationBuilder.Sql(
                $"INSERT INTO \"Clips_new\" ({Before}, \"InPieces\", {After}) SELECT {Before}, 0, {After} FROM \"Clips\";");

            // The new table goes on counting ids where the old one stopped, so the id of a removed clip is never
            // given to another one.
            migrationBuilder.Sql("DELETE FROM sqlite_sequence WHERE name = 'Clips_new';");
            migrationBuilder.Sql("INSERT INTO sqlite_sequence (name, seq) SELECT 'Clips_new', seq FROM sqlite_sequence WHERE name = 'Clips';");

            migrationBuilder.Sql("DROP TABLE \"Clips\";");
            migrationBuilder.Sql("ALTER TABLE \"Clips_new\" RENAME TO \"Clips\";");
            migrationBuilder.Sql("CREATE INDEX \"IX_Clips_OwnerKind_OwnerId\" ON \"Clips\" (\"OwnerKind\", \"OwnerId\");");

            // The same three rules as the Clips migration: a deleted message, character or persona takes its clips along.
            migrationBuilder.Sql(
                "CREATE TRIGGER Clips_message_ad AFTER DELETE ON Messages BEGIN " +
                "DELETE FROM Clips WHERE OwnerKind = 'message' AND OwnerId = old.Id; END;");
            migrationBuilder.Sql(
                "CREATE TRIGGER Clips_character_ad AFTER DELETE ON Characters BEGIN " +
                "DELETE FROM Clips WHERE OwnerKind = 'character' AND OwnerId = old.Id; END;");
            migrationBuilder.Sql(
                "CREATE TRIGGER Clips_persona_ad AFTER DELETE ON Personas BEGIN " +
                "DELETE FROM Clips WHERE OwnerKind = 'persona' AND OwnerId = old.Id; END;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The column goes, dropped by SQLite itself, in place, which leaves the table as M37 made it (the large
            // values still last). EF's DropColumn would rebuild the table, and renaming the rebuilt table fails while
            // the three triggers on other tables name it. A video made in pieces stays in its row and plays; the build
            // that goes with this schema takes it for a clip joined by hand.
            migrationBuilder.Sql("ALTER TABLE \"Clips\" DROP COLUMN \"InPieces\";");
        }
    }
}
