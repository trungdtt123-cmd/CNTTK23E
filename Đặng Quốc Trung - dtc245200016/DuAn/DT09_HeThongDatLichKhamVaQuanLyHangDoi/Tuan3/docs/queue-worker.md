# Queue Worker cấp số tự động — Prompt 04.8

## Phạm vi và trạng thái an toàn

`MediQueue.Queue.Worker` là process .NET chạy độc lập trên Windows. `QueueWorker:WorkerEnabled` mặc định **false**; không có automated test nào consume vhost nghiệp vụ `mediqueue`. Worker chỉ subscribe `mediqueue.queue.ticket-issuance.v1`; các queue thông báo và DLQ không có consumer. Hai message cấp số đang Ready trước Prompt 04.8 vẫn phải được người dùng kiểm tra trước khi bật Worker thật.

RabbitMQ Native: `127.0.0.1:5673`, vhost `mediqueue`, user runtime `mediqueue_app`. Cấu hình không chứa mật khẩu. Worker có UserSecretsId riêng và đã được cấp RabbitMQ secret vào User Secrets; Worker cũng có connection string `MediQueue` trong secret store riêng. Không giả định secret của Appointment API tự có hiệu lực trong Worker. Không dùng Docker.

## Luồng xử lý

1. `AsyncEventingBasicConsumer` đăng ký với `autoAck=false`, prefetch mặc định 1. Connection và channel sống suốt phiên consume; mất kết nối thì vòng ngoài tạo connection/channel mới với backoff, không giữ delivery tag cũ. Payload được sao chép trong callback theo yêu cầu của RabbitMQ.Client 7.
2. Parser kiểm tra giới hạn 128 KiB, type `TicketIssuanceRequested`, `ContentType=application/json`, encoding UTF-8, JSON, schema version 1, MessageId/CorrelationId trong properties khớp payload và các ID/ngày/thời điểm hợp lệ. Không tin DoctorId/ngày trong message: processor đọc lại TimeSlot từ SQL và so sánh ngày theo `Asia/Ho_Chi_Minh`.
3. Mỗi lần xử lý tạo DI scope/DbContext mới và bắt đầu SQL transaction `Serializable`. Kiểm tra Inbox `(MessageId, ConsumerName)` trước; nếu đã có thì ACK mà không cấp lại số. Appointment đã hủy được ghi Inbox `Cancelled` và ACK sau commit, không tạo ticket/event. Appointment đã có ticket hợp lệ được ghi Inbox `DuplicateAppointment`, không tăng số; trạng thái mâu thuẫn được phân loại lỗi vĩnh viễn.
4. Appointment `PendingNumber` chưa có ticket: tìm/tạo DailyQueue theo `(DoctorId, ServiceDate)`, gọi `IssueNextNumber()`, tạo QueueTicket Waiting, chuyển Appointment sang Waiting, ghi Inbox `Issued`, AuditLog và QueueChanged Outbox trong **cùng transaction**. DailyQueue.Version tăng cùng LastIssuedNumber. Không sửa TimeSlot.Capacity/BookedCount, không check-in, không publish trực tiếp trong transaction. Schema có unique index cho DailyQueue, AppointmentId, Doctor/ngày/số và Inbox; rowversion hỗ trợ phát hiện tranh chấp. Nhiều Worker có thể gặp deadlock/unique conflict; lần thử lại dùng scope và transaction mới.
5. **Chỉ sau SQL commit** mới gửi ACK trên đúng channel nhận delivery. Nếu commit thành công nhưng ACK thất bại, redelivery thấy Inbox/ticket và kết thúc an toàn. Delivery là at-least-once; kết quả nghiệp vụ hướng tới idempotent, không tuyên bố RabbitMQ exactly-once. Số phản ánh thứ tự cấp thực tế, không cam kết FIFO tuyệt đối theo thời điểm đặt lịch.

Không tạo QueueTransition lúc mới cấp số vì `QueueTicketStatus` hiện không có trạng thái trước `Waiting`; lịch sử tạo được ghi AuditLog. QueueTransition dùng cho các chuyển trạng thái về sau.

## Lỗi, retry và DLQ

