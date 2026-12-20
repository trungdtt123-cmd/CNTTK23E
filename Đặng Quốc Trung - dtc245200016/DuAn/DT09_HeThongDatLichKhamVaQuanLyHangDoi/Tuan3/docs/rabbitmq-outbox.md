# RabbitMQ và transactional outbox — Prompt 04.7

## Phạm vi đã triển khai

`AppointmentBookingService` và `AppointmentManagementService` ghi `OutboxMessage` trong cùng SQL transaction với thay đổi nghiệp vụ. `MediQueue.Appointment.Api` chạy `OutboxDispatcher` nền khi `RabbitMq:DispatcherEnabled=true`: chọn bản ghi chưa phát đến hạn, publish, chờ publisher confirmation rồi mới đánh dấu `PublishedAtUtc`. API đặt lịch không chờ RabbitMQ và không tự cấp `QueueNumber`.

Dispatcher dùng một kết nối RabbitMQ và một channel publish có semaphore, publisher confirmation tracking, `mandatory=true`, delivery mode persistent, JSON UTF-8, `MessageId` cố định bằng ID outbox và `CorrelationId` từ nghiệp vụ. Publish bị nack, trả lại do không định tuyến được, timeout hoặc mất kết nối đều giữ bản ghi pending, ghi mã lỗi không chứa secret và hẹn thử lại theo exponential backoff tối đa một giờ. Payload sai hoặc type chưa hỗ trợ được giữ lại để kiểm tra thủ công, thử lại sau một giờ. Không đánh dấu thành công giả. Nếu RabbitMQ xác nhận nhưng SQL lưu trạng thái thất bại, lần sau có thể gửi lặp cùng `MessageId`; consumer 04.8 phải dùng inbox/idempotency.

Một `sp_getapplock` độc quyền ở mức SQL session bảo vệ mỗi chu kỳ batch giữa nhiều API instance. Không giữ SQL transaction trong lúc gọi broker. Lock được nhả khi kết thúc batch hoặc đóng session. Đây là điều phối giữa các dispatcher cùng database; vận hành vẫn phải theo dõi backlog và lỗi. `OutboxMessages` hiện không có cột lease hay dead status, nên không thay schema ở 04.7. Queue Worker, consumer, SignalR và ack/reject/DLQ handling chưa được triển khai.

## Topology v1

| Exchange | Loại | Routing key | Queue |
|---|---|---|---|
| `mediqueue.commands` | direct | `ticket.issue.requested.v1` | `mediqueue.queue.ticket-issuance.v1` |
| `mediqueue.events` | topic | `queue.changed.v1` | `mediqueue.notification.queue-changed.v1` |
| `mediqueue.events` | topic | `appointment.cancelled.v1` | `mediqueue.notification.appointment-cancelled.v1` |
| `mediqueue.dead-letter` | direct | `ticket.issue.failed.v1` | `mediqueue.queue.ticket-issuance.dlq` |

Exchange và queue là durable, binding được khai báo lặp an toàn trên vhost riêng `mediqueue`. Queue cấp số gắn dead-letter exchange để Worker giai đoạn sau có thể reject message lỗi. **Không** để ứng dụng tự tạo user/vhost hoặc tự cài RabbitMQ. Nếu topology đã tồn tại với thuộc tính khác, RabbitMQ sẽ từ chối khai báo; người vận hành phải kiểm tra trước khi bật dispatcher. Không xóa queue đang có dữ liệu để đổi thuộc tính.

## Cấu hình Windows local

Mặc định `DispatcherEnabled=false`; API có thể khởi động mà không kết nối broker. Prompt 04.7.1 đã cài RabbitMQ native riêng cho MediQueue trên cổng 5673/15673; xem [kết quả cài đặt Windows](rabbitmq-native-windows.md). Vhost `mediqueue`, user `mediqueue_app` và mật khẩu trong .NET User Secrets đã được cấu hình. Ví dụ trong PowerShell của **phiên chạy API**:

```powershell
$env:RabbitMq__DispatcherEnabled = 'true'
$env:RabbitMq__HostName = '127.0.0.1'
$env:RabbitMq__Port = '5673'
$env:RabbitMq__VirtualHost = 'mediqueue'
$env:RabbitMq__UserName = 'mediqueue_app'
```

Không nhập mật khẩu thật vào lịch sử shell; API đọc User Secrets khi chạy Development. Kết nối từ host khác cần thiết kế TLS và chứng chỉ phía broker trước khi mở listener; cấu hình hiện chỉ cho phép loopback. Khi bật dispatcher, API kết nối SQL Server hiện có `LAPTOP-AQFGUM9Q\SQLEXPRESS`, database `MediQueue`; không tạo database/migration mới. Chỉ bật sau khi xem xét backlog, vì dispatcher sẽ gửi các outbox pending có thật. Endpoint `GET /health` là liveness; `GET /health/dependencies` báo SQL, trạng thái kết nối RabbitMQ đã quan sát và trạng thái dispatcher, trả 503 nếu thành phần bắt buộc chưa sẵn sàng. Endpoint không phơi secret.

