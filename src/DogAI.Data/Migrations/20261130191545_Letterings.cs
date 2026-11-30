using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DogAI.Data.Migrations
{
    /// <inheritdoc />
    public partial class Letterings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Letterings",
                columns: table => new
                {
                    PictureId = table.Column<long>(type: "INTEGER", nullable: false),
                    Width = table.Column<int>(type: "INTEGER", nullable: false),
                    Height = table.Column<int>(type: "INTEGER", nullable: false),
                    ChangedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Pieces = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Letterings", x => x.PictureId);
                });

            // A picture's lettering goes with it, whichever code deleted the picture (also when a message, a character
            // or a persona takes its pictures along through the Pictures triggers). No foreign key: the Pictures table is
            // rebuilt by hand now and then (PicturePreviews, PictureKinds), and dropping it would take the rows along.
            // That rebuild drops this trigger with the old table: a migration that rebuilds Pictures must create it again.
            migrationBuilder.Sql(
                "CREATE TRIGGER Letterings_picture_ad AFTER DELETE ON Pictures BEGIN " +
                "DELETE FROM Letterings WHERE PictureId = old.Id; END;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS Letterings_picture_ad;");
            migrationBuilder.DropTable(
                name: "Letterings");
        }
    }
}
