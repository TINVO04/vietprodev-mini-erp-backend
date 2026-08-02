# Báo cáo cuối dự án — VietProDev Mini ERP Backend

## 1. Phạm vi

VietProDev Mini ERP Backend là ASP.NET Core Web API trên .NET 8 cho các nghiệp vụ cơ bản của hệ thống bán hàng và tồn kho:

- Quản lý Customer, Supplier, Category, Unit và Product.
- Nhập/xuất kho và lưu lịch sử biến động.
- Purchase Order, Sales Order và Payment.
- Register, Login, Profile, JWT và role-based authorization.
- Search, filter, pagination, report, CSV export và Daily Summary job.
- Chạy local hoặc bằng Docker Compose với PostgreSQL.

## 2. Kiến trúc và dữ liệu

Project tổ chức theo feature. Mỗi feature tách controller, service, DTO và validator; phần dùng chung chứa authorization policy, pagination contract, unified response, validation filter và global exception middleware.

Entity Framework Core quản lý PostgreSQL schema qua migrations. Database tách master data, inventory, order, payment và identity; dùng khóa ngoại, unique constraints, partial/composite indexes và PostgreSQL trigram indexes theo query shape. Master data dùng deactivation để giữ lịch sử thay vì xóa vật lý.

Docker image dùng multi-stage build, publish Release và chạy bằng non-root user `app`. Docker Compose chạy hai service `api` và `postgres` trên network riêng. PostgreSQL lưu dữ liệu trong named volume; schema và sample data được nạp bằng các script idempotent khi volume mới được khởi tạo.

## 3. Luồng nghiệp vụ chính

### Inventory

Mỗi lần nhập hoặc xuất kho cập nhật Inventory và tạo StockTransaction trong cùng transaction. Export dùng conditional update để không cho quantity âm. Trên PostgreSQL, Product row được khóa trước khi kiểm tra trạng thái active và thay đổi tồn kho.

### Purchase Order

Purchase Order được tạo ở trạng thái Draft. Confirm cộng tồn kho cho toàn bộ item, tạo StockTransaction loại Import và chuyển order sang Confirmed trong cùng transaction. Cancel chỉ áp dụng cho Draft và không thay đổi tồn kho.

### Sales Order và Payment

Sales Order được tạo ở trạng thái Draft và giữ selling price snapshot. Confirm kiểm tra tồn, trừ kho, tạo StockTransaction loại Export và chuyển order sang Confirmed atomically. Payment chỉ nhận cho Sales Order đã Confirmed; tổng tiền thanh toán không được vượt total amount và payment status tiến từ Unpaid đến Partial hoặc Paid.

## 4. Transaction và concurrency

Các luồng thay đổi order, inventory và payment dùng database transaction để rollback toàn bộ khi một bước thất bại. PostgreSQL `FOR UPDATE`, thứ tự khóa ổn định, batched product locking, unique indexes và conditional updates bảo vệ các trường hợp:

- Confirm cùng order nhiều lần.
- Confirm các order có Product giao nhau.
- Deactivate master data đồng thời với nghiệp vụ đang sử dụng.
- Xuất kho đồng thời làm quantity âm.
- Thanh toán đồng thời gây overpayment.
- Tạo trùng email, order number, role assignment hoặc Daily Summary date.

## 5. Authentication, authorization và secret

Password được hash bằng ASP.NET Core Identity password hasher. JWT chứa user identity và role claims; API dùng policy cho bốn role canonical: `ADMIN`, `MANAGER`, `STAFF` và `ACCOUNTANT`.

Secret local được lưu bằng User Secrets hoặc file `.env` không track. Repository chỉ commit `.env.example` với hai secret bắt buộc để trống. Docker Compose từ chối cấu hình nếu thiếu PostgreSQL password hoặc JWT signing key. Tài liệu, source code và container log không chứa password, signing key hay access token thật.

## 6. Report và background job

Revenue report tính từ Payment theo khoảng ngày UTC. Low-stock report gồm Product active có quantity nhỏ hơn hoặc bằng ngưỡng cấu hình, kể cả Product chưa có Inventory row. Sales export trả CSV UTF-8 BOM với RFC 4180 escaping.

Daily Summary tổng hợp ngày UTC trước đó. Scheduler chạy theo giờ UTC cấu hình; manual endpoint dùng cùng runner. Mỗi ngày chỉ có một row và rerun cập nhật row hiện có nhờ unique index theo summary date.

## 7. Kiểm tra đã thực hiện

Automated tests bao phủ unit, HTTP integration và PostgreSQL integration cho validation, authorization, transaction, rollback, concurrency, query translation, indexes, report/export và background job. Trước Challenge 12, Release build đạt 0 warning/0 error; non-PostgreSQL regression đạt 504/504 và PostgreSQL regression đạt 34/34. Challenge 12 bổ sung hai test Swagger configuration trong Production và đạt 2/2.

Docker runtime đã được kiểm tra trên volume PostgreSQL mới:

- API và PostgreSQL containers đều healthy.
- Health API, Swagger UI và OpenAPI JSON đều trả HTTP 200.
- Database có đủ 4 migration history rows, Daily Summary migration và sample data.
- Register trả HTTP 201; login trả HTTP 200 và phát hành access token.
- Số active users giữ nguyên trước và sau khi recreate containers mà không xóa volume.
- Container logs có 0 dòng error/fatal và không khớp secret local.

## 8. Giới hạn hiện tại

- Health API là liveness check của API, không truy vấn database; PostgreSQL có health check riêng trong Docker Compose.
- Hệ thống chưa có refresh token, password reset, external identity provider hoặc secret manager production.
- Payment chưa hỗ trợ refund, webhook, payment gateway hoặc accounting ledger.
- Audit actor chi tiết và distributed job locking không nằm trong phạm vi hiện tại.
- Docker Compose phục vụ môi trường chạy/demo một node; repository không triển khai Kubernetes, reverse proxy hoặc TLS termination.

Hướng dẫn cấu hình, chạy local, chạy Docker và kiểm tra API nằm trong [`README.md`](../README.md). Database artifacts gồm [`database/init.sql`](../database/init.sql), [`database/sample_data.sql`](../database/sample_data.sql), [`docs/database_analysis.md`](database_analysis.md) và [`docs/erd.png`](erd.png).
