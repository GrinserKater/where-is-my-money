using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WhereIsMyMoney.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTransactionTypeCheckConstraint : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CK_Transactions_Type",
                table: "Transactions",
                sql: "Type IN ('Income', 'Expense', 'Transfer', 'BalanceAdjustment')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Transactions_Type",
                table: "Transactions");
        }
    }
}
