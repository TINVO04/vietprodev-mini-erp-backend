# VietProDev Mini ERP Backend

Backend cho hệ thống Mini ERP quản lý master data, tồn kho, mua hàng, bán hàng và thanh toán. API chạy trên .NET 8, lưu dữ liệu bằng PostgreSQL và có thể khởi động local hoặc bằng Docker Compose.

Phạm vi chính:

- Customer, Supplier, Category, Unit và Product CRUD với deactivation thay cho xóa vật lý.
- Nhập/xuất kho và lịch sử StockTransaction.
- Purchase Order, Sales Order và Payment với transaction, rollback và kiểm soát concurrency trên PostgreSQL.
- Register, Login, Profile, JWT Bearer và role-based authorization.
- Search, filter, pagination, revenue report, low-stock report, CSV export và Daily Summary background job.
- Unified API response, FluentValidation, global exception handling và structured logging.
- Swagger/OpenAPI, health endpoint, xUnit tests và GitHub Actions CI.
- Docker image multi-stage chạy non-root và Docker Compose stack gồm API cùng PostgreSQL.

## Công nghệ

- C# 12, .NET 8 và ASP.NET Core Web API.
- PostgreSQL 16, Entity Framework Core 8 và Npgsql.
- JWT Bearer Authentication và ASP.NET Core Authorization.
- FluentValidation, Swagger/Swashbuckle và xUnit.
- Docker, Docker Compose và GitHub Actions.

## Chạy local

Yêu cầu:

- .NET SDK theo [`global.json`](global.json).
- PostgreSQL chạy ở máy local.
- Database tên `vietprodev_mini_erp`.

Lưu connection string và JWT configuration bằng User Secrets, không ghi database password hoặc JWT signing key vào `appsettings.json`:

```powershell
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=vietprodev_mini_erp;Username=postgres;Password=YOUR_POSTGRES_PASSWORD" --project src/VietProDev.MiniERP.Api/VietProDev.MiniERP.Api.csproj
dotnet user-secrets set "Jwt:Issuer" "VietProDev.MiniERP.Api" --project src/VietProDev.MiniERP.Api/VietProDev.MiniERP.Api.csproj
dotnet user-secrets set "Jwt:Audience" "VietProDev.MiniERP.Client" --project src/VietProDev.MiniERP.Api/VietProDev.MiniERP.Api.csproj
dotnet user-secrets set "Jwt:SigningKey" "REPLACE_WITH_A_RANDOM_SECRET_AT_LEAST_32_CHARACTERS" --project src/VietProDev.MiniERP.Api/VietProDev.MiniERP.Api.csproj
dotnet user-secrets set "Jwt:ExpirationMinutes" "60" --project src/VietProDev.MiniERP.Api/VietProDev.MiniERP.Api.csproj
```

`Jwt:SigningKey` ở trên chỉ là placeholder hướng dẫn. Khi chạy thật, thay bằng secret ngẫu nhiên có ít nhất 32 byte UTF-8 và không đưa giá trị đó vào source code, tài liệu, log hoặc Git. `Jwt:ExpirationMinutes` phải nằm trong khoảng 1–1440 phút để tránh token có thời hạn vô hạn hoặc quá dài ngoài ý muốn.

Restore dependency và áp dụng EF Core migrations vào database local:

```powershell
dotnet tool restore
dotnet restore VietProDev.MiniERP.sln
dotnet ef database update --project src/VietProDev.MiniERP.Api/VietProDev.MiniERP.Api.csproj --startup-project src/VietProDev.MiniERP.Api/VietProDev.MiniERP.Api.csproj
```

[`database/sample_data.sql`](database/sample_data.sql) là dữ liệu demo idempotent và không bắt buộc để API khởi động. Có thể chạy script này bằng PostgreSQL client sau khi migrations hoàn tất nếu cần dữ liệu mẫu.

Build và test:

```powershell
dotnet build VietProDev.MiniERP.sln --configuration Release --no-restore
dotnet test VietProDev.MiniERP.sln --configuration Release --no-build
```

Chạy API:

```powershell
dotnet run --project src/VietProDev.MiniERP.Api/VietProDev.MiniERP.Api.csproj
```

Mặc định API chạy tại `http://localhost:5087`.

## Chạy bằng Docker

Yêu cầu:

- Docker Desktop hoặc Docker Engine đang chạy.
- Docker Compose standalone. Repository đã được kiểm tra với `docker-compose v5.1.0`; nếu máy chỉ có Compose plugin, có thể thay `docker-compose` bằng `docker compose` trong các lệnh dưới đây.

Tạo file cấu hình local từ template:

```powershell
Copy-Item .env.example .env
notepad .env
```

Trong `.env`, phải đặt giá trị ngẫu nhiên riêng cho `POSTGRES_PASSWORD` và `JWT_SIGNING_KEY`. JWT signing key cần có ít nhất 32 byte UTF-8. Không commit `.env`, password, signing key hoặc access token.

Kiểm tra cấu hình, build image và chạy stack:

```powershell
docker-compose config
docker-compose build
docker-compose up --detach --wait
docker-compose ps
```

Compose chạy API trong environment `Production`, bật Swagger bằng `SWAGGER_ENABLED=true` và chỉ start API sau khi PostgreSQL healthy. Các URL mặc định:

- Health API: `http://localhost:5088/api/health`
- Swagger UI: `http://localhost:5088/swagger/index.html`
- OpenAPI JSON: `http://localhost:5088/swagger/v1/swagger.json`

Xem log API hoặc toàn stack:

```powershell
docker-compose logs --follow api
docker-compose logs
```

Dừng và xóa container/network nhưng giữ dữ liệu PostgreSQL:

```powershell
docker-compose down
```

PostgreSQL dùng named volume `vietprodev-mini-erp_postgres-data` và không publish port database ra host. Hai script [`database/init.sql`](database/init.sql) và [`database/sample_data.sql`](database/sample_data.sql) chỉ chạy khi volume PostgreSQL được tạo mới và còn rỗng. Muốn xóa dữ liệu, tạo lại schema và nạp lại sample data từ đầu:

