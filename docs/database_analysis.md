# Phân tích thiết kế database

## Tổng quan

Database của Mini ERP gồm 15 bảng, chia thành bốn nhóm chính: phân quyền, dữ liệu danh mục, kho hàng và chứng từ giao dịch. Tất cả bảng dùng UUID làm khóa chính, tên bảng/cột theo `snake_case`, thời gian lưu theo UTC và tiền tệ dùng `numeric(18,2)`.

## Nhóm bảng

### Người dùng và phân quyền

- `users`: tài khoản đăng nhập, email là duy nhất.
- `roles`: danh sách vai trò, tên vai trò là duy nhất.
- `user_roles`: bảng nối giữa user và role, dùng khóa chính kép `(user_id, role_id)` để không gán trùng vai trò cho cùng một user.

Đây là quan hệ many-to-many: một user có thể có nhiều role và một role có thể thuộc nhiều user.

### Dữ liệu danh mục

- `customers`: thông tin khách hàng dùng cho đơn bán.
- `suppliers`: thông tin nhà cung cấp dùng cho đơn mua.
- `categories`: nhóm sản phẩm.
- `units`: đơn vị tính của sản phẩm.
- `products`: thông tin sản phẩm, SKU, giá vốn, giá bán, category và unit.

Mỗi product thuộc một category và một unit. Category hoặc unit đang được product sử dụng không bị xóa do foreign key dùng `RESTRICT`. SKU là duy nhất để nhận diện sản phẩm trong nghiệp vụ và tìm kiếm.

Số điện thoại của customer và supplier dùng filtered unique index. Các bản ghi có số điện thoại phải không trùng nhau trong cùng bảng, còn nhiều bản ghi vẫn có thể để `NULL`.

### Kho hàng

- `inventory`: số lượng tồn hiện tại của từng product.
- `stock_transactions`: lịch sử nhập hoặc xuất kho, kèm lý do và tham chiếu chứng từ nếu có.

Product và inventory có quan hệ one-to-one thông qua unique index trên `inventory.product_id`. Constraint `quantity >= 0` ngăn tồn kho âm. Khi product bị xóa, inventory đi kèm được xóa theo `CASCADE`.

Một product có nhiều stock transaction. Số lượng giao dịch phải lớn hơn 0; loại `Import` hoặc `Export` cho biết hướng thay đổi tồn kho. Quan hệ này dùng `RESTRICT` để không xóa product đã có lịch sử giao dịch.

### Đơn mua hàng

- `purchase_orders`: phần đầu đơn mua, liên kết supplier và lưu trạng thái, tổng tiền, thời gian xử lý.
- `purchase_order_items`: các dòng sản phẩm của đơn mua, gồm số lượng, đơn giá và thành tiền.

Một supplier có nhiều purchase order. Một purchase order có nhiều item; khi xóa đơn mua, item được xóa theo `CASCADE`. Product đã xuất hiện trong item không bị xóa do quan hệ dùng `RESTRICT`.

`order_number` là duy nhất. Số lượng item phải lớn hơn 0; đơn giá, thành tiền từng dòng và tổng đơn không được âm.

### Đơn bán hàng và thanh toán

- `sales_orders`: phần đầu đơn bán, liên kết customer, trạng thái đơn và trạng thái thanh toán.
- `sales_order_items`: các dòng sản phẩm bán ra.
- `payments`: các lần thanh toán của một đơn bán.

Một customer có nhiều sales order. Một sales order có nhiều item và nhiều payment. Item được xóa theo đơn bằng `CASCADE`, còn payment dùng `RESTRICT` để tránh mất lịch sử thanh toán ngoài ý muốn.

`order_number` của sales order là duy nhất. Giá bán được lưu trực tiếp ở `sales_order_items.unit_price`, nhờ vậy thay đổi giá hiện tại của product không làm sai dữ liệu đơn hàng cũ. Mỗi payment phải có số tiền lớn hơn 0.

## Quan hệ chính

| Bảng cha | Bảng con | Kiểu quan hệ | Foreign key | Khi xóa |
|---|---|---|---|---|
| `users` | `user_roles` | one-to-many | `user_roles.user_id` | CASCADE |
| `roles` | `user_roles` | one-to-many | `user_roles.role_id` | CASCADE |
| `categories` | `products` | one-to-many | `products.category_id` | RESTRICT |
| `units` | `products` | one-to-many | `products.unit_id` | RESTRICT |
| `products` | `inventory` | one-to-one | `inventory.product_id` | CASCADE |
| `products` | `stock_transactions` | one-to-many | `stock_transactions.product_id` | RESTRICT |
| `suppliers` | `purchase_orders` | one-to-many | `purchase_orders.supplier_id` | RESTRICT |
| `purchase_orders` | `purchase_order_items` | one-to-many | `purchase_order_items.purchase_order_id` | CASCADE |
| `products` | `purchase_order_items` | one-to-many | `purchase_order_items.product_id` | RESTRICT |
| `customers` | `sales_orders` | one-to-many | `sales_orders.customer_id` | RESTRICT |
| `sales_orders` | `sales_order_items` | one-to-many | `sales_order_items.sales_order_id` | CASCADE |
| `products` | `sales_order_items` | one-to-many | `sales_order_items.product_id` | RESTRICT |
| `sales_orders` | `payments` | one-to-many | `payments.sales_order_id` | RESTRICT |

