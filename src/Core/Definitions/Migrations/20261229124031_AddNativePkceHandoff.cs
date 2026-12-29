using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Definitions.Migrations
{
    /// <inheritdoc />
    public partial class AddNativePkceHandoff : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "SoundObjectData",
                table: "ObjSound",
                newName: "Format");

            migrationBuilder.RenameColumn(
                name: "ShouldLoop",
                table: "ObjSound",
                newName: "Loop");

            migrationBuilder.AddColumn<byte[]>(
                name: "PcmData",
                table: "ObjSound",
                type: "BLOB",
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<string>(
                name: "CodeChallenge",
                table: "IdentityHandoffCodes",
                type: "TEXT",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CodeChallengeMethod",
                table: "IdentityHandoffCodes",
                type: "TEXT",
                maxLength: 16,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PcmData",
                table: "ObjSound");

            migrationBuilder.DropColumn(
                name: "CodeChallenge",
                table: "IdentityHandoffCodes");

            migrationBuilder.DropColumn(
                name: "CodeChallengeMethod",
                table: "IdentityHandoffCodes");

            migrationBuilder.RenameColumn(
                name: "Loop",
                table: "ObjSound",
                newName: "ShouldLoop");

            migrationBuilder.RenameColumn(
                name: "Format",
                table: "ObjSound",
                newName: "SoundObjectData");
        }
    }
}
