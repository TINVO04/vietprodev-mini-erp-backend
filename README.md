# VietProDev Mini ERP Backend

Backend cho hệ thống Mini ERP, viết bằng ASP.NET Core Web API trên .NET 8.

Nền tảng hiện có:

- PostgreSQL và Entity Framework Core.
- Schema Mini ERP, initial migration, SQL khởi tạo và sample data của Challenge 01.
- Swagger/OpenAPI.
- Unified API response và global exception handling.
- Structured logging cho các nghiệp vụ Customer, Supplier, Category, Unit, Product và Inventory quan trọng.
- Customer CRUD API với deactivation (soft delete).
- Supplier CRUD API với deactivation (soft delete).
- Category CRUD API với deactivation (soft delete).
- Unit CRUD API với deactivation (soft delete).
- Product CRUD API với deactivation (soft delete) và thông tin Category/Unit trong response.
- Inventory API để nhập kho, xuất kho, xem tồn theo Product và xem lịch sử giao dịch.
- FluentValidation cho request DTO.
- Automated tests bằng xUnit.
- `GET /api/health`.
- GitHub Actions để restore, build và test solution.

## Công nghệ

- C# 12, .NET 8.
- ASP.NET Core Web API.
- PostgreSQL.
- Entity Framework Core và Npgsql.
- Swagger với Swashbuckle.

## Chạy project

Yêu cầu:

- .NET SDK theo [`global.json`](global.json).
- PostgreSQL chạy ở máy local.
- Database tên `vietprodev_mini_erp`.

Lưu connection string bằng User Secrets, không ghi password vào `appsettings.json`:

```powershell
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=vietprodev_mini_erp;Username=postgres;Password=YOUR_POSTGRES_PASSWORD" --project src/VietProDev.MiniERP.Api/VietProDev.MiniERP.Api.csproj
```

Restore, build và test:

```powershell
dotnet restore VietProDev.MiniERP.sln
dotnet build VietProDev.MiniERP.sln --configuration Release --no-restore
dotnet test VietProDev.MiniERP.sln --configuration Release --no-build
```

Chạy API:

```powershell
dotnet run --project src/VietProDev.MiniERP.Api/VietProDev.MiniERP.Api.csproj
```

Mặc định API chạy tại `http://localhost:5087`.

## Swagger

Sau khi chạy project:

- Swagger UI: `http://localhost:5087/swagger/index.html`
- OpenAPI JSON: `http://localhost:5087/swagger/v1/swagger.json`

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

Các API danh sách hiện trả dữ liệu active theo phạm vi CRUD của từng challenge. Search, filter, pagination và pagination metadata được triển khai tập trung ở Challenge 09 để giữ contract nhất quán cho toàn bộ module.

## Inventory API

```text
POST /api/inventory/import
POST /api/inventory/export
GET  /api/inventory/products/{productId}
GET  /api/inventory/transactions
```

Mỗi request nhập hoặc xuất kho yêu cầu `ProductId`, `Quantity` phù hợp PostgreSQL `numeric(18,3)`: lớn hơn 0, tối đa 3 chữ số thập phân và không vượt `999,999,999,999,999.999`; `Reason` phải rõ ràng. Product chưa có Inventory được xem là tồn kho bằng 0 khi đọc; lần import đầu tiên sẽ tạo Inventory, còn export sẽ bị từ chối.

Mỗi lần nhập/xuất bắt đầu database transaction, khóa Product row bằng PostgreSQL `FOR UPDATE` rồi kiểm tra Product vẫn active trước khi cập nhật Inventory. Product deactivation và Product update cũng khóa cùng row, ngăn import/export hoàn tất đồng thời với deactivation. Giao dịch thành công cập nhật Inventory và tạo đúng một StockTransaction với `ReferenceType = MANUAL`, `ReferenceId = null` trong cùng transaction. Export dùng atomic conditional update (`quantity >= requested quantity`) để ngăn tồn kho âm và bảo vệ khi có nhiều request xuất đồng thời. Request thiếu tồn trả HTTP 409 và không tạo lịch sử giao dịch.

Lịch sử kho được sắp xếp mới nhất trước, projection trực tiếp kèm tên/SKU Product trong một truy vấn để tránh N+1. Search, filter và pagination cho lịch sử được bổ sung tập trung ở Challenge 09.

Ví dụ nhập kho:

```json
{
  "productId": "70000000-0000-0000-0000-000000000001",
  "quantity": 10.500,
  "reason": "Opening inventory balance"
}
```

## Automated tests

Chạy toàn bộ test:

```powershell
dotnet test VietProDev.MiniERP.sln --configuration Release
```

Test project bao phủ validation, email normalization, uniqueness, not-found, success cases, deactivation, active Category/Unit reference, import/export inventory, bảo toàn lịch sử và các quy tắc không deactivate dữ liệu đang được tham chiếu.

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

Health endpoint hiện kiểm tra API đang chạy. Database health check sẽ được bổ sung khi có yêu cầu nghiệp vụ phù hợp.

## Git workflow

Mỗi challenge làm trên branch riêng:

```text
feat/challenge_XX_short_description
```

Pull Request tạo vào `develop`. Khi dùng stacked branch, PR tạm thời trỏ vào feature branch nền cho đến khi PR trước được merge. Không push trực tiếp vào `main` hoặc `develop`.

Workflow tại [`.github/workflows/dotnet-ci.yml`](.github/workflows/dotnet-ci.yml) chạy restore, Release build và automated tests cho Pull Request.

## Database artifacts

- Migration ban đầu: [`src/VietProDev.MiniERP.Api/Data/Migrations/20260723042249_InitialDatabaseSchema.cs`](src/VietProDev.MiniERP.Api/Data/Migrations/20260723042249_InitialDatabaseSchema.cs).
- Schema SQL: [`database/init.sql`](database/init.sql).
- Sample data: [`database/sample_data.sql`](database/sample_data.sql).
- Phân tích database và chính sách vòng đời dữ liệu: [`docs/database_analysis.md`](docs/database_analysis.md).
- ERD: [`docs/erd.png`](docs/erd.png).

## Lưu ý

- Không commit password, connection string thật hoặc secret.
- Database schema được quản lý bằng EF Core migrations trong project API.
- Master data dùng `is_active` để deactivation trong luồng nghiệp vụ; không xóa vật lý mặc định.
- Các trường actor audit được hoãn đến khi authentication và user context được triển khai.
