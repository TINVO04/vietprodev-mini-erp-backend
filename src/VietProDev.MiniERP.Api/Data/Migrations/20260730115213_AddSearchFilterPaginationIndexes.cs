using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VietProDev.MiniERP.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSearchFilterPaginationIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_sales_orders_ordered_at_utc",
                table: "sales_orders");

            migrationBuilder.DropIndex(
                name: "ix_sales_orders_status",
                table: "sales_orders");

            migrationBuilder.DropIndex(
                name: "ix_purchase_orders_ordered_at_utc",
                table: "purchase_orders");

            migrationBuilder.DropIndex(
                name: "ix_purchase_orders_status",
                table: "purchase_orders");

            migrationBuilder.DropIndex(
                name: "ix_products_category_id",
                table: "products");

            migrationBuilder.DropIndex(
                name: "ix_products_name",
                table: "products");

            migrationBuilder.DropIndex(
                name: "ix_customers_name",
                table: "customers");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,");

            migrationBuilder.Sql(
                """
                CREATE INDEX ix_products_search_trgm
                ON products
                USING GIN ((name || ' ' || sku) gin_trgm_ops)
                WHERE is_active;
                """);

            migrationBuilder.Sql(
                """
                CREATE INDEX ix_customers_search_trgm
                ON customers
                USING GIN ((name || ' ' || COALESCE(email, '') || ' ' || COALESCE(phone, '')) gin_trgm_ops)
                WHERE is_active;
                """);

            migrationBuilder.CreateIndex(
                name: "ix_sales_orders_ordered_at_utc_id",
                table: "sales_orders",
                columns: new[] { "ordered_at_utc", "id" },
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "ix_sales_orders_status_ordered_at_utc_id",
                table: "sales_orders",
                columns: new[] { "status", "ordered_at_utc", "id" },
                descending: new[] { false, true, true });

            migrationBuilder.CreateIndex(
                name: "ix_purchase_orders_ordered_at_utc_id",
                table: "purchase_orders",
                columns: new[] { "ordered_at_utc", "id" },
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "ix_purchase_orders_status_ordered_at_utc_id",
                table: "purchase_orders",
                columns: new[] { "status", "ordered_at_utc", "id" },
                descending: new[] { false, true, true });

            migrationBuilder.CreateIndex(
                name: "ix_products_active_category_name_id",
                table: "products",
                columns: new[] { "category_id", "name", "id" },
                filter: "\"is_active\"");

            migrationBuilder.CreateIndex(
                name: "ix_products_active_name_id",
                table: "products",
                columns: new[] { "name", "id" },
                filter: "\"is_active\"");

            migrationBuilder.CreateIndex(
                name: "ix_customers_active_name_id",
                table: "customers",
                columns: new[] { "name", "id" },
                filter: "\"is_active\"");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX ix_customers_search_trgm;");
            migrationBuilder.Sql("DROP INDEX ix_products_search_trgm;");

            migrationBuilder.DropIndex(
                name: "ix_sales_orders_ordered_at_utc_id",
                table: "sales_orders");

            migrationBuilder.DropIndex(
                name: "ix_sales_orders_status_ordered_at_utc_id",
                table: "sales_orders");

            migrationBuilder.DropIndex(
                name: "ix_purchase_orders_ordered_at_utc_id",
                table: "purchase_orders");

            migrationBuilder.DropIndex(
                name: "ix_purchase_orders_status_ordered_at_utc_id",
                table: "purchase_orders");

            migrationBuilder.DropIndex(
                name: "ix_products_active_category_name_id",
                table: "products");

            migrationBuilder.DropIndex(
                name: "ix_products_active_name_id",
                table: "products");

            migrationBuilder.DropIndex(
                name: "ix_customers_active_name_id",
                table: "customers");

            migrationBuilder.AlterDatabase()
                .OldAnnotation("Npgsql:PostgresExtension:pg_trgm", ",,");

            migrationBuilder.CreateIndex(
                name: "ix_sales_orders_ordered_at_utc",
                table: "sales_orders",
                column: "ordered_at_utc");

            migrationBuilder.CreateIndex(
                name: "ix_sales_orders_status",
                table: "sales_orders",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_orders_ordered_at_utc",
                table: "purchase_orders",
                column: "ordered_at_utc");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_orders_status",
                table: "purchase_orders",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_products_category_id",
                table: "products",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "ix_products_name",
                table: "products",
                column: "name");

            migrationBuilder.CreateIndex(
                name: "ix_customers_name",
                table: "customers",
                column: "name");
        }
    }
}
