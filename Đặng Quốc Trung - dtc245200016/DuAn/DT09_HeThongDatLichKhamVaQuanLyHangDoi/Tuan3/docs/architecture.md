# Kiến trúc hệ thống phân tán

## 1. Mục tiêu kiến trúc

- Tách Web, API, xử lý cấp số và thông báo thời gian thực thành các tiến trình độc lập.
- Dùng RabbitMQ đúng hai yêu cầu cốt lõi: command cấp số bất đồng bộ và event thay đổi queue.
- SQL Server là nguồn dữ liệu chuẩn; SignalR chỉ phân phối thay đổi đến client.
- Bảo toàn nghiệp vụ dưới tải đồng thời và cơ chế giao message at-least-once.
- Có thể chạy trực tiếp trên Windows, không phụ thuộc Docker.
- Phục vụ một cơ sở y tế duy nhất; Department (chuyên khoa), Doctor và Room là dữ liệu nội bộ của cơ sở này.

### 1.1 Nền tảng đã khởi tạo trong Prompt 02.1

Solution `MediQueue.slnx` gồm chín project target `net10.0`:

```mermaid
flowchart LR
    Api[MediQueue.Appointment.Api] --> Domain[MediQueue.Domain]
    Api --> Infra[MediQueue.Infrastructure]
    Api --> Contracts[MediQueue.Contracts]
    Worker[MediQueue.Queue.Worker] --> Domain
    Worker --> Infra
    Worker --> Contracts
    Infra --> Domain
    Infra --> Contracts
    Notify[MediQueue.Notification.Service] --> Contracts
    Web[MediQueue.Web] --> Contracts
    Unit[MediQueue.UnitTests] --> Domain
    Unit --> Contracts
    Integration[MediQueue.IntegrationTests] --> Api
    Integration --> Web
    Integration --> Infra
```

`Domain` và `Contracts` không tham chiếu project khác; Web không tham chiếu Infrastructure và không truy cập trực tiếp DbContext/SQL Server. Quan hệ đã được kiểm tra không có vòng phụ thuộc.

Ba tiến trình web chạy độc lập trên Windows: API `5101/7101`, Web `5102/7102`, Notification `5103/7103` (HTTP/HTTPS). Queue Worker không mở cổng. Health endpoint chỉ chứng minh host khởi động, không đại diện cho chức năng nghiệp vụ.

Controller tổ chức theo nghiệp vụ, không theo từng Actor. MVC Controller kế thừa `Controller`, phục vụ View/ViewModel và gọi backend qua HTTP; API Controller kế thừa `ControllerBase`, kiểm tra authorization/scope và trả JSON/HTTP status/`ProblemDetails`. Cả hai đều là thin controller, không gọi controller khác. Web/API hiện có controller thật cho Account, Dashboard, Users, Departments, Rooms, Doctors, Patients và DoctorSchedules; các controller booking/queue/slot tương lai chưa được tạo rỗng.

## 2. Context diagram

```mermaid
flowchart TB
    Patient([Patient])
    Doctor([Doctor])
    Receptionist([Receptionist])
    Admin([Admin])
    System[MediQueue]
    Sql[(SQL Server<br/>LAPTOP-AQFGUM9Q\SQLEXPRESS<br/>Database: MediQueue)]
    Broker[(RabbitMQ<br/>Windows Service)]

    Patient -->|Đặt/hủy, theo dõi queue| System
    Doctor -->|Xem lịch, điều phối queue| System
    Receptionist -->|Hỗ trợ lịch, theo dõi queue| System
    Admin -->|Quản trị, báo cáo| System
    System <--> Sql
    System <--> Broker
```

## 3. Container/component diagram

