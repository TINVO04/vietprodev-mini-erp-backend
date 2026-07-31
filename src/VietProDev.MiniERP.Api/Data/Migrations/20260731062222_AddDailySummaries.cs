using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VietProDev.MiniERP.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDailySummaries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "daily_summaries",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    summary_date = table.Column<DateOnly>(type: "date", nullable: false),
                    revenue = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    payment_count = table.Column<int>(type: "integer", nullable: false),
                    confirmed_sales_order_count = table.Column<int>(type: "integer", nullable: false),
                    low_stock_product_count = table.Column<int>(type: "integer", nullable: false),
                    generated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_daily_summaries", x => x.id);
                    table.CheckConstraint("ck_daily_summaries_confirmed_sales_order_count_non_negative", "\"confirmed_sales_order_count\" >= 0");
                    table.CheckConstraint("ck_daily_summaries_low_stock_product_count_non_negative", "\"low_stock_product_count\" >= 0");
                    table.CheckConstraint("ck_daily_summaries_payment_count_non_negative", "\"payment_count\" >= 0");
                    table.CheckConstraint("ck_daily_summaries_revenue_non_negative", "\"revenue\" >= 0");
                });

            migrationBuilder.CreateIndex(
                name: "ux_daily_summaries_summary_date",
                table: "daily_summaries",
                column: "summary_date",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "daily_summaries");
        }
    }
}
