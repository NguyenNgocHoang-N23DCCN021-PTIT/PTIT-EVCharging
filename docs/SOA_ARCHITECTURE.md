# Tài Liệu Thiết Kế Kiến Trúc Hướng Dịch Vụ (SOA Architecture)

## 1. Sơ Đồ Kiến Trúc Tổng Thể

```mermaid
flowchart TD
    Mobile["Mobile App (Driver)"] --> GW["API Gateway (YARP + JWT + RBAC + RateLimit)"]
    Web["Web Admin Portal"] --> GW
    Hardware["Trụ Sạc Vật Lý (OCPP 1.6-J WS)"] --> GW

    GW --> Identity["Identity.API"]
    GW --> Device["DeviceManagement.API"]
    GW --> Session["SessionManagement.API (REST + SignalR)"]
    GW --> Billing["Billing.API"]
    GW --> Smart["SmartCharging.API"]
    GW --> Notif["Notification.API"]
    GW --> Ocpp["Ocpp.Gateway (WS + REST)"]

    Identity --> IdentityDB[("PostgreSQL: identity-db")]
    Device --> DeviceDB[("PostgreSQL: device-db")]
    Billing --> BillingDB[("PostgreSQL: billing-db")]
    Session --> Redis[("Redis Cache")]

    Identity <--> MQ(("RabbitMQ Event Bus"))
    Device <--> MQ
    Session <--> MQ
    Billing <--> MQ
    Smart <--> MQ
    Notif <--> MQ
    Ocpp <--> MQ
```

---

## 2. Sơ Đồ Chuỗi Sự Kiện Bất Đồng Bộ (Event-Driven Choreography)

```mermaid
sequenceDiagram
    participant Client as Tài xế (Mobile App)
    participant GW as ApiGateway (YARP)
    participant Session as SessionManagement.API
    participant MQ as RabbitMQ
    participant Device as DeviceManagement.API
    participant Smart as SmartCharging.API
    participant Ocpp as Ocpp.Gateway
    participant Billing as Billing.API
    participant Notif as Notification.API

    Client->>GW: POST /api/sessions/start (Bearer JWT)
    GW->>GW: Xác thực chữ ký JWT & Role DriverOrAdmin
    GW->>Session: Chuyển tiếp + Header X-User-Id
    Session->>MQ: Publish SessionStartedEvent
    Session-->>Client: 200 OK (Đang bơm điện)

    MQ-->>Device: Consume -> Đổi trạng thái trụ sang Charging
    MQ-->>Smart: Consume -> Cân bằng tải Equal-Share
    Smart->>MQ: Publish PowerLimitAdjustedEvent
    MQ-->>Ocpp: Consume -> Gửi lệnh OCPP SetChargingProfile
    MQ-->>Notif: Consume -> Lưu log thông báo điều tiết tải

    Client->>GW: POST /api/sessions/stop (Bearer JWT)
    GW->>Session: Chuyển tiếp
    Session->>MQ: Publish SessionEndedEvent (UserId, Duration, EnergyKWh)
    Session-->>Client: 200 OK (Đã dừng sạc)

    MQ-->>Device: Consume -> Đổi trạng thái trụ về Available
    MQ-->>Smart: Consume -> Giải phóng công suất cho xe khác
    MQ-->>Billing: Consume -> Lập Hóa đơn & Trừ tiền Ví
    Billing->>MQ: Publish PaymentCompletedEvent (hoặc PaymentFailedEvent)
    MQ-->>Notif: Consume -> Bắn Push Notification & Lưu lịch sử
```

---

## 3. Ma Trận Phân Quyền Tại API Gateway (RBAC Matrix)

| Đường dẫn (Route) | Phương thức | Chính sách phân quyền | Dịch vụ đích |
| :--- | :--- | :--- | :--- |
| `/api/identity/register`, `/api/identity/login` | `POST` | Công khai (Anonymous) | `Identity.API` |
| `/api/identity/me` | `GET` | `AuthenticatedUser` | `Identity.API` |
| `/api/identity/users/**` | `GET` | `AdminOnly` | `Identity.API` |
| `/api/devices/**` | `GET` | Công khai (xem bản đồ/tìm trạm gần nhất) | `DeviceManagement.API` |
| `/api/devices/**` | `POST`, `PUT`, `DELETE` | `AdminOnly` | `DeviceManagement.API` |
| `/api/sessions/**` | `GET`, `POST` | `DriverOrAdmin` | `SessionManagement.API` |
| `/hubs/charging/**` | `WS` / `GET` | SignalR Hub (`?access_token=`) | `SessionManagement.API` |
| `/api/billing/**` | `GET`, `POST` | `DriverOrAdmin` | `Billing.API` |
| `/api/smart-charging/**` | `GET` | `DriverOrAdmin` | `SmartCharging.API` |
| `/api/smart-charging/**` | `POST`, `PUT` | `AdminOnly` | `SmartCharging.API` |
| `/api/notifications/**` | `GET` | `DriverOrAdmin` | `Notification.API` |
| `/api/ocpp/**` | `GET`, `POST` | `AdminOnly` | `Ocpp.Gateway` |
| `/ws/ocpp/**` | `WS` | Hardware OCPP 1.6-J | `Ocpp.Gateway` |

---

## 4. Thuật Toán Cốt Lõi Trong Các Dịch Vụ Chuyên Biệt

### 4.1. Tìm Kiếm Trạm Sạc Theo Bán Kính GPS (`DeviceManagement.API`)
Áp dụng công thức **Haversine** tính khoảng cách đường chim bay trên mặt cầu Trái Đất ($R = 6371\text{ km}$):

$$a = \sin^2\left(\frac{\Delta \varphi}{2}\right) + \cos(\varphi_1)\cos(\varphi_2)\sin^2\left(\frac{\Delta \lambda}{2}\right), \quad d = 2R \cdot \operatorname{atan2}\left(\sqrt{a}, \sqrt{1-a}\right)$$

### 4.2. Cân Bằng Tải Lưới Điện Động (`SmartCharging.API`)
Áp dụng chiến lược **Equal-Share Dynamic Load Balancing** với tổng công suất trạm $P_{\text{station}}$, giới hạn phần cứng mỗi trụ $P_{\text{max}}$, và ngưỡng sàn $P_{\text{min}}$ khi có $N$ xe sạc đồng thời:

$$P_{\text{allocated}} = \min\left(P_{\text{max}}, \max\left(P_{\text{min}}, \frac{P_{\text{station}}}{N}\right)\right)$$

### 4.3. Giao Thức Phần Cứng OCPP 1.6-J (`Ocpp.Gateway`)
Hỗ trợ chuẩn khung tin mảng JSON-RPC trên subprotocol `ocpp1.6`:
- `Call` (`[2, uniqueId, action, payload]`): `BootNotification`, `Heartbeat`, `StatusNotification`, `MeterValues`, `StartTransaction`, `StopTransaction`.
- `CallResult` (`[3, uniqueId, payload]`): Phản hồi chấp nhận kèm thời gian đồng bộ UTC và chu kỳ nhịp tim.
- `SetChargingProfile`: Đẩy giới hạn công suất (đổi từ kW sang Watt) trực tiếp xuống trụ sạc qua WebSocket khi `SmartCharging.API` phát `PowerLimitAdjustedEvent`.
