CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL,
    CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
);

START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE TABLE categories (
        id uuid NOT NULL,
        name character varying(150) NOT NULL,
        description character varying(500),
        is_active boolean NOT NULL,
        CONSTRAINT "PK_categories" PRIMARY KEY (id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE TABLE customers (
        id uuid NOT NULL,
        name character varying(200) NOT NULL,
        email character varying(255),
        phone character varying(30),
        address character varying(500),
        is_active boolean NOT NULL,
        created_at_utc timestamp with time zone NOT NULL,
        updated_at_utc timestamp with time zone NOT NULL,
        CONSTRAINT "PK_customers" PRIMARY KEY (id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE TABLE roles (
        id uuid NOT NULL,
        name character varying(50) NOT NULL,
        description character varying(255),
        CONSTRAINT "PK_roles" PRIMARY KEY (id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE TABLE suppliers (
        id uuid NOT NULL,
        name character varying(200) NOT NULL,
        email character varying(255),
        phone character varying(30),
        address character varying(500),
        is_active boolean NOT NULL,
        created_at_utc timestamp with time zone NOT NULL,
        updated_at_utc timestamp with time zone NOT NULL,
        CONSTRAINT "PK_suppliers" PRIMARY KEY (id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE TABLE units (
        id uuid NOT NULL,
        name character varying(100) NOT NULL,
        symbol character varying(20),
        is_active boolean NOT NULL,
        CONSTRAINT "PK_units" PRIMARY KEY (id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE TABLE users (
        id uuid NOT NULL,
        email character varying(255) NOT NULL,
        password_hash character varying(500) NOT NULL,
        is_active boolean NOT NULL,
        created_at_utc timestamp with time zone NOT NULL,
        updated_at_utc timestamp with time zone NOT NULL,
        CONSTRAINT "PK_users" PRIMARY KEY (id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE TABLE sales_orders (
        id uuid NOT NULL,
        order_number character varying(50) NOT NULL,
        customer_id uuid NOT NULL,
        status character varying(20) NOT NULL,
        payment_status character varying(20) NOT NULL,
        total_amount numeric(18,2) NOT NULL,
        ordered_at_utc timestamp with time zone NOT NULL,
        confirmed_at_utc timestamp with time zone,
        cancelled_at_utc timestamp with time zone,
        created_at_utc timestamp with time zone NOT NULL,
        updated_at_utc timestamp with time zone NOT NULL,
        CONSTRAINT "PK_sales_orders" PRIMARY KEY (id),
        CONSTRAINT ck_sales_orders_total_amount_non_negative CHECK ("total_amount" >= 0),
        CONSTRAINT "FK_sales_orders_customers_customer_id" FOREIGN KEY (customer_id) REFERENCES customers (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE TABLE purchase_orders (
        id uuid NOT NULL,
        order_number character varying(50) NOT NULL,
        supplier_id uuid NOT NULL,
        status character varying(20) NOT NULL,
        total_amount numeric(18,2) NOT NULL,
        ordered_at_utc timestamp with time zone NOT NULL,
        confirmed_at_utc timestamp with time zone,
        cancelled_at_utc timestamp with time zone,
        created_at_utc timestamp with time zone NOT NULL,
        updated_at_utc timestamp with time zone NOT NULL,
        CONSTRAINT "PK_purchase_orders" PRIMARY KEY (id),
        CONSTRAINT ck_purchase_orders_total_amount_non_negative CHECK ("total_amount" >= 0),
        CONSTRAINT "FK_purchase_orders_suppliers_supplier_id" FOREIGN KEY (supplier_id) REFERENCES suppliers (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE TABLE products (
        id uuid NOT NULL,
        name character varying(200) NOT NULL,
        sku character varying(100) NOT NULL,
        description character varying(1000),
        cost_price numeric(18,2) NOT NULL,
        selling_price numeric(18,2) NOT NULL,
        is_active boolean NOT NULL,
        created_at_utc timestamp with time zone NOT NULL,
        updated_at_utc timestamp with time zone NOT NULL,
        category_id uuid NOT NULL,
        unit_id uuid NOT NULL,
        CONSTRAINT "PK_products" PRIMARY KEY (id),
        CONSTRAINT "FK_products_categories_category_id" FOREIGN KEY (category_id) REFERENCES categories (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_products_units_unit_id" FOREIGN KEY (unit_id) REFERENCES units (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE TABLE user_roles (
        user_id uuid NOT NULL,
        role_id uuid NOT NULL,
        assigned_at_utc timestamp with time zone NOT NULL,
        CONSTRAINT "PK_user_roles" PRIMARY KEY (user_id, role_id),
        CONSTRAINT "FK_user_roles_roles_role_id" FOREIGN KEY (role_id) REFERENCES roles (id) ON DELETE CASCADE,
        CONSTRAINT "FK_user_roles_users_user_id" FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE TABLE payments (
        id uuid NOT NULL,
        sales_order_id uuid NOT NULL,
        amount numeric(18,2) NOT NULL,
        method character varying(30) NOT NULL,
        reference_number character varying(100),
        note character varying(500),
        paid_at_utc timestamp with time zone NOT NULL,
        created_at_utc timestamp with time zone NOT NULL,
        CONSTRAINT "PK_payments" PRIMARY KEY (id),
        CONSTRAINT ck_payments_amount_positive CHECK ("amount" > 0),
        CONSTRAINT "FK_payments_sales_orders_sales_order_id" FOREIGN KEY (sales_order_id) REFERENCES sales_orders (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE TABLE inventory (
        id uuid NOT NULL,
        product_id uuid NOT NULL,
        quantity numeric(18,3) NOT NULL,
        updated_at_utc timestamp with time zone NOT NULL,
        CONSTRAINT "PK_inventory" PRIMARY KEY (id),
        CONSTRAINT ck_inventory_quantity_non_negative CHECK ("quantity" >= 0),
        CONSTRAINT "FK_inventory_products_product_id" FOREIGN KEY (product_id) REFERENCES products (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE TABLE purchase_order_items (
        id uuid NOT NULL,
        purchase_order_id uuid NOT NULL,
        product_id uuid NOT NULL,
        quantity numeric(18,3) NOT NULL,
        unit_price numeric(18,2) NOT NULL,
        line_total numeric(18,2) NOT NULL,
        CONSTRAINT "PK_purchase_order_items" PRIMARY KEY (id),
        CONSTRAINT ck_purchase_order_items_line_total_non_negative CHECK ("line_total" >= 0),
        CONSTRAINT ck_purchase_order_items_quantity_positive CHECK ("quantity" > 0),
        CONSTRAINT ck_purchase_order_items_unit_price_non_negative CHECK ("unit_price" >= 0),
        CONSTRAINT "FK_purchase_order_items_products_product_id" FOREIGN KEY (product_id) REFERENCES products (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_purchase_order_items_purchase_orders_purchase_order_id" FOREIGN KEY (purchase_order_id) REFERENCES purchase_orders (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE TABLE sales_order_items (
        id uuid NOT NULL,
        sales_order_id uuid NOT NULL,
        product_id uuid NOT NULL,
        quantity numeric(18,3) NOT NULL,
        unit_price numeric(18,2) NOT NULL,
        line_total numeric(18,2) NOT NULL,
        CONSTRAINT "PK_sales_order_items" PRIMARY KEY (id),
        CONSTRAINT ck_sales_order_items_line_total_non_negative CHECK ("line_total" >= 0),
        CONSTRAINT ck_sales_order_items_quantity_positive CHECK ("quantity" > 0),
        CONSTRAINT ck_sales_order_items_unit_price_non_negative CHECK ("unit_price" >= 0),
        CONSTRAINT "FK_sales_order_items_products_product_id" FOREIGN KEY (product_id) REFERENCES products (id) ON DELETE RESTRICT,
        CONSTRAINT "FK_sales_order_items_sales_orders_sales_order_id" FOREIGN KEY (sales_order_id) REFERENCES sales_orders (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE TABLE stock_transactions (
        id uuid NOT NULL,
        product_id uuid NOT NULL,
        type character varying(20) NOT NULL,
        quantity numeric(18,3) NOT NULL,
        reason character varying(500) NOT NULL,
        reference_type character varying(50),
        reference_id uuid,
        created_at_utc timestamp with time zone NOT NULL,
        CONSTRAINT "PK_stock_transactions" PRIMARY KEY (id),
        CONSTRAINT ck_stock_transactions_quantity_positive CHECK ("quantity" > 0),
        CONSTRAINT "FK_stock_transactions_products_product_id" FOREIGN KEY (product_id) REFERENCES products (id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE UNIQUE INDEX ux_categories_name ON categories (name);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE INDEX ix_customers_name ON customers (name);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE UNIQUE INDEX ux_customers_phone ON customers (phone) WHERE "phone" IS NOT NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE UNIQUE INDEX ux_inventory_product_id ON inventory (product_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE INDEX ix_payments_paid_at_utc ON payments (paid_at_utc);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE INDEX ix_payments_reference_number ON payments (reference_number) WHERE "reference_number" IS NOT NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE INDEX ix_payments_sales_order_id ON payments (sales_order_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE INDEX ix_products_category_id ON products (category_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE INDEX ix_products_name ON products (name);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE INDEX ix_products_unit_id ON products (unit_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE UNIQUE INDEX ux_products_sku ON products (sku);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE INDEX ix_purchase_order_items_product_id ON purchase_order_items (product_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE INDEX ix_purchase_order_items_purchase_order_id ON purchase_order_items (purchase_order_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE INDEX ix_purchase_orders_ordered_at_utc ON purchase_orders (ordered_at_utc);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE INDEX ix_purchase_orders_status ON purchase_orders (status);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE INDEX ix_purchase_orders_supplier_id ON purchase_orders (supplier_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE UNIQUE INDEX ux_purchase_orders_order_number ON purchase_orders (order_number);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE UNIQUE INDEX ux_roles_name ON roles (name);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE INDEX ix_sales_order_items_product_id ON sales_order_items (product_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE INDEX ix_sales_order_items_sales_order_id ON sales_order_items (sales_order_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE INDEX ix_sales_orders_customer_id ON sales_orders (customer_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE INDEX ix_sales_orders_ordered_at_utc ON sales_orders (ordered_at_utc);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE INDEX ix_sales_orders_payment_status ON sales_orders (payment_status);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE INDEX ix_sales_orders_status ON sales_orders (status);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE UNIQUE INDEX ux_sales_orders_order_number ON sales_orders (order_number);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE INDEX ix_stock_transactions_created_at_utc ON stock_transactions (created_at_utc);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE INDEX ix_stock_transactions_product_id ON stock_transactions (product_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE INDEX ix_stock_transactions_reference ON stock_transactions (reference_type, reference_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE INDEX ix_suppliers_name ON suppliers (name);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE UNIQUE INDEX ux_suppliers_phone ON suppliers (phone) WHERE "phone" IS NOT NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE UNIQUE INDEX ux_units_name ON units (name);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE INDEX ix_user_roles_role_id ON user_roles (role_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    CREATE UNIQUE INDEX ux_users_email ON users (email);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260723042249_InitialDatabaseSchema') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20260723042249_InitialDatabaseSchema', '8.0.22');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260730115213_AddSearchFilterPaginationIndexes') THEN
    DROP INDEX ix_sales_orders_ordered_at_utc;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260730115213_AddSearchFilterPaginationIndexes') THEN
    DROP INDEX ix_sales_orders_status;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260730115213_AddSearchFilterPaginationIndexes') THEN
    DROP INDEX ix_purchase_orders_ordered_at_utc;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260730115213_AddSearchFilterPaginationIndexes') THEN
    DROP INDEX ix_purchase_orders_status;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260730115213_AddSearchFilterPaginationIndexes') THEN
    DROP INDEX ix_products_category_id;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260730115213_AddSearchFilterPaginationIndexes') THEN
    DROP INDEX ix_products_name;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260730115213_AddSearchFilterPaginationIndexes') THEN
    DROP INDEX ix_customers_name;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260730115213_AddSearchFilterPaginationIndexes') THEN
    CREATE EXTENSION IF NOT EXISTS pg_trgm;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260730115213_AddSearchFilterPaginationIndexes') THEN
    CREATE INDEX ix_products_search_trgm
    ON products
    USING GIN ((name || ' ' || sku) gin_trgm_ops)
    WHERE is_active;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260730115213_AddSearchFilterPaginationIndexes') THEN
    CREATE INDEX ix_customers_search_trgm
    ON customers
    USING GIN ((name || ' ' || COALESCE(email, '') || ' ' || COALESCE(phone, '')) gin_trgm_ops)
    WHERE is_active;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260730115213_AddSearchFilterPaginationIndexes') THEN
    CREATE INDEX ix_sales_orders_ordered_at_utc_id ON sales_orders (ordered_at_utc DESC, id DESC);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260730115213_AddSearchFilterPaginationIndexes') THEN
    CREATE INDEX ix_sales_orders_status_ordered_at_utc_id ON sales_orders (status, ordered_at_utc DESC, id DESC);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260730115213_AddSearchFilterPaginationIndexes') THEN
    CREATE INDEX ix_purchase_orders_ordered_at_utc_id ON purchase_orders (ordered_at_utc DESC, id DESC);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260730115213_AddSearchFilterPaginationIndexes') THEN
    CREATE INDEX ix_purchase_orders_status_ordered_at_utc_id ON purchase_orders (status, ordered_at_utc DESC, id DESC);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260730115213_AddSearchFilterPaginationIndexes') THEN
    CREATE INDEX ix_products_active_category_name_id ON products (category_id, name, id) WHERE "is_active";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260730115213_AddSearchFilterPaginationIndexes') THEN
    CREATE INDEX ix_products_active_name_id ON products (name, id) WHERE "is_active";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260730115213_AddSearchFilterPaginationIndexes') THEN
    CREATE INDEX ix_customers_active_name_id ON customers (name, id) WHERE "is_active";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260730115213_AddSearchFilterPaginationIndexes') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20260730115213_AddSearchFilterPaginationIndexes', '8.0.22');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260731035530_SeedCanonicalSystemRoles') THEN
    DO $$
    DECLARE
        role_definition RECORD;
        target_role_id uuid;
    BEGIN
        FOR role_definition IN
            SELECT *
            FROM (VALUES
                ('10000000-0000-0000-0000-000000000001'::uuid, 'ADMIN', 'Toàn quyền hệ thống'),
                ('10000000-0000-0000-0000-000000000002'::uuid, 'STAFF', 'Tạo đơn bán, nhập hàng và xem tồn kho'),
                ('10000000-0000-0000-0000-000000000003'::uuid, 'ACCOUNTANT', 'Xem thanh toán, công nợ và báo cáo'),
                ('10000000-0000-0000-0000-000000000004'::uuid, 'MANAGER', 'Xem báo cáo và duyệt đơn')
            ) AS required_roles(id, name, description)
        LOOP
            SELECT role.id
            INTO target_role_id
            FROM roles AS role
            WHERE upper(role.name) = role_definition.name
            ORDER BY
                CASE WHEN role.name = role_definition.name THEN 0 ELSE 1 END,
                role.id
            LIMIT 1;

            IF target_role_id IS NULL THEN
                INSERT INTO roles (id, name, description)
                VALUES (
                    role_definition.id,
                    role_definition.name,
                    role_definition.description);

                target_role_id := role_definition.id;
            ELSE
                UPDATE roles
                SET
                    name = role_definition.name,
                    description = role_definition.description
                WHERE id = target_role_id;
            END IF;

            INSERT INTO user_roles (user_id, role_id, assigned_at_utc)
            SELECT
                user_role.user_id,
                target_role_id,
                user_role.assigned_at_utc
            FROM user_roles AS user_role
            JOIN roles AS duplicate_role ON duplicate_role.id = user_role.role_id
            WHERE upper(duplicate_role.name) = role_definition.name
              AND duplicate_role.id <> target_role_id
            ON CONFLICT (user_id, role_id) DO NOTHING;

            DELETE FROM user_roles AS user_role
            USING roles AS duplicate_role
            WHERE user_role.role_id = duplicate_role.id
              AND upper(duplicate_role.name) = role_definition.name
              AND duplicate_role.id <> target_role_id;

            DELETE FROM roles AS duplicate_role
            WHERE upper(duplicate_role.name) = role_definition.name
              AND duplicate_role.id <> target_role_id;

            target_role_id := NULL;
        END LOOP;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260731035530_SeedCanonicalSystemRoles') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20260731035530_SeedCanonicalSystemRoles', '8.0.22');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260731062222_AddDailySummaries') THEN
    CREATE TABLE daily_summaries (
        id uuid NOT NULL,
        summary_date date NOT NULL,
        revenue numeric(18,2) NOT NULL,
        payment_count integer NOT NULL,
        confirmed_sales_order_count integer NOT NULL,
        low_stock_product_count integer NOT NULL,
        generated_at_utc timestamp with time zone NOT NULL,
        CONSTRAINT "PK_daily_summaries" PRIMARY KEY (id),
        CONSTRAINT ck_daily_summaries_confirmed_sales_order_count_non_negative CHECK ("confirmed_sales_order_count" >= 0),
        CONSTRAINT ck_daily_summaries_low_stock_product_count_non_negative CHECK ("low_stock_product_count" >= 0),
        CONSTRAINT ck_daily_summaries_payment_count_non_negative CHECK ("payment_count" >= 0),
        CONSTRAINT ck_daily_summaries_revenue_non_negative CHECK ("revenue" >= 0)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260731062222_AddDailySummaries') THEN
    CREATE UNIQUE INDEX ux_daily_summaries_summary_date ON daily_summaries (summary_date);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20260731062222_AddDailySummaries') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20260731062222_AddDailySummaries', '8.0.22');
    END IF;
END $EF$;
COMMIT;