## Kiểm thử và giới hạn xác minh

Test tự động dùng fake publisher để chứng minh route, định dạng, trạng thái thành công/thất bại, retry, cancellation và lỗi SQL sau confirm. Chúng không chứng minh broker/SQL thật. Kiểm thử thật chỉ chạy trên vhost RabbitMQ cô lập và database test đã được phê duyệt; không dùng `MediQueue` chính thức để thử publish hay nhận message. Kiểm tra riêng: topology, confirm, mandatory return, broker ngắt rồi phục hồi, gửi lặp cùng MessageId và backlog. Trước 04.8 chưa có consumer để xác nhận cấp số hoặc xử lý DLQ.

Prompt 04.7.1 đã xác minh broker native thật và ba bài real integration test trên vhost `mediqueue-test`. Các cổng 5672/15672 vẫn thuộc Docker Bài 6; ứng dụng MediQueue dùng 5673/15673. SQL outbox end-to-end và broker recovery bằng restart **chưa xác minh** vì không có database test cô lập được phép ghi; dispatcher trên `MediQueue` thật vẫn tắt.

## Nghiệm thu thủ công khi có RabbitMQ native được phép dùng

Mở PowerShell tại thư mục `DuAn\DT09_HeThongDatLichKhamVaQuanLyHangDoi\Tuan3`. Chạy `.\scripts\Test-RabbitMqNative.ps1` hoặc kiểm tra `Get-Service MediQueueRabbitMQ`, cổng 5673/15673 và cổng Bài 6 5672/15672. Truy cập `http://127.0.0.1:15673` để xem Management UI của broker native, đăng nhập `mediqueue_admin` bằng mật khẩu lấy trực tiếp trên máy qua script [Show-MediQueueRabbitMqAdminPassword.ps1](../scripts/Show-MediQueueRabbitMqAdminPassword.ps1). Kiểm tra vhost `mediqueue`, user ứng dụng và quyền configure/write/read chỉ trên vhost này; không dùng tài khoản mặc định hoặc vhost `/` cho ứng dụng. Chỉ bật dispatcher trên database thật khi người dùng chủ động nghiệm thu.

Trong Terminal 1, cấu hình connection string và JWT signing key từ secret store hiện có. Mật khẩu RabbitMQ của API đã ở .NET User Secrets. **Trước khi bật, kiểm tra Outbox pending bằng truy vấn chỉ đọc ở dưới; toàn bộ message từ 04.5/04.6 có thể được gửi ngay.** Sau khi tự quyết định nghiệm thu:

```powershell
$env:RabbitMq__DispatcherEnabled = 'true'
dotnet run --project .\src\MediQueue.Appointment.Api --launch-profile https
# Sau nghiệm thu: dừng API bằng Ctrl+C, rồi trong terminal đó:
Remove-Item Env:RabbitMq__DispatcherEnabled
```

Terminal 2, cùng thư mục, chạy `dotnet run --project src/MediQueue.Web` với cấu hình Web/API hiện có. Trước khi bật trên `MediQueue` thật, xem **chỉ đọc** các outbox còn tồn đọng từ 04.5/04.6: `SELECT TOP (50) Id, Type, OccurredAtUtc, RetryCount, NextAttemptAtUtc, PublishedAtUtc FROM dbo.OutboxMessages WHERE PublishedAtUtc IS NULL ORDER BY OccurredAtUtc, Id;`. Khi bật dispatcher, các message này có thể được gửi ngay; không xóa chúng để làm sạch UI. Chỉ đặt một lịch thử bằng tài khoản Patient khi đã chủ động nghiệm thu luồng thật. API vẫn trả `PendingNumber`; chưa có Worker nên message cấp số ở trạng thái Ready là bình thường. Xem log `Outbox message {MessageId} confirmed by RabbitMQ`, Management UI ở chế độ quan sát và truy vấn chỉ đọc cùng các cột `Id`, `PublishedAtUtc` để đối chiếu. Không dùng nút Get Messages ở chế độ ack/xóa chỉ để xem.

Thử broker không khả dụng trên môi trường cô lập: tắt broker test, tạo outbox synthetic trên database test đã được phê duyệt, xác nhận bản ghi còn pending và `RetryCount/NextAttemptAtUtc` tăng; khôi phục broker rồi xác nhận publish và `PublishedAtUtc`. Không thực hiện bài thử này trên `MediQueue` thật. API `/health` vẫn sống khi broker vắng mặt; `/health/dependencies` báo degraded khi dispatcher được bật mà broker chưa kết nối. Phiên này chưa chạy bước nghiệm thu end-to-end trên SQL thật vì chưa có database test cô lập được phép ghi.
