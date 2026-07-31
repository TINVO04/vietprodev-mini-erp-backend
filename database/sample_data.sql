-- Sample data for VietProDev Mini ERP.
-- This script is idempotent and safe to run multiple times.
-- The sample user is intentionally disabled and uses a non-login placeholder hash.

BEGIN;

INSERT INTO roles (id, name, description)
VALUES
    ('10000000-0000-0000-0000-000000000001', 'ADMIN', 'Toàn quyền hệ thống'),
    ('10000000-0000-0000-0000-000000000002', 'STAFF', 'Tạo đơn bán, nhập hàng và xem tồn kho'),
    ('10000000-0000-0000-0000-000000000003', 'ACCOUNTANT', 'Xem thanh toán, công nợ và báo cáo'),
    ('10000000-0000-0000-0000-000000000004', 'MANAGER', 'Xem báo cáo và duyệt đơn')
ON CONFLICT (name) DO UPDATE
SET description = EXCLUDED.description;

INSERT INTO users (
    id,
    email,
    password_hash,
    is_active,
    created_at_utc,
    updated_at_utc
)
VALUES (
    '20000000-0000-0000-0000-000000000001',
    'admin@example.invalid',
    'NOT_A_REAL_PASSWORD_HASH',
    FALSE,
    TIMESTAMPTZ '2026-01-01 00:00:00+00',
    TIMESTAMPTZ '2026-01-01 00:00:00+00'
)
ON CONFLICT (email) DO UPDATE
SET
    password_hash = EXCLUDED.password_hash,
    is_active = EXCLUDED.is_active,
    updated_at_utc = EXCLUDED.updated_at_utc;

INSERT INTO user_roles (user_id, role_id, assigned_at_utc)
SELECT
    user_record.id,
    role_record.id,
    TIMESTAMPTZ '2026-01-01 00:00:00+00'
FROM users AS user_record
JOIN roles AS role_record ON role_record.name = 'ADMIN'
WHERE user_record.email = 'admin@example.invalid'
ON CONFLICT (user_id, role_id) DO NOTHING;

INSERT INTO customers (
    id,
    name,
    email,
    phone,
    address,
    is_active,
    created_at_utc,
    updated_at_utc
)
VALUES (
    '30000000-0000-0000-0000-000000000001',
    'Khách hàng mẫu',
    'customer@example.invalid',
    '0900000001',
    'TP. Hồ Chí Minh',
    TRUE,
    TIMESTAMPTZ '2026-01-01 00:00:00+00',
    TIMESTAMPTZ '2026-01-01 00:00:00+00'
)
ON CONFLICT (phone) WHERE phone IS NOT NULL DO UPDATE
SET
    name = EXCLUDED.name,
    email = EXCLUDED.email,
    address = EXCLUDED.address,
    is_active = EXCLUDED.is_active,
    updated_at_utc = EXCLUDED.updated_at_utc;

INSERT INTO suppliers (
    id,
    name,
    email,
    phone,
    address,
    is_active,
    created_at_utc,
    updated_at_utc
)
VALUES (
    '40000000-0000-0000-0000-000000000001',
    'Nhà cung cấp mẫu',
    'supplier@example.invalid',
    '0900000002',
    'Hà Nội',
    TRUE,
    TIMESTAMPTZ '2026-01-01 00:00:00+00',
    TIMESTAMPTZ '2026-01-01 00:00:00+00'
)
ON CONFLICT (phone) WHERE phone IS NOT NULL DO UPDATE
SET
    name = EXCLUDED.name,
    email = EXCLUDED.email,
    address = EXCLUDED.address,
    is_active = EXCLUDED.is_active,
    updated_at_utc = EXCLUDED.updated_at_utc;

INSERT INTO categories (id, name, description, is_active)
VALUES (
    '50000000-0000-0000-0000-000000000001',
    'Văn phòng phẩm',
    'Nhóm sản phẩm dùng trong văn phòng',
    TRUE
)
ON CONFLICT (name) DO UPDATE
SET
    description = EXCLUDED.description,
    is_active = EXCLUDED.is_active;

INSERT INTO units (id, name, symbol, is_active)
VALUES (
    '60000000-0000-0000-0000-000000000001',
    'Cái',
    'cái',
    TRUE
)
ON CONFLICT (name) DO UPDATE
SET
    symbol = EXCLUDED.symbol,
    is_active = EXCLUDED.is_active;

INSERT INTO products (
    id,
    name,
    sku,
    description,
    cost_price,
    selling_price,
    is_active,
    created_at_utc,
    updated_at_utc,
    category_id,
    unit_id
)
SELECT
    '70000000-0000-0000-0000-000000000001',
    'Bút bi xanh',
    'VP-BUT-BI-XANH-001',
    'Sản phẩm mẫu phục vụ kiểm tra database',
    3000.00,
    5000.00,
    TRUE,
    TIMESTAMPTZ '2026-01-01 00:00:00+00',
    TIMESTAMPTZ '2026-01-01 00:00:00+00',
    category_record.id,
    unit_record.id
FROM categories AS category_record
CROSS JOIN units AS unit_record
WHERE category_record.name = 'Văn phòng phẩm'
  AND unit_record.name = 'Cái'
ON CONFLICT (sku) DO UPDATE
SET
    name = EXCLUDED.name,
    description = EXCLUDED.description,
    cost_price = EXCLUDED.cost_price,
    selling_price = EXCLUDED.selling_price,
    is_active = EXCLUDED.is_active,
    updated_at_utc = EXCLUDED.updated_at_utc,
    category_id = EXCLUDED.category_id,
    unit_id = EXCLUDED.unit_id;

INSERT INTO inventory (id, product_id, quantity, updated_at_utc)
SELECT
    '80000000-0000-0000-0000-000000000001',
    product_record.id,
    100.000,
    TIMESTAMPTZ '2026-01-01 00:00:00+00'
FROM products AS product_record
WHERE product_record.sku = 'VP-BUT-BI-XANH-001'
ON CONFLICT (product_id) DO UPDATE
SET
    quantity = EXCLUDED.quantity,
    updated_at_utc = EXCLUDED.updated_at_utc;

COMMIT;