```powershell
docker-compose down --volumes
docker-compose up --detach --wait
```

Lệnh reset volume xóa toàn bộ dữ liệu PostgreSQL của Compose project này. Chỉ chạy khi không cần giữ dữ liệu hiện tại.

## Swagger

Khi chạy API local:

- Swagger UI: `http://localhost:5087/swagger/index.html`
- OpenAPI JSON: `http://localhost:5087/swagger/v1/swagger.json`

Để gọi endpoint cần đăng nhập trong Swagger:

1. Gọi `POST /api/auth/register` để tạo user hoặc dùng user active đã có.
2. Gọi `POST /api/auth/login` và copy giá trị `data.accessToken` trong response.
3. Nhấn nút **Authorize** ở đầu trang Swagger.
4. Dán access token vào ô Bearer authentication, không thêm chữ `Bearer` vì Swagger tự tạo đúng header.
5. Gọi `GET /api/auth/profile`.

Không đưa access token thật vào README, issue, Pull Request, log hoặc screenshot công khai. Access token là thông tin xác thực tạm thời và phải được bảo vệ tương tự mật khẩu trong thời gian còn hiệu lực. Swagger chỉ đánh dấu Bearer security trên endpoint có `[Authorize]`; Register/Login vẫn là endpoint anonymous.

## Auth API

```text
POST /api/auth/register
POST /api/auth/login
GET  /api/auth/profile    Bearer token required
```

Ví dụ đăng ký:

```json
{
  "email": "new.user@example.com",
  "password": "ChangeThisExamplePassword123!"
}
```

Email được trim và chuẩn hóa về chữ thường trước khi lưu. Email phải duy nhất; hai request đăng ký đồng thời cùng email vẫn được bảo vệ bởi unique constraint trong PostgreSQL.

Ứng dụng không lưu password gốc. Password được biến đổi một chiều thành `password_hash` bằng ASP.NET Core Identity password hasher. Khi login, hệ thống kiểm tra password được gửi vào có khớp hash hay không; hệ thống không giải mã hash để lấy lại password cũ.

Ví dụ login:

```json
{
  "email": "new.user@example.com",
  "password": "ChangeThisExamplePassword123!"
}
```

Response login trả `data.accessToken`, `data.tokenType` và `data.expiresAtUtc`. Tài liệu cố ý không chứa JWT mẫu vì token thật không nên được commit hoặc chia sẻ. Nếu ASP.NET Core phát hiện password hash cũ cần nâng cấp, login thành công sẽ tự tạo hash mới và lưu lại mà không thay đổi password người dùng.

Gọi profile ngoài Swagger:

```http
GET /api/auth/profile
Authorization: Bearer YOUR_ACCESS_TOKEN
```

Profile lấy user ID từ JWT đã được xác minh, sau đó đọc lại database và chỉ trả user đang active. Request không có token, token sai chữ ký, token hết hạn hoặc user đã inactive trả HTTP 401 theo unified API response. Password và password hash không xuất hiện trong response đăng ký, login hoặc profile.

## Role và Permission

Hệ thống dùng JWT role claims và ASP.NET Core authorization policies với bốn role canonical trong database:

- `ADMIN`: toàn quyền, bao gồm xem danh sách role và gán role cho user.
- `MANAGER`: đọc master data, xem order/payment/report và confirm/cancel order.
- `STAFF`: đọc master data/order, tạo Sales Order/Purchase Order, nhập/xuất kho và xem tồn kho.
- `ACCOUNTANT`: đọc master data/order, xem và tạo Payment, đồng thời được phép xem report.

Hai API quản trị role chỉ dành cho `ADMIN`:

```text
GET  /api/roles
POST /api/users/{id}/roles
```

Payload gán role dùng `roleId` lấy từ `GET /api/roles`:

```json
{
  "roleId": "10000000-0000-0000-0000-000000000003"
}
```

User đích phải tồn tại và đang active; role phải là một trong bốn role canonical. Gán lại cùng role là idempotent và không tạo duplicate row. Sau khi role được gán, access token cũ không tự thay đổi: user phải login lại để nhận JWT mới chứa role claim mới.

| Nhóm API | Đọc | Tạo/cập nhật nghiệp vụ | Duyệt/quản trị |
| --- | --- | --- | --- |
| Role/User Role | `ADMIN` | `ADMIN` | `ADMIN` |
| Sales/Purchase Order | `ADMIN`, `MANAGER`, `STAFF`, `ACCOUNTANT` | `ADMIN`, `STAFF` | Confirm/cancel: `ADMIN`, `MANAGER` |
| Inventory | `ADMIN`, `MANAGER`, `STAFF` | Import/export: `ADMIN`, `STAFF` | — |
| Payment | `ADMIN`, `MANAGER`, `ACCOUNTANT` | Create: `ADMIN`, `ACCOUNTANT` | — |
| Customer/Supplier/Product/Category/Unit | Cả bốn role | `ADMIN`, `MANAGER` | `ADMIN`, `MANAGER` |
| Report/Export | `ADMIN`, `MANAGER`, `ACCOUNTANT` | — | — |
| Daily Summary Job | — | — | Manual run: `ADMIN` |

Phân biệt lỗi authorization:

- HTTP 401: không có token, token sai chữ ký, hết hạn hoặc không còn hợp lệ.
- HTTP 403: token hợp lệ nhưng user không có role được policy yêu cầu.

Register/login và health endpoint vẫn public; profile chỉ yêu cầu user đã xác thực.

## Customer API

```text
POST   /api/customers
GET    /api/customers
GET    /api/customers/{id}
PUT    /api/customers/{id}
DELETE /api/customers/{id}
```