## Khóa và constraint quan trọng

- Primary key: mỗi bảng có khóa chính; riêng `user_roles` dùng khóa chính kép.
- Foreign key: bảo đảm các bản ghi giao dịch luôn tham chiếu đúng master data hoặc chứng từ cha.
- Unique index: áp dụng cho email user, tên role/category/unit, SKU, số đơn và `inventory.product_id`.
- Check constraint: ngăn số lượng không hợp lệ, tồn kho âm và giá trị tiền âm.
- Enum được lưu dạng chuỗi để dữ liệu trong PostgreSQL dễ đọc, ví dụ `Draft`, `Confirmed`, `Import`, `Paid`.

## Index phục vụ truy vấn

Các index cơ bản tập trung vào trường thường dùng để tìm kiếm, lọc hoặc join:

- Tên customer, supplier và product.
- Foreign key category, unit, customer, supplier, product và order.
- Trạng thái đơn mua, đơn bán và thanh toán.
- Thời gian tạo giao dịch kho hoặc đặt đơn.
- Cặp `reference_type`, `reference_id` của stock transaction.

Các index này hỗ trợ các API CRUD, tìm kiếm, phân trang và báo cáo ở những challenge tiếp theo mà không thay đổi ý nghĩa nghiệp vụ của schema hiện tại.

## Luồng nghiệp vụ được hỗ trợ

1. Tạo category, unit và product.
2. Theo dõi số tồn hiện tại trong `inventory` và lưu lịch sử tăng/giảm trong `stock_transactions`.
3. Tạo purchase order từ supplier; các item mô tả sản phẩm nhập và giá mua tại thời điểm đặt hàng.
4. Tạo sales order cho customer; các item giữ giá bán tại thời điểm bán.
5. Ghi một hoặc nhiều payment cho sales order và dùng `payment_status` để theo dõi chưa trả, trả một phần hoặc đã trả.
6. Gán role cho user thông qua `user_roles` để chuẩn bị cho chức năng xác thực và phân quyền.

## Chính sách vòng đời dữ liệu và audit

- Dữ liệu danh mục và tài khoản có cột `is_active` được vô hiệu hóa bằng cách chuyển trạng thái sang inactive thay vì xóa vật lý trong luồng nghiệp vụ thông thường. Cách này giữ nguyên tham chiếu và lịch sử của các chứng từ đã phát sinh.
- Các quy tắc `CASCADE` và `RESTRICT` trong bảng quan hệ là hàng rào toàn vẹn ở mức database. Chúng không thay thế chính sách deactivation của API; thao tác xóa vật lý chỉ dành cho quy trình quản trị dữ liệu được kiểm soát hoặc môi trường phát triển.
- Các chứng từ mua, bán và thanh toán giữ lịch sử bằng trạng thái nghiệp vụ cùng các mốc thời gian, không áp dụng `is_active` như dữ liệu danh mục.
- Các trường actor audit như `created_by`, `updated_by`, `deleted_at` và `deleted_by` chưa được thêm ở Challenge 01 vì hệ thống chưa có authentication và request user context đáng tin cậy. Việc thêm các cột này được hoãn đến challenge xác thực/phân quyền để giá trị được lấy từ danh tính đã xác thực, thay vì nhận từ request hoặc lưu dữ liệu giả.
- `inventory.updated_at_utc` ghi nhận thời điểm tồn kho thay đổi. `updated_by` được hoãn theo cùng nguyên tắc; lịch sử biến động chi tiết tiếp tục được lưu trong `stock_transactions` với lý do và tham chiếu nghiệp vụ.

## Artifact liên quan

- Schema SQL: [`database/init.sql`](../database/init.sql)
- Sample data: [`database/sample_data.sql`](../database/sample_data.sql)
- EF Core migration: [`InitialDatabaseSchema`](../src/VietProDev.MiniERP.Api/Data/Migrations/20260723042249_InitialDatabaseSchema.cs)
- ERD: [`docs/erd.png`](erd.png)