```mermaid
flowchart LR
    subgraph Client[Client]
        B[Browser<br/>HTML/CSS/JS/Bootstrap]
    end

    subgraph Apps[.NET 10 processes]
        W[MediQueue.Web<br/>ASP.NET Core MVC]
        A[MediQueue.Appointment.Api<br/>REST + Identity/JWT]
        Q[MediQueue.Queue.Worker<br/>Worker Service]
        N[MediQueue.Notification.Service<br/>Rabbit consumer + SignalR Hub]
    end

    subgraph Shared[Class libraries]
        D[MediQueue.Domain]
        I[MediQueue.Infrastructure]
        C[MediQueue.Contracts]
    end

    DB[(SQL Server<br/>MediQueue)]
    RMQ[(RabbitMQ)]

    B -->|HTTPS| W
    W -->|Server-side HTTPS/JSON + JWT| A
    B <-->|WebSocket/SSE/Long Polling| N
    A --> DB
    Q --> DB
    N -->|Inbox/idempotency| DB
    A -->|Outbox publisher| RMQ
    Q -->|Outbox publisher| RMQ
    RMQ -->|TicketIssuanceRequested| Q
    RMQ -->|QueueChanged| N

    W -. DTO .-> C
    A -. reference .-> D
    A -. reference .-> I
    A -. reference .-> C
    Q -. reference .-> D
    Q -. reference .-> I
    Q -. reference .-> C
    N -. reference .-> I
    N -. reference .-> C
```

Các mũi tên `reference` mô tả phụ thuộc project dự kiến, không phải network call.

Phụ thuộc source code dự kiến đi một chiều: `Domain` không phụ thuộc project khác; `Contracts` không tham chiếu EF entity; `Infrastructure` tham chiếu `Domain`/`Contracts`; các executable (`Web`, `Api`, `Worker`, `Notification`) chỉ tham chiếu những thư viện cần thiết. Không tạo vòng phụ thuộc giữa các project.

## 4. Trách nhiệm thành phần

| Thành phần | Trách nhiệm | Không chịu trách nhiệm |
|---|---|---|
| `MediQueue.Web` | MVC Controller/View/ViewModel, form đăng nhập chung, giao diện theo nghiệp vụ và Role, gọi API, SignalR client | Không truy cập SQL/DbContext trực tiếp; không chứa invariant cốt lõi |
| `MediQueue.Appointment.Api` | Identity/JWT Access Token, authorization, Doctor/slot/Appointment, queue commands, snapshot query, outbox | Không sinh QueueNumber trong request đặt lịch; không phát Refresh Token ở v1 |
| `MediQueue.Queue.Worker` | Consume ticket request, idempotency, sinh số, tạo QueueTicket, phát QueueChanged | Không phục vụ UI/HTTP nghiệp vụ công khai |
| `MediQueue.Notification.Service` | Consume QueueChanged, lọc/nhóm connection và phát SignalR | Không là source of truth; không tự thay đổi queue |
| `MediQueue.Domain` | Entity, value object, enum, invariant/domain service thuần | Không phụ thuộc ASP.NET, EF Core, RabbitMQ |
| `MediQueue.Infrastructure` | EF Core DbContext/repository, Identity store, outbox/inbox, RabbitMQ adapters | Không chứa UI hoặc contract tùy tiện |
| `MediQueue.Contracts` | API DTO dùng chung có chọn lọc, command/event envelope có version | Không chứa EF entity hoặc secret |

### 4.2 Ranh giới xác thực dự kiến cho Tuần 2

- Browser chỉ giao tiếp với MVC bằng cookie phiên `HttpOnly`, `Secure`, `SameSite` và antiforgery; không nhận JWT.
- MVC gọi Appointment API qua các typed client theo nghiệp vụ, gồm `IAccountApiClient`, `IDashboardApiClient`, `IUsersApiClient`, `ICatalogApiClient`, `IProfilesApiClient`, `IDoctorDiscoveryApiClient` và `IAppointmentBookingApiClient` từ `IHttpClientFactory`. JWT Access Token được giữ trong singleton `IAuthenticationSessionStore` in-memory và chỉ được gắn vào từng `HttpRequestMessage` server-to-server.
- API dùng Identity, JWT Bearer, policy và resource authorization. Role do client gửi không có giá trị tin cậy.
- Cookie hết hạn không muộn hơn JWT; logout/khóa tài khoản/đổi quyền cần xóa hoặc thu hồi phiên. V1 không có Refresh Token.
- Backend Identity/JWT đã triển khai trong Prompt 03.2; MVC Cookie, token store phía server và Account UI đã triển khai trong Prompt 03.3.1; Dashboard API/MVC read-only và workspace theo Role đã triển khai trong Prompt 03.4.

