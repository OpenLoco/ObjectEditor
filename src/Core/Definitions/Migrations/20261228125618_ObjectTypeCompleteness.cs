using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Definitions.Migrations
{
    /// <inheritdoc />
    public partial class ObjectTypeCompleteness : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "ToolId",
                table: "ObjWall",
                newName: "Var06");

            migrationBuilder.RenameColumn(
                name: "DiagonalCargoOffsetBytes",
                table: "ObjTrackStation",
                newName: "DiagonalCargoOffsets");

            migrationBuilder.RenameColumn(
                name: "TimeToolbarColour",
                table: "ObjInterface",
                newName: "TimePanelColour");

            migrationBuilder.RenameColumn(
                name: "CompanyInfoToolbarColour",
                table: "ObjInterface",
                newName: "CompanyInfoPanelColour");

            migrationBuilder.AddColumn<uint>(
                name: "NumUnkStructs",
                table: "ObjSound",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<byte[]>(
                name: "PcmData",
                table: "ObjSound",
                type: "BLOB",
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<byte[]>(
                name: "UnkData",
                table: "ObjSound",
                type: "BLOB",
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<byte[]>(
                name: "ImageTableData",
                table: "Objects",
                type: "BLOB",
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE "StringTable"
                SET "Name" = CASE "Name"
                    WHEN 'var_02' THEN 'DefaultName'
                    WHEN '<unused>' THEN 'UniqueNameFormat'
                END
                WHERE "ObjectId" IN (SELECT "Id" FROM "Objects" WHERE "ObjectType" = 30)
                  AND "Name" IN ('var_02', '<unused>');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE "StringTable"
                SET "Name" = CASE "Name"
                    WHEN 'DefaultName' THEN 'var_02'
                    WHEN 'UniqueNameFormat' THEN '<unused>'
                END
                WHERE "ObjectId" IN (SELECT "Id" FROM "Objects" WHERE "ObjectType" = 30)
                  AND "Name" IN ('DefaultName', 'UniqueNameFormat');
                """);

            migrationBuilder.DropColumn(
                name: "NumUnkStructs",
                table: "ObjSound");

            migrationBuilder.DropColumn(
                name: "PcmData",
                table: "ObjSound");

            migrationBuilder.DropColumn(
                name: "UnkData",
                table: "ObjSound");

            migrationBuilder.DropColumn(
                name: "ImageTableData",
                table: "Objects");

            migrationBuilder.RenameColumn(
                name: "Var06",
                table: "ObjWall",
                newName: "ToolId");

            migrationBuilder.RenameColumn(
                name: "DiagonalCargoOffsets",
                table: "ObjTrackStation",
                newName: "DiagonalCargoOffsetBytes");

            migrationBuilder.RenameColumn(
                name: "TimePanelColour",
                table: "ObjInterface",
                newName: "TimeToolbarColour");

            migrationBuilder.RenameColumn(
                name: "CompanyInfoPanelColour",
                table: "ObjInterface",
                newName: "CompanyInfoToolbarColour");
        }
    }
}