Customer name là bắt buộc, email phải hợp lệ nếu có và phone không được trùng với Customer khác. Email được trim và chuẩn hóa về chữ thường khi tạo/cập nhật. Customer đã phát sinh sales order không thể bị deactivate.

DELETE thực hiện deactivation (soft delete) bằng cách đặt `IsActive = false`, không xóa vật lý. Customer inactive không xuất hiện trong API list/detail, không thể cập nhật hoặc deactivate lại. Phone của Customer inactive vẫn được giữ và không thể tái sử dụng nhằm bảo toàn định danh và dữ liệu lịch sử.

## Supplier API

```text
POST   /api/suppliers
GET    /api/suppliers
GET    /api/suppliers/{id}
PUT    /api/suppliers/{id}
DELETE /api/suppliers/{id}
```

Supplier name là bắt buộc, email phải hợp lệ nếu có và phone không được trùng với Supplier khác. Email được trim và chuẩn hóa về chữ thường khi tạo/cập nhật. Supplier đã phát sinh purchase order không thể bị deactivate.

DELETE thực hiện deactivation (soft delete) bằng cách đặt `IsActive = false`, không xóa vật lý. Supplier inactive không xuất hiện trong API list/detail, không thể cập nhật hoặc deactivate lại. Phone của Supplier inactive vẫn được giữ và không thể tái sử dụng nhằm bảo toàn định danh và dữ liệu lịch sử.

Customer và Supplier được phép sử dụng cùng một phone vì uniqueness được áp dụng riêng trong từng nhóm dữ liệu.

## Category API

```text
POST   /api/categories
GET    /api/categories
GET    /api/categories/{id}
PUT    /api/categories/{id}
DELETE /api/categories/{id}
```

Category name là bắt buộc và duy nhất. DELETE thực hiện deactivation (soft delete); Category inactive bị ẩn khỏi list/detail và tên của record inactive không được tái sử dụng. Category đã được bất kỳ Product nào tham chiếu, kể cả Product inactive, không thể bị deactivate để bảo toàn dữ liệu lịch sử.

## Unit API

```text
POST   /api/units
GET    /api/units
GET    /api/units/{id}
PUT    /api/units/{id}
DELETE /api/units/{id}
```

Unit name là bắt buộc và duy nhất; symbol là tùy chọn. DELETE thực hiện deactivation (soft delete); Unit inactive bị ẩn khỏi list/detail và tên của record inactive không được tái sử dụng. Unit đã được bất kỳ Product nào tham chiếu, kể cả Product inactive, không thể bị deactivate.

## Product API

```text
POST   /api/products
GET    /api/products
GET    /api/products/{id}
PUT    /api/products/{id}
DELETE /api/products/{id}
```

Product name và SKU là bắt buộc; cost price và selling price phải phù hợp `numeric(18,2)`: không âm, tối đa 2 chữ số thập phân và không vượt `9,999,999,999,999,999.99`. SKU là duy nhất và không được tái sử dụng sau khi Product bị deactivate. Category và Unit phải tồn tại và đang active khi tạo hoặc cập nhật Product.

Product create/update chạy trong transaction và khóa row Category rồi Unit bằng PostgreSQL `FOR UPDATE` trước khi kiểm tra trạng thái active. Category/Unit deactivation khóa cùng row trước khi kiểm tra Product đang tham chiếu, ngăn race condition tạo Product đồng thời với deactivation master data.

Product response bao gồm `CategoryId`, `CategoryName`, `UnitId`, `UnitName` và `UnitSymbol`. Các truy vấn list/detail projection trực tiếp sang response DTO để tải thông tin liên quan trong cùng truy vấn và tránh N+1 query.

DELETE Product chỉ thực hiện deactivation (soft delete) bằng cách đặt `IsActive = false`, không xóa vật lý. Product inactive bị ẩn khỏi list/detail và không thể cập nhật hoặc deactivate lại. Product vẫn được phép deactivate khi đã có inventory, purchase order item, sales order item hoặc stock transaction vì các bản ghi và khóa ngoại lịch sử được giữ nguyên; các nghiệp vụ mới chỉ sử dụng Product active.

Product và Customer list hỗ trợ search/pagination; Product còn hỗ trợ lọc theo Category. Sales Order và Purchase Order list hỗ trợ lọc theo status, khoảng ngày và pagination. Các collection dùng chung pagination metadata để giữ response contract nhất quán.

## Inventory API

```text
POST /api/inventory/import
POST /api/inventory/export
GET  /api/inventory/products/{productId}
GET  /api/inventory/transactions
```

Mỗi request nhập hoặc xuất kho yêu cầu `ProductId`, `Quantity` phù hợp PostgreSQL `numeric(18,3)`: lớn hơn 0, tối đa 3 chữ số thập phân và không vượt `999,999,999,999,999.999`; `Reason` phải rõ ràng. Product chưa có Inventory được xem là tồn kho bằng 0 khi đọc; lần import đầu tiên sẽ tạo Inventory, còn export sẽ bị từ chối.

Mỗi lần nhập/xuất bắt đầu database transaction, khóa Product row bằng PostgreSQL `FOR UPDATE` rồi kiểm tra Product vẫn active trước khi cập nhật Inventory. Product deactivation và Product update cũng khóa cùng row, ngăn import/export hoàn tất đồng thời với deactivation. Giao dịch thành công cập nhật Inventory và tạo đúng một StockTransaction với `ReferenceType = MANUAL`, `ReferenceId = null` trong cùng transaction. Export dùng atomic conditional update (`quantity >= requested quantity`) để ngăn tồn kho âm và bảo vệ khi có nhiều request xuất đồng thời. Request thiếu tồn trả HTTP 409 và không tạo lịch sử giao dịch.

Lịch sử kho được sắp xếp mới nhất trước và projection trực tiếp kèm tên/SKU Product trong một truy vấn để tránh N+1.

Ví dụ nhập kho:

```json
{
  "productId": "70000000-0000-0000-0000-000000000001",
  "quantity": 10.500,
  "reason": "Opening inventory balance"
}
```

## Purchase Order API

```text
POST /api/purchase-orders
GET  /api/purchase-orders
GET  /api/purchase-orders/{id}
POST /api/purchase-orders/{id}/confirm
POST /api/purchase-orders/{id}/cancel
```

Purchase Order là phiếu ghi nhận doanh nghiệp dự định nhập những sản phẩm nào từ một Supplier. Client chỉ gửi `supplierId`, danh sách `productId`, `quantity` và `unitPrice`; backend tự sinh `orderNumber`, tính `lineTotal` cho từng dòng và `totalAmount` cho toàn phiếu. Supplier và Product phải tồn tại, đang active; mỗi Product chỉ được xuất hiện một lần trong cùng request.

Ví dụ tạo Purchase Order:

```json
{
  "supplierId": "60000000-0000-0000-0000-000000000001",
  "items": [
    {
      "productId": "70000000-0000-0000-0000-000000000001",
      "quantity": 2.500,
      "unitPrice": 15.00
    },
    {
      "productId": "70000000-0000-0000-0000-000000000002",
      "quantity": 3.000,
      "unitPrice": 10.00
    }
  ]
}
```

### Vòng đời trạng thái

```text
Draft ──confirm──> Confirmed
  └─────cancel───> Cancelled
```

- `Draft` giống phiếu nháp: dữ liệu đã được lưu nhưng chưa cộng hàng vào kho và chưa ghi StockTransaction.
- `Confirm` giống thao tác chốt nhập hàng: hệ thống cộng tồn kho cho mọi item, ghi một StockTransaction `Import` cho mỗi item với `ReferenceType = PURCHASE_ORDER`, rồi chuyển phiếu sang `Confirmed`.
- `Cancel` chỉ hủy phiếu đang `Draft`, chuyển trạng thái sang `Cancelled` và không thay đổi tồn kho.
- Phiếu `Confirmed` hoặc `Cancelled` không thể confirm/cancel lại; API trả HTTP 409. Phiếu không tồn tại trả HTTP 404.

Confirm chạy trong một database transaction. Có thể hiểu transaction như một gói thay đổi: cập nhật toàn bộ Inventory, tạo các StockTransaction và đổi trạng thái Purchase Order phải cùng thành công; nếu một bước lỗi thì toàn bộ gói được rollback, không để dữ liệu hoàn thành một nửa.

Trên PostgreSQL, service khóa Purchase Order và các Product liên quan bằng `FOR UPDATE`, khóa Product theo thứ tự ổn định và dùng một batched lock query. Cơ chế này ngăn hai request cùng confirm một phiếu làm tăng kho hai lần, đồng thời giảm nguy cơ deadlock khi hai phiếu có Product giao nhau. Order number có unique index `ux_purchase_orders_order_number`; định dạng backend hiện tại là `PO-yyyyMMdd-{GUID}`.

### Kiểm tra bằng Swagger

Sau khi chạy API và mở Swagger UI, kiểm tra theo thứ tự:

1. Dùng API Supplier/Product để lấy một Supplier active và các Product active.
2. Gọi `POST /api/purchase-orders`; xác minh HTTP 201, trạng thái `Draft`, items và totals do backend tính.
3. Gọi `GET /api/purchase-orders` và `GET /api/purchase-orders/{id}`; xác minh HTTP 200 và dữ liệu supplier/items/products.
4. Gọi `POST /api/purchase-orders/{id}/confirm`; xác minh trạng thái `Confirmed`, sau đó đọc Inventory và StockTransaction để kiểm tra quantity/reference.
5. Tạo phiếu Draft khác rồi gọi `POST /api/purchase-orders/{id}/cancel`; xác minh trạng thái `Cancelled` và Inventory không đổi.
6. Gọi lại confirm/cancel trên phiếu không còn Draft; xác minh HTTP 409 theo unified response.

Chỉ dùng dữ liệu thử riêng khi kiểm tra thủ công. Không đưa connection string, database password, JWT, access token hoặc ảnh chụp chứa thông tin nhạy cảm vào README, issue hay Pull Request.

## Sales Order API

```text
POST /api/sales-orders
GET  /api/sales-orders
GET  /api/sales-orders/{id}
POST /api/sales-orders/{id}/confirm
POST /api/sales-orders/{id}/cancel
```

Tất cả Sales Order endpoints yêu cầu JWT Bearer token hợp lệ. `ADMIN` và `STAFF` được tạo order; cả bốn role được xem danh sách/chi tiết; chỉ `ADMIN` hoặc `MANAGER` được confirm/cancel. Request không có token hoặc token không hợp lệ trả HTTP 401; token hợp lệ nhưng không đúng role trả HTTP 403 theo unified API response.

Sales Order là đơn ghi nhận doanh nghiệp dự định bán những sản phẩm nào cho một Customer. Client chỉ gửi `customerId`, danh sách `productId` và `quantity`; backend lấy `sellingPrice` hiện tại làm giá bán snapshot, tự sinh `orderNumber`, tính `lineTotal` cho từng dòng và `totalAmount` cho toàn đơn. Customer và Product phải tồn tại, đang active; mỗi Product chỉ được xuất hiện một lần và tồn kho phải đủ ngay khi tạo đơn.

Ví dụ tạo Sales Order:

```json
{
  "customerId": "50000000-0000-0000-0000-000000000001",
  "items": [
    {
      "productId": "70000000-0000-0000-0000-000000000001",
      "quantity": 2.500
    },
    {
      "productId": "70000000-0000-0000-0000-000000000002",
      "quantity": 3.000
    }
  ]
}
```

### Vòng đời trạng thái

```text
Draft ──confirm──> Confirmed
  └─────cancel───> Cancelled
```

