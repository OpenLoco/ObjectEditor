using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Definitions.Migrations
{
    /// <inheritdoc />
    public partial class DiscordAuthAndUserData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "IdentityHandoffCodes",
                columns: table => new
                {
                    CodeHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    UserId = table.Column<ulong>(type: "INTEGER", nullable: false),
                    Purpose = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    ClientId = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    CallbackUri = table.Column<string>(type: "TEXT", maxLength: 512, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ConsumedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IdentityHandoffCodes", x => x.CodeHash);
                    table.ForeignKey(
                        name: "FK_IdentityHandoffCodes_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "UserAuthors",
                columns: table => new
                {
                    UserId = table.Column<ulong>(type: "INTEGER", nullable: false),
                    AuthorId = table.Column<ulong>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserAuthors", x => new { x.UserId, x.AuthorId });
                    table.ForeignKey(
                        name: "FK_UserAuthors_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_UserAuthors_Authors_AuthorId",
                        column: x => x.AuthorId,
                        principalTable: "Authors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "UserObjectLikes",
                columns: table => new
                {
                    UserId = table.Column<ulong>(type: "INTEGER", nullable: false),
                    ObjectId = table.Column<ulong>(type: "INTEGER", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserObjectLikes", x => new { x.UserId, x.ObjectId });
                    table.ForeignKey(
                        name: "FK_UserObjectLikes_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_UserObjectLikes_Objects_ObjectId",
                        column: x => x.ObjectId,
                        principalTable: "Objects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_IdentityHandoffCodes_ExpiresAtUtc",
                table: "IdentityHandoffCodes",
                column: "ExpiresAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_IdentityHandoffCodes_UserId",
                table: "IdentityHandoffCodes",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_UserAuthors_AuthorId",
                table: "UserAuthors",
                column: "AuthorId");

            migrationBuilder.CreateIndex(
                name: "IX_UserObjectLikes_ObjectId",
                table: "UserObjectLikes",
                column: "ObjectId");

            // Preserve existing single-author associations before removing the old column.
            migrationBuilder.Sql(
                """
                INSERT INTO "UserAuthors" ("UserId", "AuthorId")
                SELECT "Id", "AssociatedAuthorId"
                FROM "AspNetUsers"
                WHERE "AssociatedAuthorId" IS NOT NULL
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_AspNetUsers_Authors_AssociatedAuthorId",
                table: "AspNetUsers");

            migrationBuilder.DropIndex(
                name: "IX_AspNetUsers_AssociatedAuthorId",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "AssociatedAuthorId",
                table: "AspNetUsers");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<ulong>(
                name: "AssociatedAuthorId",
                table: "AspNetUsers",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE "AspNetUsers"
                SET "AssociatedAuthorId" = (
                    SELECT "AuthorId"
                    FROM "UserAuthors"
                    WHERE "UserAuthors"."UserId" = "AspNetUsers"."Id"
                    ORDER BY "AuthorId"
                    LIMIT 1)
                """);

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUsers_AssociatedAuthorId",
                table: "AspNetUsers",
                column: "AssociatedAuthorId");

            migrationBuilder.AddForeignKey(
                name: "FK_AspNetUsers_Authors_AssociatedAuthorId",
                table: "AspNetUsers",
                column: "AssociatedAuthorId",
                principalTable: "Authors",
                principalColumn: "Id");

            migrationBuilder.DropTable(
                name: "IdentityHandoffCodes");

            migrationBuilder.DropTable(
                name: "UserAuthors");

            migrationBuilder.DropTable(
                name: "UserObjectLikes");
        }
    }
}

