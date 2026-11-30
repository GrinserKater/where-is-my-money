using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WhereIsMyMoney.Persistence.Migrations
{
    /// <summary>
    /// Lowers the declared lengths of the transaction description (512 to 256), the transaction note (2048 to 512) and the
    /// account name (256 to 128). SQLite columns are plain TEXT and do not enforce a length, so the schema does not change and
    /// stored data is left as it is; the migration only records the new lengths in the model snapshot.
    /// </summary>
    public partial class LimitFieldLengths : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Nothing to do in the database, see the summary.
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to do in the database, see the summary.
        }
    }
}
