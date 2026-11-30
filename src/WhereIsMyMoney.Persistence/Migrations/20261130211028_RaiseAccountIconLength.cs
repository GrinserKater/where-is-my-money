using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WhereIsMyMoney.Persistence.Migrations
{
    /// <summary>
    /// Raises the declared length of the account icon (10 to 20), so that every standard emoji fits (the longest one of the
    /// Unicode list has 15 UTF-16 units). SQLite columns are plain TEXT and do not enforce a length, so the schema does not
    /// change and stored data is left as it is; the migration only records the new length in the model snapshot.
    /// </summary>
    public partial class RaiseAccountIconLength : Migration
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
