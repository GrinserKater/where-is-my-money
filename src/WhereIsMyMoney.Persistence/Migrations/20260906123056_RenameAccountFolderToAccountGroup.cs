using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WhereIsMyMoney.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RenameAccountFolderToAccountGroup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameTable(
                name: "AccountFolders",
                newName: "AccountGroups");

            migrationBuilder.RenameColumn(
                name: "FolderId",
                table: "Accounts",
                newName: "GroupId");

            migrationBuilder.RenameIndex(
                name: "IX_Accounts_FolderId",
                table: "Accounts",
                newName: "IX_Accounts_GroupId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameTable(
                name: "AccountGroups",
                newName: "AccountFolders");

            migrationBuilder.RenameColumn(
                name: "GroupId",
                table: "Accounts",
                newName: "FolderId");

            migrationBuilder.RenameIndex(
                name: "IX_Accounts_GroupId",
                table: "Accounts",
                newName: "IX_Accounts_FolderId");
        }
    }
}