### 5.1 Authentication boundary hiện tại

```mermaid
sequenceDiagram
    actor U as Browser
    participant W as MediQueue.Web MVC
    participant S as In-memory session store
    participant A as Appointment API
    participant I as Identity + SQL Server
    U->>W: HTTPS form + antiforgery
    W->>A: HTTPS Account API request
    A->>I: Identity / SecurityStamp
    I-->>A: Current account state
    A-->>W: JWT + DTO / ProblemDetails
    W->>S: JWT keyed by random session ID
    W-->>U: Protected HttpOnly Secure cookie
    U->>W: Cookie only
    W->>S: Resolve JWT for same UserId
    W->>A: Bearer JWT + GET /api/account/me
    A-->>W: Current profile/authorization
    W-->>U: Authorized HTML
```

Cookie không chứa JWT. In-memory store cố ý giới hạn một Web instance; restart mất phiên. Typed client dùng base URL HTTPS/timeout cấu hình, truyền `CancellationToken`, ánh xạ `ProblemDetails`/`ValidationProblemDetails`, không bypass certificate và không retry command.

### 4.1 Persistence đã triển khai trong Prompt 02.2

- `MediQueueDbContext` kế thừa `IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>` và gọi `base.OnModelCreating` trước `ApplyConfigurationsFromAssembly`.
- Domain giữ entity/invariant thuần; Infrastructure giữ `ApplicationUser`, EF configuration và các entity kỹ thuật Outbox/Inbox/Idempotency/Audit.
- Appointment API và Queue Worker đăng ký DbContext scoped qua `AddMediQueueInfrastructure`; không có DbContext singleton và Web không tham chiếu Infrastructure.
- `MediQueueDbContextFactory` chỉ đọc `ConnectionStrings__MediQueue` ở design time. Runtime dùng `ConnectionStrings:MediQueue` từ User Secrets/biến môi trường.
- Migration `20261117142359_InitialCreate` đã được review, áp dụng và xác minh trên `MediQueue` ngày 18/11/2026. Dịch vụ vẫn không tự migrate khi khởi động.

## 5. Luồng đặt lịch và cấp số

Checkpoint 04.5: Web MVC dùng `IAppointmentBookingApiClient` gọi `POST /appointments` với JWT chỉ ở server. API dùng `AppointmentBookingService` và một transaction SQL Server `Serializable` để xác thực Patient/slot, kiểm tra overlap, tăng `BookedCount` trên TimeSlot có `rowversion`, rồi lưu Appointment `PendingNumber`, IdempotencyRequest, OutboxMessage và AuditLog. API chưa publish RabbitMQ hoặc cấp QueueNumber. Cơ chế này đã được review ở mã và test route giả; SQL Server concurrency trên database test cô lập vẫn **NOT VERIFIED**.

```mermaid
sequenceDiagram
    autonumber
    actor U as Patient/Receptionist
    participant Web
    participant API as Appointment.Api
    participant SQL as SQL Server
    participant OP as Outbox Publisher
    participant RMQ as RabbitMQ
    participant Worker as Queue.Worker

    U->>Web: Xác nhận đặt slot
    Web->>API: POST /appointments
    API->>SQL: Begin transaction
    API->>SQL: Validate + giữ chỗ + Appointment + Outbox
    SQL-->>API: Commit
    API-->>Web: 201 Created (queueStatus = Pending)
    OP->>SQL: Đọc Outbox chưa phát
    OP->>RMQ: Publish TicketIssuanceRequested
    RMQ-->>OP: Publisher confirm
    OP->>SQL: Mark Published
    RMQ->>Worker: Deliver
    Worker->>SQL: Transaction Inbox + cấp số + QueueChanged Outbox
    SQL-->>Worker: Commit
    Worker-->>RMQ: Ack
```

## 6. Luồng cập nhật queue thời gian thực

```mermaid
sequenceDiagram
    autonumber
    actor D as Doctor
    participant API as Appointment.Api
    participant SQL as SQL Server
    participant RMQ as RabbitMQ
    participant NS as Notification.Service
    participant Hub as SignalR Hub
    actor C as Related Clients

    D->>API: Command gọi/bắt đầu/hoàn thành
    API->>SQL: Transaction state + QueueVersion + Outbox
    SQL-->>API: Commit
    API-->>D: Command result
    API->>RMQ: QueueChanged (qua Outbox)
    RMQ->>NS: Deliver event
    NS->>NS: Inbox/idempotency + authorize target groups
    NS->>Hub: Publish event
    Hub-->>C: QueueChanged(version)
    C->>API: GET snapshot khi reconnect/version gap
```