- `Draft` là đơn đã lưu nhưng chưa trừ hàng khỏi kho và chưa ghi StockTransaction; trạng thái thanh toán ban đầu là `Unpaid`.
- `Confirm` chốt xuất hàng: hệ thống trừ tồn kho cho mọi item, ghi một StockTransaction `Export` cho mỗi item với `ReferenceType = SALES_ORDER`, rồi chuyển đơn sang `Confirmed`.
- `Cancel` chỉ hủy đơn đang `Draft`, chuyển trạng thái sang `Cancelled` và không thay đổi tồn kho.
- Đơn `Confirmed` hoặc `Cancelled` không thể confirm/cancel lại; API trả HTTP 409. Đơn không tồn tại trả HTTP 404.

Confirm chạy trong một database transaction. Cập nhật toàn bộ Inventory, tạo các StockTransaction và đổi trạng thái Sales Order phải cùng thành công; nếu một bước lỗi thì toàn bộ thay đổi được rollback. Trên PostgreSQL, service khóa Sales Order và các Product liên quan bằng `FOR UPDATE`, khóa Product theo thứ tự ổn định và dùng một batched lock query. Cơ chế này ngăn hai request cùng confirm một đơn làm trừ kho hai lần và giảm nguy cơ deadlock khi hai đơn có Product giao nhau. Order number có unique index `ux_sales_orders_order_number`; định dạng backend hiện tại là `SO-yyyyMMdd-{GUID}`.

### Kiểm tra bằng Swagger

Sau khi chạy API và mở Swagger UI, kiểm tra theo thứ tự:

1. Gọi một Sales Order endpoint khi chưa Authorize; xác minh HTTP 401 theo unified response.
2. Register/Login một user thử, nhấn **Authorize** và nhập access token như hướng dẫn JWT ở trên.
3. Dùng API Customer, Product và Inventory để chuẩn bị một Customer active, các Product active và đủ tồn kho.
4. Gọi `POST /api/sales-orders`; xác minh HTTP 201, trạng thái `Draft`, `Unpaid`, items dùng selling price từ backend, totals được tính đúng và Inventory chưa thay đổi.
5. Gọi `GET /api/sales-orders` và `GET /api/sales-orders/{id}`; xác minh HTTP 200 và dữ liệu customer/items/products.
6. Gọi `POST /api/sales-orders/{id}/confirm`; xác minh trạng thái `Confirmed`, Inventory giảm đúng quantity và mỗi item có một StockTransaction `Export` tham chiếu Sales Order.
7. Tạo đơn Draft khác rồi gọi `POST /api/sales-orders/{id}/cancel`; xác minh trạng thái `Cancelled`, Inventory và StockTransaction không đổi.
8. Gọi lại confirm/cancel trên đơn không còn Draft; xác minh HTTP 409 theo unified response.

Chỉ dùng dữ liệu thử riêng khi kiểm tra thủ công. Không đưa connection string, database password, JWT, access token hoặc ảnh chụp chứa thông tin nhạy cảm vào README, issue hay Pull Request.

## Payment API

```text
POST /api/sales-orders/{salesOrderId}/payments
GET  /api/sales-orders/{salesOrderId}/payments
GET  /api/sales-orders/{salesOrderId}/payments/{paymentId}
```

Cả ba Payment endpoints yêu cầu JWT Bearer token hợp lệ. `ADMIN` hoặc `ACCOUNTANT` được tạo Payment; `ADMIN`, `MANAGER` hoặc `ACCOUNTANT` được xem Payment. Request không có token hoặc token không hợp lệ trả HTTP 401; token hợp lệ nhưng không đúng role trả HTTP 403 theo unified API response.

Payment ghi nhận số tiền Customer đã thanh toán cho một Sales Order. Chỉ Sales Order ở trạng thái `Confirmed` mới được nhận thanh toán. Một order `Draft`, `Cancelled`, đã `Paid` hoặc không tồn tại sẽ bị từ chối; tổng các Payment không được vượt `totalAmount` của order.

Ví dụ tạo Payment qua chuyển khoản ngân hàng:

```json
{
  "amount": 40.00,
  "method": 2,
  "referenceNumber": "BANK-20260730-001",
  "note": "First installment"
}
```

`amount` phải lớn hơn 0 và phù hợp PostgreSQL `numeric(18,2)`. `method` dùng các giá trị `1 = Cash`, `2 = BankTransfer`, `3 = Other`. `referenceNumber` là tùy chọn, tối đa 100 ký tự; `note` là tùy chọn, tối đa 500 ký tự. Backend trim hai chuỗi tùy chọn và chuyển chuỗi rỗng hoặc chỉ có khoảng trắng thành `null`. Payment ID, Sales Order ID và timestamps do backend gán.

POST thành công trả HTTP 201, header `Location` trỏ đến canonical Payment resource `/api/sales-orders/{salesOrderId}/payments/{paymentId}`, và body dùng unified response:

```json
{
  "success": true,
  "message": "Payment created successfully.",
  "data": {
    "id": "90000000-0000-0000-0000-000000000001",
    "salesOrderId": "80000000-0000-0000-0000-000000000001",
    "amount": 40.00,
    "method": 2,
    "referenceNumber": "BANK-20260730-001",
    "note": "First installment",
    "paidAtUtc": "2026-07-30T03:30:00+00:00",
    "createdAtUtc": "2026-07-30T03:30:00+00:00"
  },
  "errors": null
}
```

GET collection trả HTTP 200 và danh sách Payment của order theo thứ tự ổn định từ cũ đến mới: `paidAtUtc`, `createdAtUtc`, rồi `id`. GET theo `paymentId` trả một Payment thuộc đúng Sales Order; Payment không tồn tại hoặc thuộc Sales Order khác trả HTTP 404. Order tồn tại nhưng chưa có Payment trả danh sách rỗng; order không tồn tại trả HTTP 404.

### Vòng đời thanh toán

```text
Unpaid ──payment nhỏ hơn totalAmount──> Partial
Unpaid ──payment bằng totalAmount─────> Paid
Partial ──payment còn thiếu một phần──> Partial
Partial ──payment đủ phần còn lại─────> Paid
```

