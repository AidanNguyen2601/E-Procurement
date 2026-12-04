using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EProcurement.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class LegalDocumentFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LegalDocumentFields",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DocumentId = table.Column<int>(type: "int", nullable: false),
                    Field = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LegalDocumentFields", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LegalDocumentFields_LegalDocuments_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "LegalDocuments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LegalDocumentFields_DocumentId_Field",
                table: "LegalDocumentFields",
                columns: new[] { "DocumentId", "Field" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LegalDocumentFields_Field",
                table: "LegalDocumentFields",
                column: "Field");

            // Giữ lĩnh vực đã nhập ở cột cũ trước khi bỏ cột
            migrationBuilder.Sql("INSERT INTO LegalDocumentFields (DocumentId, Field) SELECT Id, LTRIM(RTRIM(Topic)) FROM LegalDocuments WHERE Topic IS NOT NULL AND LTRIM(RTRIM(Topic)) <> ''");

            migrationBuilder.DropColumn(
                name: "Topic",
                table: "LegalDocuments");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LegalDocumentFields");

            migrationBuilder.AddColumn<string>(
                name: "Topic",
                table: "LegalDocuments",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);
        }
    }
}
