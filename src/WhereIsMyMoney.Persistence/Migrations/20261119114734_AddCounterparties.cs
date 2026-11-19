using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WhereIsMyMoney.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCounterparties : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "PayeeId",
                table: "Transactions",
                newName: "CounterpartyId");

            migrationBuilder.CreateTable(
                name: "Counterparties",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    IsArchived = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Counterparties", x => x.Id);
                    table.CheckConstraint("CK_Counterparties_Kind", "Kind IN ('Payee', 'Payer')");
                });

            migrationBuilder.CreateIndex(
                name: "IX_Transactions_CounterpartyId",
                table: "Transactions",
                column: "CounterpartyId");

            migrationBuilder.AddForeignKey(
                name: "FK_Transactions_Counterparties_CounterpartyId",
                table: "Transactions",
                column: "CounterpartyId",
                principalTable: "Counterparties",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Transactions_Counterparties_CounterpartyId",
                table: "Transactions");

            migrationBuilder.DropTable(
                name: "Counterparties");

            migrationBuilder.DropIndex(
                name: "IX_Transactions_CounterpartyId",
                table: "Transactions");

            migrationBuilder.RenameColumn(
                name: "CounterpartyId",
                table: "Transactions",
                newName: "PayeeId");
        }
    }
}