Payment không thay đổi trạng thái nghiệp vụ `Draft`, `Confirmed`, `Cancelled` của Sales Order. Phạm vi hiện tại không hỗ trợ sửa/xóa Payment, refund, external payment gateway, webhook hoặc accounting ledger; vì vậy trạng thái thanh toán chỉ tiến từ `Unpaid` đến `Partial` rồi `Paid`.

### Transaction, rollback và concurrency

Mỗi POST Payment trên PostgreSQL chạy trong một database transaction:

1. Bắt đầu transaction và khóa đúng Sales Order row bằng `SELECT ... FOR UPDATE`.
2. Đọc lại trạng thái order và tổng các Payment đã lưu sau khi lấy được lock.
3. Từ chối order không còn hợp lệ hoặc khoản thanh toán làm tổng tiền vượt `totalAmount`.
4. Tạo Payment và cập nhật `SalesOrder.PaymentStatus` trong cùng một lần save.
5. Commit chỉ khi toàn bộ thay đổi thành công; mọi exception trước commit đều rollback cả Payment lẫn PaymentStatus.

PostgreSQL integration test chèn một lỗi có chủ đích sau khi database save nhưng trước transaction commit. Sau rollback, test đọc lại bằng DbContext độc lập và xác minh không có Payment mới, đồng thời PaymentStatus vẫn là `Unpaid`. Đây là evidence rằng hệ thống không để lại trạng thái hoàn thành một nửa.

Row lock serialize các request cùng thanh toán cho một Sales Order. Nếu hai request đồng thời đều trả 60 cho order total 100, chỉ một request được commit và request còn lại nhận HTTP 409 sau khi tính lại số dư. Nếu order đã trả 60 và hai request đồng thời đều trả 40, chỉ một request hoàn tất order thành `Paid`; request còn lại bị từ chối và không tạo Payment thừa. Các Sales Order khác nhau vẫn có thể được xử lý độc lập.

### Kiểm tra bằng Swagger

1. Gọi POST, GET collection hoặc GET-by-id Payment khi chưa Authorize; xác minh HTTP 401 theo unified response.
2. Register/Login một user thử, nhấn **Authorize** và nhập access token như hướng dẫn JWT ở trên.
3. Tạo Sales Order, chuẩn bị đủ Inventory rồi confirm order.
4. Gọi POST Payment với số tiền nhỏ hơn `totalAmount`; xác minh HTTP 201, header `Location` trỏ đúng Payment vừa tạo và Sales Order chuyển từ `Unpaid` sang `Partial`.
5. Gọi GET collection; xác minh khoản thanh toán vừa tạo xuất hiện đúng amount, method, reference và timestamps.
6. Gọi canonical URL trong header `Location`; xác minh GET-by-id trả đúng Payment. Thử Payment ID không tồn tại hoặc ghép Payment với Sales Order khác; xác minh HTTP 404.
7. Gọi POST Payment với đúng số dư còn lại; xác minh Sales Order chuyển sang `Paid`.
8. Thử thanh toán thêm, thanh toán vượt số dư hoặc thanh toán cho order Draft/Cancelled; xác minh HTTP 409 theo unified response.
9. Dùng Sales Order ID không tồn tại; xác minh POST và GET đều trả HTTP 404.

Chỉ dùng reference/note giả khi kiểm tra thủ công. Không đưa dữ liệu giao dịch thật, connection string, database password, JWT hoặc access token vào README, issue, Pull Request, log hay screenshot công khai.

## Transaction handling

Các nghiệp vụ thay đổi tồn kho, confirm Purchase/Sales Order và tạo Payment dùng database transaction. Inventory, StockTransaction, trạng thái order và Payment chỉ được commit khi toàn bộ bước liên quan thành công; exception trước commit làm rollback toàn bộ thay đổi.

Trên PostgreSQL, service dùng `FOR UPDATE`, thứ tự khóa Product ổn định, batched locking, conditional updates và unique constraints để ngăn double-confirm, tồn kho âm, overpayment và duplicate dữ liệu trong các request đồng thời. Automated PostgreSQL tests kiểm tra rollback bằng DbContext độc lập và các race condition chính. Chi tiết từng flow nằm trong các mục Inventory, Purchase Order, Sales Order và Payment ở trên.

## Search, filter và pagination

Bốn collection endpoints hỗ trợ database-side filtering và pagination:

```http
GET /api/products?search=laptop&categoryId=00000000-0000-0000-0000-000000000000&page=1&limit=20
GET /api/customers?search=example&page=1&limit=20
GET /api/sales-orders?status=Confirmed&fromDate=2026-07-01T00:00:00Z&toDate=2026-07-31T23:59:59Z&page=1&limit=20
GET /api/purchase-orders?status=Confirmed&fromDate=2026-07-01T00:00:00Z&toDate=2026-07-31T23:59:59Z&page=1&limit=20
```

`page` mặc định là `1`, `limit` mặc định là `20` và giới hạn từ `1` đến `100`. Product chỉ trả dữ liệu active, hỗ trợ tìm không phân biệt hoa thường theo Name/Sku và lọc `categoryId`. Customer chỉ trả dữ liệu active, hỗ trợ tìm theo Name/Email/Phone. Sales Order và Purchase Order hỗ trợ nullable enum `status` cùng inclusive `fromDate`/`toDate`; `fromDate` không được lớn hơn `toDate`. Sales Order endpoints vẫn yêu cầu JWT.

Response collection nằm trong unified `ApiResponse<T>` và có dạng:

```json
{
  "success": true,
  "message": "Products retrieved successfully.",
  "data": {
    "items": [],
    "page": 1,
    "limit": 20,
    "totalItems": 0,
    "totalPages": 0,
    "hasPreviousPage": false,
    "hasNextPage": false
  },
  "errors": null
}
```

