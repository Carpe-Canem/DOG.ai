using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DogAI.Data.Migrations
{
    /// <summary>A persona's voice for your own lines in adventures, and stories that name every speaker.</summary>
    public partial class StoryReading : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "NameSpeakers",
                table: "Stories",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Voice",
                table: "Personas",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // SQLite's own way: EF would make both tables anew, and Personas has triggers (pictures, clips) that go with the old one.
            migrationBuilder.Sql("ALTER TABLE \"Stories\" DROP COLUMN \"NameSpeakers\";");
            migrationBuilder.Sql("ALTER TABLE \"Personas\" DROP COLUMN \"Voice\";");
        }
    }
}
