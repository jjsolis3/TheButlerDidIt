using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ButlerDidIt.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class InviteGames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "FreeGames",
                table: "Invites",
                newName: "Games");
            // Until now the games only counted with free access. A link for a free trial that's already on its way promised
            // all of them (7, GameAccess.All), whatever happened to be ticked when it was made.
            migrationBuilder.Sql("""UPDATE "Invites" SET "Games" = 7 WHERE NOT "FreeAccess";""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "Games",
                table: "Invites",
                newName: "FreeGames");
        }
    }
}
