using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DogAI.Data.Migrations
{
    /// <summary>
    /// A kept clip has its sound beside it (M40 step 2): whether it was asked for with sound, the sound as the engine's WAV,
    /// the model's sound data for the last second (what a clip that goes on from this one needs) and, for a clip that
    /// went on from another itself, the second of frames and sound data it was given. The video stays the silent file the
    /// engine wrote. Every clip kept before is silent and has none of it.
    /// <para>
    /// The table is rebuilt, not altered, exactly as ClipsFaster, ClipsParts, ClipsModelKind and ClipsInPieces did it and
    /// for the same reason: a column added with ALTER TABLE lands behind the video, and SQLite walks a large value's whole
    /// chain of pages to reach any column behind it. The large values stay last, the still first among them (lists read
    /// it and nothing behind it), then the small sound data, the clip it went on from, the first frame, the sound, and
    /// the video last of all. The next column on Clips is added the same way.
    /// </para>
    /// </summary>
    public partial class ClipsSound : Migration
    {
        /// <summary>Every column of the table as it was, up to and including Loras, and the rest in two runs: the new columns go between and behind them.</summary>
        private const string Before =
            "\"Id\", \"OwnerKind\", \"OwnerId\", \"Prompt\", \"NegativePrompt\", \"Width\", \"Height\", \"Frames\", \"Fps\", \"Seed\", " +
            "\"Steps\", \"Sampler\", \"Guidance\", \"FlowShift\", \"Decoder\", \"Compression\", \"Faster\", \"Parts\", \"InPieces\", " +
            "\"Kind\", \"HighNoise\", \"HighNoiseSteps\", \"Loras\"";

        private const string Files = "\"Model\", \"Vae\", \"TextEncoder\", \"FastDecoder\", \"VideoBytes\", \"StartFrameBytes\"";

        private const string After = "\"CreatedAt\", \"Still\", \"StartFrame\", \"Video\"";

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
                "\"WithSound\" INTEGER NOT NULL DEFAULT 0, " +
                "\"Model\" TEXT NOT NULL, " +
                "\"Vae\" TEXT NOT NULL, " +
                "\"TextEncoder\" TEXT NOT NULL, " +
                "\"FastDecoder\" TEXT NOT NULL, " +
                "\"VideoBytes\" INTEGER NOT NULL, " +
                "\"StartFrameBytes\" INTEGER NOT NULL, " +
                "\"SoundBytes\" INTEGER NOT NULL DEFAULT 0, " +
                "\"LeadBytes\" INTEGER NOT NULL DEFAULT 0, " +
                "\"CreatedAt\" TEXT NOT NULL, " +
                "\"Still\" BLOB NULL, " +
                "\"SoundEnd\" BLOB NULL, " +
                "\"LeadSound\" BLOB NULL, " +
                "\"LeadClip\" BLOB NULL, " +
                "\"StartFrame\" BLOB NULL, " +
                "\"Sound\" BLOB NULL, " +
                "\"Video\" BLOB NOT NULL);");
            // Every clip there is is silent: the new columns keep their defaults.
            migrationBuilder.Sql(
                $"INSERT INTO \"Clips_new\" ({Before}, {Files}, {After}) SELECT {Before}, {Files}, {After} FROM \"Clips\";");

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
            // The columns go, dropped by SQLite itself, in place, which leaves the table as M41 made it (the large values
            // still last). EF's DropColumn would rebuild the table, and renaming the rebuilt table fails while the three
            // triggers on other tables name it. A clip with sound stays in its row and plays silently.
            foreach (var column in new[] { "Sound", "LeadClip", "LeadSound", "SoundEnd", "LeadBytes", "SoundBytes", "WithSound" })
                migrationBuilder.Sql($"ALTER TABLE \"Clips\" DROP COLUMN \"{column}\";");
        }
    }
}