## 7. RabbitMQ topology v1

Topology durable cho publisher đã được định nghĩa trong mã 04.7 để khai báo khi kết nối vhost `mediqueue`. Prompt 04.7.1 đã xác minh broker RabbitMQ Native Windows trên 127.0.0.1:5673 và ba real integration test trên vhost cô lập `mediqueue-test`. Prompt 04.8 đã triển khai [consumer cấp số](queue-worker.md) với Inbox, giao dịch SQL và manual ACK; real transport test dùng fake SQL handler. Dispatcher và Worker mặc định tắt; SQL outbox end-to-end chưa xác minh. Xem [hướng dẫn RabbitMQ/outbox](rabbitmq-outbox.md) và [cấu hình Windows](rabbitmq-native-windows.md).

```mermaid
flowchart LR
    API[Appointment.Api Outbox] -->|routing: ticket.issue.requested.v1| EXC{{mediqueue.commands<br/>direct exchange}}
    EXC --> TQ[[mediqueue.queue.ticket-issuance.v1]]
    TQ --> Worker[Queue.Worker]
    TQ -. reject quá ngưỡng .-> DLX{{mediqueue.dead-letter}}
    DLX --> DLQ[[mediqueue.queue.ticket-issuance.dlq]]

    API -->|queue.changed.v1| EXE{{mediqueue.events<br/>topic exchange}}
    Worker -->|queue.changed.v1| EXE
    EXE --> NQ[[mediqueue.notification.queue-changed.v1]]
    NQ --> Notify[Notification.Service]
    API -->|appointment.cancelled.v1| EXE
    EXE --> ACQ[[mediqueue.notification.appointment-cancelled.v1]]
```

### Message envelope thiết kế

Ví dụ dưới đây là thiết kế tổng quát cho consumer tương lai. Payload 04.7 hiện dùng JSON của các record trong `MediQueue.Contracts.Appointments` với các thuộc tính PascalCase ở mức gốc (`MessageId`, `CorrelationId`, `Version`, ...); không bọc thêm trường `payload`.

```json
{
  "messageId": "uuid",
  "messageType": "TicketIssuanceRequested.v1",
  "occurredAtUtc": "2026-11-17T08:00:00Z",
  "correlationId": "uuid",
  "causationId": "uuid-or-null",
  "payload": {}
}
```

### Command `TicketIssuanceRequested.v1`

- `appointmentId`, `doctorId`, `slotId`, `serviceDate`.
- Không tin tuyệt đối dữ liệu message: Worker đọc lại Appointment/slot từ SQL trước khi cấp số.
- Worker tăng counter riêng `(DoctorId, ServiceDate)` từ 0 lên 1, tạo ticket `Waiting` và chuyển Appointment `PendingNumber → Waiting` trong cùng transaction.

### Event `QueueChanged.v1`

- `eventId`, `doctorId`, `serviceDate`, `queueVersion`, `changeType`.
- Có thể chứa `appointmentId`/`queueTicketId` để gửi group riêng, nhưng payload group Doctor/Patient không chứa dữ liệu ngoài scope.

## 8. Delivery guarantee, outbox và inbox

Dispatcher 04.7 dùng publisher confirm, mandatory publish, persistent message và SQL session application lock; lỗi broker giữ outbox pending với backoff. Xác nhận RabbitMQ và lưu dấu `PublishedAtUtc` không thể là một transaction nguyên tử nên duplicate là tình huống bình thường. Real broker publish/confirm/topology đã PASS trên vhost test; SQL persistence/concurrency và recovery bằng restart vẫn **NOT VERIFIED**.

