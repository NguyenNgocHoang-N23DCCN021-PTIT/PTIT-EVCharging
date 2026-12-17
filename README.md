# Hệ Thống Quản Lý Trạm Sạc Xe Điện (EV Charging System) — Kiến Trúc Hướng Dịch Vụ (SOA / Microservices)

Dự án Backend xây dựng nền tảng quản lý trạm sạc xe điện đa nền tảng (phục vụ ứng dụng Mobile cho Tài xế và Web Admin cho Nhân viên vận hành được tách thành các repository riêng biệt), thiết kế theo chuẩn **Service-Oriented Architecture (SOA)**, **Microservices**, **Domain-Driven Design (DDD)** và **Event-Driven Architecture (EDA)** trên nền tảng **.NET 8** và **.NET Aspire 8.2**.

---

## 1. Danh Mục Dịch Vụ (Service Catalog)

| Dịch vụ | Trách nhiệm nghiệp vụ (Bounded Context) | Lưu trữ / Công nghệ | Giao tiếp |
| :--- | :--- | :--- | :--- |
| **`ApiGateway`** | Cổng vào duy nhất (Reverse Proxy YARP), Xác thực JWT tại tầng biên, Phân quyền RBAC, Rate Limiting, CORS, Correlation ID | YARP 2.2, JWT Bearer, Service Discovery | REST + WebSockets |
| **`Identity.API`** | Đăng ký, Đăng nhập, băm mật khẩu PBKDF2-HMAC-SHA256 kèm Salt, phân quyền (`Driver`, `Admin`), cấp JWT Token | PostgreSQL (`identity-db`), EF Core, RabbitMQ | REST + Publish `UserRegisteredEvent` |
| **`DeviceManagement.API`** | Quản lý danh mục trụ sạc, tọa độ GPS, tìm kiếm trạm gần nhất theo bán kính (Haversine), đồng bộ trạng thái trụ sạc | PostgreSQL (`device-db`), EF Core, RabbitMQ | REST + Consume `ChargerConnected`, `SessionStarted`, `SessionEnded` |
| **`SessionManagement.API`** | Điều khiển bắt đầu/dừng phiên sạc tốc độ cao, đẩy thông số đo đạc Real-time (Volt, Ampe, kW, % Pin) | Redis (`redis-cache`), SignalR WebSockets, RabbitMQ | REST + SignalR Hub + Publish `SessionStarted`, `SessionEnded` |
| **`Billing.API`** | Quản lý Ví điện tử nội bộ (`Wallet`), Nạp tiền, Lập hóa đơn (`Invoice`), tự động trừ tiền và xử lý lỗi số dư | PostgreSQL (`billing-db`), EF Core, RabbitMQ | REST + Consume `UserRegistered`, `SessionEnded` + Publish `PaymentCompleted`, `PaymentFailed` |
| **`SmartCharging.API`** | Động cơ cân bằng tải lưới điện động (Equal-Share Dynamic Load Balancing) chống quá tải máy biến áp | In-Memory Thread-Safe Engine, RabbitMQ | REST + Consume `SessionStarted`, `SessionEnded` + Publish `PowerLimitAdjusted` |
| **`Ocpp.Gateway`** | Giao tiếp trực tiếp với bảng mạch phần cứng trụ sạc qua chuẩn quốc tế **OCPP 1.6-J** (JSON-RPC over WebSockets) | WebSockets (`ocpp1.6`), RabbitMQ | WS + REST + Publish `ChargerConnected` + Consume `PowerLimitAdjusted` |
| **`Notification.API`** | Tiếp nhận toàn bộ sự kiện thanh toán, đăng ký, cân bằng tải để đẩy thông báo và lưu lịch sử tra cứu | In-Memory Bounded Store, RabbitMQ | REST + Consume `PaymentCompleted`, `PaymentFailed`, `UserRegistered`, `PowerLimitAdjusted` |

---

## 2. Các Nguyên Lý Thiết Kế Phần Mềm Hướng Dịch Vụ (SOA) Đã Áp Dụng

