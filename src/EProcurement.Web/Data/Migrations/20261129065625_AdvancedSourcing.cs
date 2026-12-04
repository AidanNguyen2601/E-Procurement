using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EProcurement.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AdvancedSourcing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Auctions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    Number = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(3000)", maxLength: 3000, nullable: true),
                    PackageId = table.Column<int>(type: "int", nullable: true),
                    BuyerId = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    StartAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EndAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    StartPrice = table.Column<decimal>(type: "decimal(18,0)", nullable: false),
                    MinDecrement = table.Column<decimal>(type: "decimal(18,0)", nullable: false),
                    ExtendMinutes = table.Column<int>(type: "int", nullable: false),
                    ExtendWindowMinutes = table.Column<int>(type: "int", nullable: false),
                    MaxExtensions = table.Column<int>(type: "int", nullable: false),
                    ExtensionsUsed = table.Column<int>(type: "int", nullable: false),
                    ShowBestPrice = table.Column<bool>(type: "bit", nullable: false),
                    AwardedVendorId = table.Column<int>(type: "int", nullable: true),
                    AwardedAmount = table.Column<decimal>(type: "decimal(18,0)", nullable: true),
                    AwardNote = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Auctions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Auctions_ProcurementPackages_PackageId",
                        column: x => x.PackageId,
                        principalTable: "ProcurementPackages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Auctions_Users_BuyerId",
                        column: x => x.BuyerId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Auctions_Vendors_AwardedVendorId",
                        column: x => x.AwardedVendorId,
                        principalTable: "Vendors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SourcingEvents",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    Number = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(3000)", maxLength: 3000, nullable: true),
                    PackageId = table.Column<int>(type: "int", nullable: true),
                    BuyerId = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Deadline = table.Column<DateTime>(type: "datetime2", nullable: false),
                    IssuedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RfqId = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SourcingEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SourcingEvents_ProcurementPackages_PackageId",
                        column: x => x.PackageId,
                        principalTable: "ProcurementPackages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SourcingEvents_Rfqs_RfqId",
                        column: x => x.RfqId,
                        principalTable: "Rfqs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SourcingEvents_Users_BuyerId",
                        column: x => x.BuyerId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "VendorFinancials",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    VendorId = table.Column<int>(type: "int", nullable: false),
                    Year = table.Column<int>(type: "int", nullable: false),
                    Revenue = table.Column<decimal>(type: "decimal(18,0)", nullable: false),
                    ProfitAfterTax = table.Column<decimal>(type: "decimal(18,0)", nullable: false),
                    TotalAssets = table.Column<decimal>(type: "decimal(18,0)", nullable: false),
                    Equity = table.Column<decimal>(type: "decimal(18,0)", nullable: false),
                    TotalDebt = table.Column<decimal>(type: "decimal(18,0)", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    DeclaredByUserId = table.Column<int>(type: "int", nullable: true),
                    DeclaredAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    VerifiedById = table.Column<int>(type: "int", nullable: true),
                    VerifiedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VendorFinancials", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VendorFinancials_Users_VerifiedById",
                        column: x => x.VerifiedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VendorFinancials_Vendors_VendorId",
                        column: x => x.VendorId,
                        principalTable: "Vendors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "VendorRiskSnapshots",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    VendorId = table.Column<int>(type: "int", nullable: false),
                    ComputedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Score = table.Column<decimal>(type: "decimal(5,1)", nullable: false),
                    Level = table.Column<int>(type: "int", nullable: false),
                    Factors = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VendorRiskSnapshots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VendorRiskSnapshots_Vendors_VendorId",
                        column: x => x.VendorId,
                        principalTable: "Vendors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AuctionBids",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AuctionId = table.Column<int>(type: "int", nullable: false),
                    VendorId = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,0)", nullable: false),
                    PlacedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuctionBids", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AuctionBids_Auctions_AuctionId",
                        column: x => x.AuctionId,
                        principalTable: "Auctions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AuctionBids_Vendors_VendorId",
                        column: x => x.VendorId,
                        principalTable: "Vendors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AuctionInvitees",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AuctionId = table.Column<int>(type: "int", nullable: false),
                    VendorId = table.Column<int>(type: "int", nullable: false),
                    FirstSeenAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuctionInvitees", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AuctionInvitees_Auctions_AuctionId",
                        column: x => x.AuctionId,
                        principalTable: "Auctions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AuctionInvitees_Vendors_VendorId",
                        column: x => x.VendorId,
                        principalTable: "Vendors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SourcingInvitees",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EventId = table.Column<int>(type: "int", nullable: false),
                    VendorId = table.Column<int>(type: "int", nullable: false),
                    Responded = table.Column<bool>(type: "bit", nullable: false),
                    RespondedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Declined = table.Column<bool>(type: "bit", nullable: false),
                    ProposedPrice = table.Column<decimal>(type: "decimal(18,0)", nullable: true),
                    TotalScore = table.Column<decimal>(type: "decimal(5,2)", nullable: true),
                    Shortlisted = table.Column<bool>(type: "bit", nullable: false),
                    ReviewNote = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SourcingInvitees", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SourcingInvitees_SourcingEvents_EventId",
                        column: x => x.EventId,
                        principalTable: "SourcingEvents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SourcingInvitees_Vendors_VendorId",
                        column: x => x.VendorId,
                        principalTable: "Vendors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SourcingQuestions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EventId = table.Column<int>(type: "int", nullable: false),
                    Text = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Weight = table.Column<int>(type: "int", nullable: false),
                    Required = table.Column<bool>(type: "bit", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SourcingQuestions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SourcingQuestions_SourcingEvents_EventId",
                        column: x => x.EventId,
                        principalTable: "SourcingEvents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SourcingAnswers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    InviteeId = table.Column<int>(type: "int", nullable: false),
                    QuestionId = table.Column<int>(type: "int", nullable: false),
                    Text = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    Score = table.Column<decimal>(type: "decimal(4,1)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SourcingAnswers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SourcingAnswers_SourcingInvitees_InviteeId",
                        column: x => x.InviteeId,
                        principalTable: "SourcingInvitees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SourcingAnswers_SourcingQuestions_QuestionId",
                        column: x => x.QuestionId,
                        principalTable: "SourcingQuestions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AuctionBids_AuctionId_VendorId_PlacedAt",
                table: "AuctionBids",
                columns: new[] { "AuctionId", "VendorId", "PlacedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_AuctionBids_VendorId",
                table: "AuctionBids",
                column: "VendorId");

            migrationBuilder.CreateIndex(
                name: "IX_AuctionInvitees_AuctionId_VendorId",
                table: "AuctionInvitees",
                columns: new[] { "AuctionId", "VendorId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AuctionInvitees_VendorId",
                table: "AuctionInvitees",
                column: "VendorId");

            migrationBuilder.CreateIndex(
                name: "IX_Auctions_AwardedVendorId",
                table: "Auctions",
                column: "AwardedVendorId");

            migrationBuilder.CreateIndex(
                name: "IX_Auctions_BuyerId",
                table: "Auctions",
                column: "BuyerId");

            migrationBuilder.CreateIndex(
                name: "IX_Auctions_Number",
                table: "Auctions",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Auctions_PackageId",
                table: "Auctions",
                column: "PackageId");

            migrationBuilder.CreateIndex(
                name: "IX_SourcingAnswers_InviteeId_QuestionId",
                table: "SourcingAnswers",
                columns: new[] { "InviteeId", "QuestionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SourcingAnswers_QuestionId",
                table: "SourcingAnswers",
                column: "QuestionId");

            migrationBuilder.CreateIndex(
                name: "IX_SourcingEvents_BuyerId",
                table: "SourcingEvents",
                column: "BuyerId");

            migrationBuilder.CreateIndex(
                name: "IX_SourcingEvents_Number",
                table: "SourcingEvents",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SourcingEvents_PackageId",
                table: "SourcingEvents",
                column: "PackageId");

            migrationBuilder.CreateIndex(
                name: "IX_SourcingEvents_RfqId",
                table: "SourcingEvents",
                column: "RfqId");

            migrationBuilder.CreateIndex(
                name: "IX_SourcingInvitees_EventId_VendorId",
                table: "SourcingInvitees",
                columns: new[] { "EventId", "VendorId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SourcingInvitees_VendorId",
                table: "SourcingInvitees",
                column: "VendorId");

            migrationBuilder.CreateIndex(
                name: "IX_SourcingQuestions_EventId",
                table: "SourcingQuestions",
                column: "EventId");

            migrationBuilder.CreateIndex(
                name: "IX_VendorFinancials_VendorId_Year",
                table: "VendorFinancials",
                columns: new[] { "VendorId", "Year" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_VendorFinancials_VerifiedById",
                table: "VendorFinancials",
                column: "VerifiedById");

            migrationBuilder.CreateIndex(
                name: "IX_VendorRiskSnapshots_VendorId_ComputedAt",
                table: "VendorRiskSnapshots",
                columns: new[] { "VendorId", "ComputedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AuctionBids");

            migrationBuilder.DropTable(
                name: "AuctionInvitees");

            migrationBuilder.DropTable(
                name: "SourcingAnswers");

            migrationBuilder.DropTable(
                name: "VendorFinancials");

            migrationBuilder.DropTable(
                name: "VendorRiskSnapshots");

            migrationBuilder.DropTable(
                name: "Auctions");

            migrationBuilder.DropTable(
                name: "SourcingInvitees");

            migrationBuilder.DropTable(
                name: "SourcingQuestions");

            migrationBuilder.DropTable(
                name: "SourcingEvents");
        }
    }
}