1. Producer ghi business data và `OutboxMessage` trong cùng SQL transaction.
2. Publisher đọc bản ghi chưa phát, publish persistent message và chờ publisher confirm.
3. Consumer kiểm tra unique `(MessageId, ConsumerName)` trong `InboxMessages`.
4. Consumer cập nhật nghiệp vụ, ghi Inbox và event Outbox trong cùng transaction.
5. Chỉ ack sau commit. Crash trước ack tạo redelivery nhưng Inbox biến lần xử lý sau thành no-op.
6. Retry có backoff và giới hạn; poison message tới DLQ để kiểm tra thủ công.

**Hệ quả:** không tuyên bố exactly-once end-to-end; hệ thống đạt hiệu ứng xử lý đúng một lần ở tầng nghiệp vụ nhờ idempotency và constraint.

## 9. SignalR và bảo mật kết nối

- Notification Service host Hub riêng và xác thực JWT khi negotiate/kết nối.
- Group dự kiến: `doctor:{doctorId}:date:{yyyyMMdd}` và `user:{userId}`.
- Chỉ server thêm connection vào group sau khi kiểm tra claim/scope; client không tự chọn group tùy ý.
- Không có group queue công khai; mọi connection phải xác thực. Summary chỉ chứa số đang phục vụ, số chờ và version trong phạm vi được phép.
- Chi tiết ticket cá nhân gửi group `user:{userId}`.
- JavaScript client dùng automatic reconnect với backoff; sau reconnect tải lại snapshot. Nếu phiên hết hạn, v1 yêu cầu đăng nhập lại vì không có Refresh Token.

JWT Access Token của Web API chỉ được giữ phía server MVC, không đưa vào `fetch`, `accessTokenFactory`, `localStorage`, `sessionStorage`, HTML, URL hoặc log của browser. Cách ủy quyền SignalR tương thích ràng buộc này phải được chốt và kiểm thử trước khi triển khai Hub; dù chọn cơ chế nào, Hub vẫn phải xác thực, kiểm tra quyền group, dùng HTTPS/WSS và redaction log.

## 10. Nhất quán và concurrency

- Đặt lịch: transaction + conditional capacity update + `rowversion`.
- Cấp số: một `DailyQueue`/Doctor/ngày giữ counter; cập nhật trong transaction; unique index chống trùng.
- Queue command: chỉ chọn slot đã đến giờ; `call-next` chuyển trực tiếp `Waiting → Serving`; conditional transition và `rowversion` bảo vệ cạnh tranh.
- Prompt 04.10: Doctor chỉ gọi ticket đã check-in; call-next dùng IdempotencyRequest cùng transaction để tránh gọi người khác khi request lặp. Check-in/Serving/Completed/NoShow ghi QueueChanged Outbox cùng Audit/QueueTransition phù hợp; xem [queue-operations.md](queue-operations.md). SQL race thực tế chưa được kiểm chứng.
- Prompt 04.11: Notification Service consume hai notification queue bằng manual ACK, xác minh envelope và phát SignalR qua `IHubContext`. Browser dùng cookie Web MVC → WebSocket proxy cùng origin → Notification Hub với JWT gắn phía server; Hub kiểm tra quyền qua Appointment API. Client nhận tín hiệu rồi đọc lại API qua MVC, dùng QueueVersion để chặn snapshot cũ. Xem [realtime-notifications.md](realtime-notifications.md). Không có transaction nguyên tử giữa RabbitMQ ACK và SignalR.
- Hủy/cấp số cạnh tranh: cả hai đọc/ghi trạng thái trong transaction; Worker không cấp nếu Appointment đã Cancelled; nếu hủy sau khi ticket tạo thì hủy ticket và phát event.
- Hủy/NoShow không giảm `LastIssuedNumber`; WaitingCount/peopleAhead dùng truy vấn đếm bản ghi chứ không trừ QueueNumber.
- API không dùng cache làm nguồn quyết định capacity/queue.

## 11. Deployment topology trên Windows

```mermaid
flowchart TB
    Browser[Browser] -->|HTTPS| WebHost[ASP.NET Core Web]
    WebHost -->|HTTPS| ApiHost[Appointment API]
    Browser -->|WSS/HTTPS| NotifyHost[Notification Service]
    ApiHost --> Sql[(SQL Server Express<br/>MediQueue)]
    WorkerSvc[Queue Worker<br/>Windows process/service] --> Sql
    ApiHost <--> Rabbit[RabbitMQ Windows Service]
    WorkerSvc <--> Rabbit
    NotifyHost <--> Rabbit
    NotifyHost -->|Inbox/idempotency| Sql
```