- SQL/hạ tầng tạm thời lỗi: giữ message Unacked và thử lại có backoff tối đa 60 giây. Sau `MaxImmediateRetries`, nhịp thử vẫn bị giới hạn; không NACK/requeue nóng và không dùng bộ đếm RAM để quyết định bỏ message. Shutdown hoặc mất channel làm message chưa ACK được broker giao lại.
- Unique/FK conflict được đọc lại trong transaction mới. Nếu tiếp tục mâu thuẫn sau số lần thử có giới hạn, coi là lỗi toàn vẹn cần xem xét và chuyển DLQ; không tự coi mọi `DbUpdateException` là duplicate thành công.
- JSON sai, version/type không hỗ trợ, metadata không khớp hoặc dữ liệu nghiệp vụ mâu thuẫn: publish lại bản gốc vào `mediqueue.dead-letter` với key `ticket.issue.failed.v1`, `mandatory=true`, persistent và publisher confirm; **chỉ ACK message gốc sau confirm**. Nếu publish DLQ hoặc ACK thất bại, channel được đóng và message gốc có thể redelivery. DLQ có thể chứa bản sao nếu confirm thành công nhưng ACK thất bại. Không tự replay hay cấp số từ DLQ.
- Queue hiện là classic; cơ chế chuyển DLQ không được tuyên bố bảo đảm tuyệt đối khi broker gặp sự cố lưu trữ nghiêm trọng. Không purge hoặc xóa queue để xử lý lỗi.

## Kiểm thử và giới hạn

Unit/parser tests kiểm tra quy tắc số, trạng thái và envelope. Real transport tests chỉ chạy trên vhost `mediqueue-test` với **fake SQL handler**, xác minh subscribe/ACK, malformed→DLQ, backoff và shutdown→redelivery. Chúng không chứng minh SQL transaction/concurrency. Không có database test cô lập đã được cho phép ghi, nên SQL integration test 15 kịch bản trong Prompt 04.8 và end-to-end cấp số thật vẫn **NOT VERIFIED**. Không chạy automated SQL write test trên `MediQueue`.

## Người dùng tự nghiệm thu bằng ba Terminal

Trước khi bật Worker, vào `http://127.0.0.1:15673`, chọn vhost `mediqueue`, ghi nhận Ready/Unacked của queue cấp số và DLQ. Đối chiếu hai message tồn đọng với Appointment, DailyQueue và QueueTicket bằng truy vấn **chỉ đọc** hoặc giao diện. Không giả định cả hai lịch vẫn hợp lệ. Bật Dispatcher cũng có thể phát thêm các Outbox pending từ các prompt trước.

Tại thư mục `DuAn\DT09_HeThongDatLichKhamVaQuanLyHangDoi\Tuan3`:

```powershell
# Terminal 1 — API. Chỉ bật sau khi đã xem xét Outbox pending.
$env:RabbitMq__DispatcherEnabled = 'true'
dotnet run --project .\src\MediQueue.Appointment.Api --launch-profile https --no-build

# Terminal 2 — Web MVC, trong một PowerShell khác.
dotnet run --project .\src\MediQueue.Web --launch-profile https --no-build

# Terminal 3 — Worker, trong một PowerShell khác.
# Project có launch profile Development và secret store riêng.
$env:QueueWorker__WorkerEnabled = 'true'
dotnet run --project .\src\MediQueue.Queue.Worker --launch-profile MediQueue.Queue.Worker --no-build
```

Để dừng: `Ctrl+C` trong từng terminal; sau đó `Remove-Item Env:QueueWorker__WorkerEnabled` ở terminal Worker và `Remove-Item Env:RabbitMq__DispatcherEnabled` ở terminal API. Không bật Worker trong terminal dùng cho automated test trên vhost nghiệp vụ.

Sau khi Worker chạy, Ready có thể giảm và Unacked tăng tạm thời; khi xử lý xong, message hợp lệ có Appointment Waiting, một QueueTicket thật (hiển thị `001`, `002`...), DailyQueue.LastIssuedNumber tăng một lần, Inbox và QueueChanged Outbox. Lịch đã Cancelled không có ticket mới. Tải lại trang chi tiết để xem số, không dùng số giả. Kiểm tra DLQ không tăng bất thường. Chỉ chạy đặt lịch thử mới khi bạn chủ động chấp nhận việc ghi vào database thật.
