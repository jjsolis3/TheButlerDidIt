using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ButlerDidIt.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class PlaysByRound : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_PlayRecords",
                table: "PlayRecords");

            migrationBuilder.DropPrimaryKey(
                name: "PK_PlayFeedback",
                table: "PlayFeedback");

            migrationBuilder.AddColumn<int>(
                name: "Round",
                table: "PlayRecords",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AlterColumn<string>(
                name: "Difficulty",
                table: "PlayFeedback",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20);

            migrationBuilder.AddPrimaryKey(
                name: "PK_PlayRecords",
                table: "PlayRecords",
                columns: new[] { "PartyId", "Round" });

            migrationBuilder.AddPrimaryKey(
                name: "PK_PlayFeedback",
                table: "PlayFeedback",
                columns: new[] { "PartyId", "SeatId", "ContentId" });

            // The evenings that have been played already count as well, from what each one noted about its rounds (#167).
            // They didn't note when a round was played, or by whom: that's the evening's last change and everyone who was
            // there, and the length stays 0, for "nobody knows".
            migrationBuilder.Sql("""
                INSERT INTO "PlayRecords" ("PartyId", "Round", "Kind", "ContentId", "HostUserId", "FinishedAt", "PlayerCount", "DurationSeconds", "Details")
                SELECT p."Id", (note->>'round')::int, 'Parlor', note->>'gameId', p."HostUserId", p."UpdatedAt",
                       CASE WHEN jsonb_typeof(p."State"->'players') = 'array' THEN jsonb_array_length(p."State"->'players') ELSE 0 END, 0, '{}'
                FROM "Parties" p
                CROSS JOIN LATERAL jsonb_array_elements(CASE WHEN jsonb_typeof(p."State"->'notes') = 'array' THEN p."State"->'notes' ELSE '[]' END) AS note
                WHERE p."Kind" = 2 -- GameKind.Parlor: this table has the number, where PlayRecords has the name
                ON CONFLICT DO NOTHING; -- an evening that's odd in some way mustn't keep the site from starting
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // What the old tables have no room for: an evening of parlor games has several records, and no difficulty.
            migrationBuilder.Sql("""DELETE FROM "PlayRecords" WHERE "Kind" = 'Parlor';""");
            migrationBuilder.Sql("""DELETE FROM "PlayFeedback" WHERE "Kind" = 'Parlor';""");

            migrationBuilder.DropPrimaryKey(
                name: "PK_PlayRecords",
                table: "PlayRecords");

            migrationBuilder.DropPrimaryKey(
                name: "PK_PlayFeedback",
                table: "PlayFeedback");

            migrationBuilder.DropColumn(
                name: "Round",
                table: "PlayRecords");

            migrationBuilder.AlterColumn<string>(
                name: "Difficulty",
                table: "PlayFeedback",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.AddPrimaryKey(
                name: "PK_PlayRecords",
                table: "PlayRecords",
                column: "PartyId");

            migrationBuilder.AddPrimaryKey(
                name: "PK_PlayFeedback",
                table: "PlayFeedback",
                columns: new[] { "PartyId", "SeatId" });
        }
    }
}