Các tiến trình Web, API, Worker và Notification chạy độc lập trên Windows. Trong Development dùng `dotnet run`/launch profiles; khi demo ổn định có thể cấu hình Worker/Notification thành Windows Service hoặc quy trình khởi động được tài liệu hóa. Không tạo container.

## 12. Cấu hình và observability

Module Appointment 04.6 áp dụng scope theo Identity trong API trước filter/count/pagination; MVC chỉ chuyển lệnh hủy qua POST có antiforgery rồi typed client gửi DELETE với JWT phía server. Service hủy dùng transaction SQL `Serializable` và EF `rowversion`: cập nhật Appointment, TimeSlot, QueueTicket/QueueTransition nếu có, AuditLog và Outbox nguyên tử. Outbox type `AppointmentCancelled` được ghi cho lần hủy đầu; type `QueueChanged` chỉ được ghi khi ticket Waiting thực sự đổi trạng thái. Đây là message bền vững chờ dispatcher, chưa phải RabbitMQ publication. Query dùng `AsNoTracking`, projection và phân trang trong SQL. Không đổi schema ở 04.6.

- Connection string, RabbitMQ credentials và JWT signing key đặt ở User Secrets/biến môi trường, không commit.
- Structured log tối thiểu: `CorrelationId`, `UserId` (không PII thừa), `AppointmentId`, `MessageId`, `QueueVersion`.
- Health endpoint liveness tối giản đã có cho API/Web/Notification; readiness kiểm tra SQL/RabbitMQ chỉ bổ sung khi các tích hợp đó được triển khai thật.
- Audit nghiệp vụ khác application log và được lưu bền vững.

## 13. Quyết định và điểm mở

### Đã chốt

- Các project/thành phần nêu trên; .NET 10; SQL Server/EF Core; RabbitMQ; Worker; SignalR.
- RabbitMQ cho cả cấp số và event thay đổi queue.
- Một ASP.NET Core MVC website, Identity/JWT và Role-based Authorization.
- Chỉ JWT Access Token có thời hạn trong v1; không Refresh Token; SignalR xác thực và kiểm tra group.
- QueueNumber riêng Doctor/ngày, bắt đầu 1, không tái sử dụng; định dạng hiển thị tối thiểu ba chữ số.
- Appointment state: `PendingNumber`, `Waiting`, `Serving`, `Completed`, `Cancelled`, `NoShow`; không có `Called` ở v1.
- Một cơ sở y tế; mỗi Doctor thuộc một Department; nhiều Room.
- Transactional outbox/inbox, idempotency và concurrency control được giữ trong thiết kế, triển khai theo roadmap.
- Không Docker.

### Tham số kỹ thuật sẽ chốt khi triển khai

- Tên exchange/queue cuối cùng, số lần retry/backoff và cảnh báo DLQ.
- Chứng chỉ Development và cách định tuyến HTTPS/WSS giữa các tiến trình Windows; port local đã chốt là API `5101/7101`, Web `5102/7102`, Notification `5103/7103`.
- Thời hạn cụ thể của JWT Access Token và ngưỡng timeout kết nối SignalR.

## Website công khai (Prompt 04.13.4)

MVC dùng `_Layout` cho `/`, `/find-doctors` và trang slot; Dashboard và dữ liệu cá nhân vẫn dùng `_DashboardLayout` với Cookie/session/JWT phía server. `HomeController` và `FindDoctorsController` gọi typed client tới hai GET discovery `AllowAnonymous` của Appointment API; controller quản trị Doctor/User không đổi quyền. Guest là trạng thái chưa xác thực, không có Role trong Identity. Nút đặt lịch đi tới GET `/my-appointments/confirm/{slotId}` có quyền Patient. Cookie challenge chuyển tới Login; sau login Patient, URL nội bộ được kiểm tra theo mẫu xác nhận slot cùng `doctorId`/`date` hợp lệ, sau đó API tải lại preview. POST booking vẫn dùng transaction, outbox và luồng Worker/SignalR cũ. Không đặt lịch tự động sau login.

