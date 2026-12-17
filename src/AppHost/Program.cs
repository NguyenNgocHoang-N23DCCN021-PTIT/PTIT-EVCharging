var builder = DistributedApplication.CreateBuilder(args);

// =========================================================================
// 1. HẠ TẦNG DÙNG CHUNG (INFRASTRUCTURE CONTAINERS)
// =========================================================================
var redis = builder.AddRedis("redis-cache");
var postgresServer = builder.AddPostgres("postgres-server").WithPgAdmin();

// Database-per-Service: Mỗi Domain Microservice sở hữu một cơ sở dữ liệu độc lập hoàn toàn
var deviceDb = postgresServer.AddDatabase("device-db");
var identityDb = postgresServer.AddDatabase("identity-db");
var billingDb = postgresServer.AddDatabase("billing-db");
var rabbitmq = builder.AddRabbitMQ("rabbitmq-bus").WithManagementPlugin();

// =========================================================================
// 2. HỆ SINH THÁI CÁC MICROSERVICES LÕI (CORE DOMAIN SERVICES)
// =========================================================================

// 2.1. Ocpp.Gateway: Giao tiếp trụ sạc phần cứng chuẩn OCPP 1.6-J qua WebSockets
var ocppGateway = builder.AddProject<Projects.Ocpp_Gateway>("ocpp-gateway")
       .WithReference(rabbitmq);

// 2.2. SessionManagement.API: Quản lý phiên sạc Real-time (Redis + SignalR + RabbitMQ)
var sessionApi = builder.AddProject<Projects.SessionManagement_API>("session-management-api")
       .WithReference(redis)
       .WithReference(rabbitmq);

// 2.3. SmartCharging.API: Động cơ cân bằng tải lưới điện động (Dynamic Load Balancing)
var smartChargingApi = builder.AddProject<Projects.SmartCharging_API>("smart-charging-api")
       .WithReference(rabbitmq);

// 2.4. Billing.API: Quản lý Ví điện tử, Hóa đơn và Thanh toán bất đồng bộ
var billingApi = builder.AddProject<Projects.Billing_API>("billing-api")
       .WithReference(billingDb)
       .WithReference(rabbitmq);

// 2.5. Identity.API: Xác thực người dùng, Phân quyền RBAC, Cấp JWT Token và Phát UserRegisteredEvent
var identityApi = builder.AddProject<Projects.Identity_API>("identity-api")
       .WithReference(identityDb)
       .WithReference(rabbitmq);

// 2.6. Notification.API: Trung tâm lắng nghe sự kiện và lưu vết Push Notification / Email
var notificationApi = builder.AddProject<Projects.Notification_API>("notification-api")
       .WithReference(rabbitmq);

// 2.7. DeviceManagement.API: Danh mục trạm sạc, Tìm kiếm bán kính GPS (Haversine) và Đồng bộ trạng thái
var deviceApi = builder.AddProject<Projects.DeviceManagement_API>("device-management-api")
       .WithReference(deviceDb)
       .WithReference(rabbitmq);

// =========================================================================
// 3. TẦNG BIÊN BẢO VỆ (API GATEWAY - YARP REVERSE PROXY + JWT + RATE LIMIT)
// =========================================================================
builder.AddProject<Projects.ApiGateway>("api-gateway")
       .WithReference(identityApi)
       .WithReference(deviceApi)
       .WithReference(sessionApi)
       .WithReference(billingApi)
       .WithReference(smartChargingApi)
       .WithReference(notificationApi)
       .WithReference(ocppGateway);

builder.Build().Run();