Các query dùng `Count`, stable ordering, `Skip`/`Take` và DTO projection trực tiếp trên database. PostgreSQL bật extension `pg_trgm`; Product/Customer có partial GIN trigram indexes cho substring search và partial B-tree indexes cho active stable ordering. Sales/Purchase Order có composite descending indexes cho status/date/id filter-sort shape. Migration tương ứng là [`20260730115213_AddSearchFilterPaginationIndexes.cs`](src/VietProDev.MiniERP.Api/Data/Migrations/20260730115213_AddSearchFilterPaginationIndexes.cs).

## Report, export và background job

Hệ thống cung cấp ba API báo cáo/xuất dữ liệu và một API chạy job thủ công:

```http
GET  /api/reports/revenue?fromDate=2026-07-01&toDate=2026-07-31
GET  /api/reports/inventory-low-stock
GET  /api/reports/sales/export
POST /api/jobs/daily-summary/run
```

Ba report endpoints yêu cầu JWT role `ADMIN`, `MANAGER` hoặc `ACCOUNTANT`. API chạy Daily Summary thủ công chỉ cho phép `ADMIN`. Các lỗi 401/403 vẫn dùng unified JSON response; riêng sales export thành công trả file CSV trực tiếp.

### Revenue report

Revenue được tính từ các Payment thực tế theo `Payment.Amount` và `Payment.PaidAtUtc`, không dùng `SalesOrder.TotalAmount`. `fromDate` và `toDate` là ngày UTC bắt buộc, inclusive theo ngày; backend chuyển thành khoảng nửa mở `[fromDate 00:00:00Z, toDate + 1 ngày 00:00:00Z)`. Khoảng ngày không được đảo chiều và tối đa 366 ngày.

Response gồm tổng revenue, số Payment, số Sales Order khác nhau đã được thanh toán và danh sách từng ngày. Ngày không có Payment vẫn xuất hiện với các chỉ số bằng 0. Một Sales Order có Payment ở nhiều ngày chỉ được tính một lần trong `paidSalesOrderCount` toàn khoảng.

### Low-stock report

Low-stock report chỉ trả Product đang active có tồn kho nhỏ hơn hoặc bằng ngưỡng cấu hình. Product chưa có Inventory row được xem là quantity `0`. Ngưỡng mặc định là `10`, dùng tối đa ba chữ số thập phân và có thể cấu hình trong [`appsettings.json`](src/VietProDev.MiniERP.Api/appsettings.json):

```json
{
  "Reports": {
    "LowStockThreshold": 10
  }
}
```

Kết quả được sắp xếp ổn định theo quantity tăng dần, sau đó SKU và Product ID.

### Sales CSV export

Sales export bao gồm mọi Sales Order ở trạng thái Draft, Confirmed hoặc Cancelled, sắp xếp theo `OrderedAtUtc` rồi ID. File dùng UTF-8 BOM, CRLF và RFC 4180 escaping với các cột:

```text
OrderNumber,CustomerName,Status,PaymentStatus,TotalAmount,OrderedAtUtc,ConfirmedAtUtc,CancelledAtUtc
```

Số tiền dùng invariant format hai chữ số thập phân; timestamp dùng UTC ISO 8601 round-trip format. Response có content type `text/csv; charset=utf-8` và tên file `sales-report-yyyy-MM-dd.csv`.

### Daily Summary background job

Daily Summary lưu một snapshot gồm revenue, Payment count, confirmed Sales Order count và active low-stock Product count. Job mặc định chạy lúc `01:00:00` UTC mỗi ngày và tổng hợp **ngày UTC trước đó**:

```json
{
  "Jobs": {
    "DailySummary": {
      "Enabled": true,
      "RunAtUtc": "01:00:00"
    }
  }
}
```

Có thể đặt `Enabled` thành `false` để tắt scheduler hoặc đổi `RunAtUtc` sang một thời điểm hợp lệ trong ngày UTC. Hosted service tạo DI scope riêng cho mỗi lần chạy và hỗ trợ shutdown cancellation.

Mỗi ngày chỉ có một row trong bảng `daily_summaries`, được bảo vệ bằng unique index `ux_daily_summaries_summary_date`. Chạy lại cùng ngày sẽ cập nhật row hiện có thay vì tạo duplicate. Manual endpoint dùng cùng runner với scheduler và cũng tổng hợp ngày UTC trước đó.

Runner ghi structured information log khi bắt đầu/thành công. Exception nghiệp vụ hoặc database được ghi bằng `LogError` kèm exception và `SummaryDate`, sau đó được throw lại; cancellation do ứng dụng shutdown không bị ghi sai thành job failure. Schema tương ứng nằm trong migration [`20260731062222_AddDailySummaries.cs`](src/VietProDev.MiniERP.Api/Data/Migrations/20260731062222_AddDailySummaries.cs).

## Automated tests

Chạy toàn bộ test:

```powershell
dotnet test VietProDev.MiniERP.sln --configuration Release
```

Test project bao phủ validation, email normalization, uniqueness, register/login/profile, JWT validation, PostgreSQL concurrent registration, password hashing, not-found, success cases, deactivation, active Category/Unit reference, import/export inventory, bảo toàn lịch sử, Purchase Order, Sales Order, Payment, Search/Filter/Pagination, Report/Export, Daily Summary Job và Swagger configuration. Listing tests xác minh defaults, boundaries, stable ordering, active-only behavior, query binding, enum/date validation, metadata và unified errors; PostgreSQL evidence xác minh runtime indexes, wildcard-safe case-insensitive search và inclusive combined order filters. Payment có unit/HTTP tests cho validation, business rules, status transitions, stable query ordering và unified response; PostgreSQL tests xác minh atomic save, rollback sau save và concurrent overpayment prevention. Purchase Order và Sales Order có PostgreSQL evidence cho rollback, concurrent transitions, master-data deactivation races, deterministic locking, deadlock safety và order-number uniqueness. Report/job tests bao phủ UTC date boundaries, zero-day revenue, distinct paid orders, missing Inventory, configurable threshold, UTF-8 BOM/RFC 4180 CSV, authorization, scheduler calculation, failure logging, hosted-service recovery, idempotent rerun và unique summary-date index trên PostgreSQL.

