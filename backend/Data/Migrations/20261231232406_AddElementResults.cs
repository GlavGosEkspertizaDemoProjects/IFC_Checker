using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace IfcChecker.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddElementResults : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ValidationElementResults",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ValidationJobId = table.Column<Guid>(type: "uuid", nullable: false),
                    ElementName = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    ElementType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    MaterialName = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Thickness = table.Column<double>(type: "double precision", nullable: true),
                    Area = table.Column<double>(type: "double precision", nullable: true),
                    Result = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Messages = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ValidationElementResults", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ValidationElementResults_ValidationJobs_ValidationJobId",
                        column: x => x.ValidationJobId,
                        principalTable: "ValidationJobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ValidationElementResults_ValidationJobId",
                table: "ValidationElementResults",
                column: "ValidationJobId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ValidationElementResults");
        }
    }
}
