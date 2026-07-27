# VietProDev Mini ERP Backend

Backend cho hệ thống Mini ERP, viết bằng ASP.NET Core Web API trên .NET 8.

Challenge 00 hiện có:

- PostgreSQL và Entity Framework Core.
- Swagger/OpenAPI.
- `GET /api/health`.
- GitHub Actions để restore, build và test project.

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

Pull Request tạo vào `develop`. Không push trực tiếp vào `main` hoặc `develop`.

Workflow tại [`.github/workflows/dotnet-ci.yml`](.github/workflows/dotnet-ci.yml) chạy restore, Release build và automated tests.

## Lưu ý

- Không commit password, connection string thật hoặc secret.
- Database hiện chưa có migration nghiệp vụ; phần schema thuộc Challenge 01.