PostgreSQL integration tests đọc connection string từ biến môi trường `InventoryIntegrationTests__ConnectionString`. Nếu biến chưa được cấu hình, các test này được đánh dấu skip thay vì dùng connection string hard-code. Có thể nạp connection string đã lưu trong User Secrets vào riêng tiến trình PowerShell hiện tại, chạy test rồi xóa biến môi trường mà không in secret:

```powershell
$project = "src/VietProDev.MiniERP.Api/VietProDev.MiniERP.Api.csproj"
$secretLine = dotnet user-secrets list --project $project |
    Where-Object { $_ -like "ConnectionStrings:DefaultConnection = *" }

if (-not $secretLine) {
    throw "ConnectionStrings:DefaultConnection is not configured in User Secrets."
}

$separatorIndex = $secretLine.IndexOf("=")
$env:InventoryIntegrationTests__ConnectionString =
    $secretLine.Substring($separatorIndex + 1).Trim()

try {
    dotnet test VietProDev.MiniERP.sln `
        --configuration Release `
        --filter "FullyQualifiedName~PostgreSqlIntegrationTests"
}
finally {
    Remove-Item Env:InventoryIntegrationTests__ConnectionString -ErrorAction SilentlyContinue
}
```

Không dùng lệnh in giá trị biến môi trường hoặc User Secrets vào log. Payment PostgreSQL suite có 4 test atomicity/rollback/concurrency; full PostgreSQL regression suite đã được kiểm tra với 34 test, gồm Sales Order Confirm rollback evidence và 2 test report/job cho query translation, runtime migration, CSV export, Daily Summary rerun cùng unique index.

## Health API

```http
GET /api/health
```

Response mẫu:

```json
{
  "success": true,
  "message": "Service is healthy",
  "data": {
    "status": "Healthy",
    "service": "VietProDev Mini ERP API",
    "timestampUtc": "2026-07-22T00:00:00+00:00"
  },
  "errors": null
}
```

Health endpoint là liveness check của API và không truy vấn database. Trong Docker, PostgreSQL có health check riêng bằng `pg_isready`; Compose dùng kết quả đó để điều phối thứ tự khởi động.

## Git workflow

Mỗi challenge làm trên branch riêng:

```text
feat/challenge_XX_short_description
```

Pull Request tạo vào `develop`. Khi dùng stacked branch, PR tạm thời trỏ vào feature branch nền cho đến khi PR trước được merge. Không push trực tiếp vào `main` hoặc `develop`.

Workflow tại [`.github/workflows/dotnet-ci.yml`](.github/workflows/dotnet-ci.yml) chạy restore, Release build và automated tests cho Pull Request.

## Database design và artifacts

Schema tách master data, order, inventory, payment và identity thành các bảng có khóa ngoại rõ ràng:

- Product thuộc một Category và một Unit; mỗi Product có tối đa một Inventory row.
- Purchase Order/Sales Order dùng quan hệ header-item; item giữ quantity, unit price và line total tại thời điểm tạo.
- StockTransaction lưu biến động kho và reference đến nghiệp vụ nguồn mà không phụ thuộc cascade delete.
- Payment thuộc Sales Order; User và Role liên kết many-to-many qua UserRole.
- Daily Summary lưu một snapshot cho mỗi ngày UTC và có unique index theo summary date.

Các giá trị tiền/số lượng dùng PostgreSQL `numeric`; timestamps nghiệp vụ dùng UTC. Unique constraints bảo vệ SKU, order number, email, role assignment và summary date. Master data dùng `is_active` để giữ lịch sử thay vì xóa vật lý. Chi tiết quan hệ, index và chính sách vòng đời dữ liệu nằm trong tài liệu database.

Artifacts:

- Migration ban đầu: [`src/VietProDev.MiniERP.Api/Data/Migrations/20260723042249_InitialDatabaseSchema.cs`](src/VietProDev.MiniERP.Api/Data/Migrations/20260723042249_InitialDatabaseSchema.cs).
- Migration search/filter/pagination indexes: [`src/VietProDev.MiniERP.Api/Data/Migrations/20260730115213_AddSearchFilterPaginationIndexes.cs`](src/VietProDev.MiniERP.Api/Data/Migrations/20260730115213_AddSearchFilterPaginationIndexes.cs).
- Migration role seed: [`src/VietProDev.MiniERP.Api/Data/Migrations/20260731035530_SeedCanonicalSystemRoles.cs`](src/VietProDev.MiniERP.Api/Data/Migrations/20260731035530_SeedCanonicalSystemRoles.cs).
- Migration Daily Summary: [`src/VietProDev.MiniERP.Api/Data/Migrations/20260731062222_AddDailySummaries.cs`](src/VietProDev.MiniERP.Api/Data/Migrations/20260731062222_AddDailySummaries.cs).
- Schema SQL: [`database/init.sql`](database/init.sql).
- Sample data: [`database/sample_data.sql`](database/sample_data.sql).
- Phân tích database: [`docs/database_analysis.md`](docs/database_analysis.md).
- ERD: [`docs/erd.png`](docs/erd.png).
- Báo cáo cuối dự án: [`docs/final_report.md`](docs/final_report.md).

## Lưu ý

- Không commit password, connection string thật, JWT signing key hoặc access token.
- Database schema được quản lý bằng EF Core migrations trong project API.
- Master data dùng `is_active` để deactivation trong luồng nghiệp vụ; không xóa vật lý mặc định.
- Các trường actor audit chi tiết không nằm trong phạm vi hiện tại; timestamps và nghiệp vụ chính vẫn được lưu theo schema.
