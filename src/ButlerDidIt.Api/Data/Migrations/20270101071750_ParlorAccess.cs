using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ButlerDidIt.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ParlorAccess : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Parlor games are a game of their own in a host's plan (#161). Everyone who had both games (3: a trial, free
            // access, or the bundle, each promised "every game") now has all three (7). One game alone stays one game.
            migrationBuilder.Sql("""UPDATE "AccessGrants" SET "Games" = 7 WHERE "Games" = 3;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""UPDATE "AccessGrants" SET "Games" = "Games" & 3;""");
        }
    }
}