1. **Single Entry Point & Edge Security (`ApiGateway`)**: Mọi truy cập từ bên ngoài đều đi qua YARP Reverse Proxy. Gateway xác thực chữ ký JWT, kiểm tra chính sách phân quyền (`AuthenticatedUser`, `DriverOrAdmin`, `AdminOnly`), giới hạn lưu lượng (Rate Limiting), và gắn header định danh tin cậy (`X-User-Id`, `X-User-Role`) cho dịch vụ nội bộ.
2. **Database-per-Service**: Mỗi Microservice có cơ sở dữ liệu độc lập (`identity-db`, `device-db`, `billing-db`, `redis-cache`), không chia sẻ trực tiếp bảng cơ sở dữ liệu giữa các dịch vụ.
3. **Loose Coupling qua Event-Driven Choreography (RabbitMQ / MassTransit)**: Các nghiệp vụ liên dịch vụ giao tiếp bất đồng bộ bằng các Integration Event bất biến (`record`) định nghĩa trong `BuildingBlocks/SharedKernel`.
4. **Externalized Configuration (No Hardcoding)**: Mọi tham số nghiệp vụ (khóa JWT, đơn giá điện, hạn mức lưới điện, thông số giả lập, bán kính tìm kiếm, trạm sạc mẫu, ngưỡng Rate Limit) được tách ra `appsettings.json` và ràng buộc qua `IOptions<T>`.
5. **Observability & Resilience (`ServiceDefaults`)**: Tích hợp sẵn OpenTelemetry (Logs, Metrics, Distributed Tracing), mã truy vết `X-Correlation-Id` xuyên suốt dịch vụ, chuẩn phản hồi lỗi RFC 7807 `ProblemDetails`, Health Checks (`/health`, `/alive`), và chính sách Retry/Circuit Breaker.

---

## 3. Hướng Dẫn Chạy & Kiểm Thử

### Yêu cầu môi trường
- **.NET 8 SDK** (`8.0.x`)
- **Docker Desktop** (để .NET Aspire tự khởi chạy container PostgreSQL, Redis, RabbitMQ)

### Khởi chạy toàn bộ hệ thống bằng .NET Aspire
```powershell
dotnet run --project src/AppHost/AppHost.csproj
```
Mở đường dẫn **Aspire Dashboard** hiển thị trên terminal để theo dõi trạng thái, Structured Logs, Distributed Traces và truy cập **Trang Tra Cứu API Hợp Nhất (Unified Swagger Portal)** ngay tại `api-gateway`:
- `http://localhost:5090/swagger` (hoặc `https://localhost:7101/swagger`)
- Cho phép chọn lần lượt cả 7 Microservices từ menu thả xuống, bấm **Authorize** một lần để lưu JWT Token và thử trực tiếp toàn bộ API xuyên qua lớp bảo mật RBAC của Gateway.

### Chạy bộ kiểm thử tự động (xUnit)
```powershell
dotnet test EVChargingSystem.sln
```

### Luồng kiểm thử nhanh qua API Gateway (`http://localhost:5090`)

1. **Đăng ký tài khoản Tài xế (Công khai)**:
   ```cmd
   curl -X POST "http://localhost:5090/api/identity/register" -H "Content-Type: application/json" -d "{\"username\":\"taixe01\",\"email\":\"taixe01@vinfast.vn\",\"password\":\"MatKhau@123\",\"role\":\"Driver\"}"
   ```
2. **Tìm trạm sạc gần nhất trong bán kính 5 km (Công khai)**:
   ```cmd
   curl "http://localhost:5090/api/devices/nearby?lat=21.0031&lng=105.8152&radiusKm=5"
   ```
3. **Bắt đầu phiên sạc (Bắt buộc có JWT Token — thiếu Token trả về `401 Unauthorized`)**:
   ```cmd
   curl -X POST "http://localhost:5090/api/sessions/start?chargerId=VINFAST_HN_ROYAL_01" -H "Authorization: Bearer <TOKEN_CUA_BAN>"
   ```
4. **Dừng sạc (Tự động trừ tiền Ví tại `Billing.API`, giải phóng trụ tại `DeviceManagement.API`, cân bằng lại tải tại `SmartCharging.API` và bắn thông báo tại `Notification.API`)**:
   ```cmd
   curl -X POST "http://localhost:5090/api/sessions/stop?chargerId=VINFAST_HN_ROYAL_01" -H "Authorization: Bearer <TOKEN_CUA_BAN>"
   ```

Chi tiết kiến trúc hệ thống, sơ đồ luồng sự kiện và đặc tả toàn bộ API được trình bày tại [docs/SOA_ARCHITECTURE.md](docs/SOA_ARCHITECTURE.md).
