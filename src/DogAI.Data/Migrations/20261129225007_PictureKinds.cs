using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DogAI.Data.Migrations
{
    /// <summary>
    /// Kept pictures say which kind of picture model drew them (M33 step 2): the kind, the text encoder (a kind such
    /// as Qwen-Image reads the prompt with a separate file) and the flow shift sent, so such a picture draws again byte
    /// for byte. Every row from before is an SDXL picture with neither.
    /// <para>
    /// The table is rebuilt as <c>PicturePreviews</c> did, with the image still the last column and the preview the
    /// one before it: a column added with ALTER TABLE would land behind the image, and every list would read every
    /// picture again (see that migration).
    /// </para>
    /// </summary>
    public partial class PictureKinds : Migration
    {
        private const string Columns =
            "\"Id\", \"OwnerKind\", \"OwnerId\", \"ImageWidth\", \"ImageHeight\", \"ImageBytes\", \"Checkpoint\", \"Vae\", \"Prediction\", " +
            "\"Prompt\", \"NegativePrompt\", \"Width\", \"Height\", \"Seed\", \"Steps\", \"Sampler\", \"Scheduler\", \"Guidance\", \"ClipSkip\", " +
            "\"Loras\", \"Hires\", \"CreatedAt\"";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The triggers on Messages, Characters and Personas name the table; they are put back at the end.
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS Pictures_message_ad;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS Pictures_character_ad;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS Pictures_persona_ad;");

            migrationBuilder.Sql(
                "CREATE TABLE \"Pictures_new\" (" +
                "\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_Pictures\" PRIMARY KEY AUTOINCREMENT, " +
                "\"OwnerKind\" TEXT NOT NULL, " +
                "\"OwnerId\" INTEGER NOT NULL, " +
                "\"ImageWidth\" INTEGER NOT NULL, " +
                "\"ImageHeight\" INTEGER NOT NULL, " +
                "\"ImageBytes\" INTEGER NOT NULL, " +
                "\"Checkpoint\" TEXT NOT NULL, " +
                "\"Vae\" TEXT NULL, " +
                "\"Prediction\" INTEGER NOT NULL, " +
                "\"Prompt\" TEXT NOT NULL, " +
                "\"NegativePrompt\" TEXT NOT NULL, " +
                "\"Width\" INTEGER NOT NULL, " +
                "\"Height\" INTEGER NOT NULL, " +
                "\"Seed\" INTEGER NOT NULL, " +
                "\"Steps\" INTEGER NOT NULL, " +
                "\"Sampler\" TEXT NOT NULL, " +
                "\"Scheduler\" TEXT NULL, " +
                "\"Guidance\" REAL NOT NULL, " +
                "\"ClipSkip\" INTEGER NULL, " +
                "\"Loras\" TEXT NOT NULL, " +
                "\"Hires\" TEXT NULL, " +
                "\"CreatedAt\" TEXT NOT NULL, " +
                "\"Kind\" TEXT NOT NULL DEFAULT 'Sdxl', " +
                "\"TextEncoder\" TEXT NULL, " +
                "\"FlowShift\" REAL NULL, " +
                "\"Preview\" BLOB NULL, " +
                "\"Image\" BLOB NOT NULL);");
            migrationBuilder.Sql(
                $"INSERT INTO \"Pictures_new\" ({Columns}, \"Kind\", \"TextEncoder\", \"FlowShift\", \"Preview\", \"Image\") " +
                $"SELECT {Columns}, 'Sdxl', NULL, NULL, \"Preview\", \"Image\" FROM \"Pictures\";");

            // The new table goes on counting ids where the old one stopped, so the id of a removed picture is never
            // given to another one (a passage remembers its picture by id).
            migrationBuilder.Sql("DELETE FROM sqlite_sequence WHERE name = 'Pictures_new';");
            migrationBuilder.Sql("INSERT INTO sqlite_sequence (name, seq) SELECT 'Pictures_new', seq FROM sqlite_sequence WHERE name = 'Pictures';");

            migrationBuilder.Sql("DROP TABLE \"Pictures\";");
            migrationBuilder.Sql("ALTER TABLE \"Pictures_new\" RENAME TO \"Pictures\";");
            migrationBuilder.Sql("CREATE INDEX \"IX_Pictures_OwnerKind_OwnerId\" ON \"Pictures\" (\"OwnerKind\", \"OwnerId\");");

            // The same three rules as the Pictures migration: a deleted message, character or persona takes its pictures along.
            migrationBuilder.Sql(
                "CREATE TRIGGER Pictures_message_ad AFTER DELETE ON Messages BEGIN " +
                "DELETE FROM Pictures WHERE OwnerKind = 'message' AND OwnerId = old.Id; END;");
            migrationBuilder.Sql(
                "CREATE TRIGGER Pictures_character_ad AFTER DELETE ON Characters BEGIN " +
                "DELETE FROM Pictures WHERE OwnerKind = 'character' AND OwnerId = old.Id; END;");
            migrationBuilder.Sql(
                "CREATE TRIGGER Pictures_persona_ad AFTER DELETE ON Personas BEGIN " +
                "DELETE FROM Pictures WHERE OwnerKind = 'persona' AND OwnerId = old.Id; END;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The image stays last; only the three go, by SQLite's own DROP COLUMN (EF's DropColumn would rebuild the
            // table, and renaming the rebuilt table fails while the three triggers on other tables name it). A picture
            // of another kind then reads as an SDXL picture whose files are not checkpoints: it no longer draws again.
            migrationBuilder.Sql("ALTER TABLE \"Pictures\" DROP COLUMN \"FlowShift\";");
            migrationBuilder.Sql("ALTER TABLE \"Pictures\" DROP COLUMN \"TextEncoder\";");
            migrationBuilder.Sql("ALTER TABLE \"Pictures\" DROP COLUMN \"Kind\";");
        }
    }
}
