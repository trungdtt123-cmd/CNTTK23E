# Thông báo thời gian thực — Prompt 04.11

## Dashboard nhân viên 04.13.2

Dashboard Receptionist/Admin tái sử dụng một WebSocket badge có sẵn và group `staff:operations` xác thực Role. `OperationsChanged` chỉ là tín hiệu, không mang dữ liệu bệnh nhân. `staff-dashboard.js` gộp tín hiệu gần nhau, gọi lại trang MVC cùng ngày/bộ lọc, kiểm tra Role/ngày trong HTML rồi thay snapshot nội dung; response cũ bị hủy và không ghi đè response mới. Khi mất kết nối, dữ liệu hiện có vẫn hiển thị cùng trạng thái tạm mất kết nối; khi reconnect, focus hoặc tab hiện lại sẽ tải lại. Không có WebSocket riêng cho từng bác sĩ/card và không cộng trừ KPI theo số event. Staff Dashboard ngày quá khứ vẫn giữ ngày chọn khi refresh. Route proxy WebSocket GET/HTTP/2 CONNECT và quyền group giữ nguyên.

## Bổ sung Prompt 04.13.1: operational badge

Web MVC gọi đúng một `GET /api/dashboard/operational-summary` qua typed API client cho mỗi lần làm mới sidebar. Endpoint trả count theo danh tính/Role, giờ server, mốc đánh giá tiếp theo và DoctorId của chính Doctor; không trả dữ liệu bệnh nhân. Badge 0 ẩn, 1–99 hiện số, lớn hơn 99 hiện `99+`; lỗi tải giữ count đã xác nhận và báo chưa cập nhật. Frontend đặt một timer đến mốc gần nhất (hết slot của lịch Patient chưa check-in, giờ bắt đầu của ticket Doctor đã check-in hoặc đầu ngày Việt Nam), đánh giá lại khi tab hiển thị/focus. Không polling liên tục hay tự đổi Appointment/QueueTicket.

Notification Service phát `OperationsChanged` chỉ như tín hiệu invalidation cho group Receptionist/Admin đã kiểm tra Role qua backend; không chứa PatientId/PHI. Doctor dùng subscription queue của chính mình; Patient Dashboard đăng ký tối đa 10 AppointmentId với xác minh sở hữu từng lịch trên một WebSocket. Browser sau event lấy lại snapshot MVC/API. `AppointmentCancelled` cũng invalidates Doctor queue và staff. Route Web proxy `/realtime/hubs/queues` vẫn hỗ trợ WebSocket GET và HTTP/2 CONNECT, giữ HTTPS/Origin/Cookie/JWT phía server. Giới hạn: Patient badge ngoài các lịch đang hiển thị, và Dashboard tổng hợp khi SignalR mất kết nối, sẽ làm mới khi quay lại tab/điều hướng và tại mốc thời gian; chưa có subscription tổng hợp cho toàn bộ lịch Patient. Kiểm tra F12 Network WS, group completion, sự kiện và request summary; cần nghiệm thu trên browser thật.

## Điều tra 04.11.3: trang Patient chưa tự cập nhật

F12 của người dùng xác nhận WebSocket `wss://localhost:7102/realtime/hubs/queues` trả **405**. Web dùng `MapGet` nên chặn HTTP/2 WebSocket `CONNECT` ở endpoint routing trước khi proxy chạy; không phải lỗi Queue Worker. Route đã đổi sang `Map` để nhận cả HTTP/1.1 GET và HTTP/2 CONNECT; handler vẫn từ chối request không có WebSocket feature, không đúng HTTPS/Origin hoặc không có phiên hợp lệ. Log route chỉ ghi Request.Method/Request.Protocol để xác minh transport, không ghi token/cookie. Regression test HTTP/2 CONNECT chọn đúng handler và trả 403 khi không có WebSocket feature thay vì 405. Cần restart **Web MVC**; trong F12 Network → WS kiểm tra handshake thành công (HTTP/1.1 GET → 101, HTTP/2 CONNECT → 200), completion `SubscribeAppointment`, snapshot sau subscribe và cập nhật DOM không cần F5. TestServer chưa chứng minh browser handshake thật; chỉ đánh dấu PASS sau kiểm tra thủ công đó. Xem [hướng dẫn WebSockets ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/websockets?view=aspnetcore-10.0#add-http2-websockets-support-for-existing-controllers) và [RFC 8441](https://www.rfc-editor.org/rfc/rfc8441.html).

Lịch do người dùng xác nhận `D111E399-3284-4CC4-BE65-F57DDB81A5BB` đã `Waiting`, có QueueTicket `006` và QueueChanged Outbox `QueueVersion=7` đã publish. Notification consumer báo `Connected`, nhưng trạng thái đó không chứng minh browser có subscription hoặc event đã tới. View `Details` dành cho Patient render region/AppointmentId, nhãn và script cả khi PendingNumber; focused TestServer test xác nhận điều này. Cần đối chiếu HTML thực tế bằng View Source và DevTools Network → WS tại `https://localhost:7102/my-appointments/{id}`: nếu không có request `/realtime/hubs/queues`, kiểm tra script/DOM/console; nếu status không phải 101, kiểm tra proxy authentication/Origin/TLS; nếu 101, kiểm tra frame handshake `{}`, lời gọi `SubscribeAppointment`, completion và `QueueChanged`, rồi snapshot GET. Không suy ra thành công từ nút Làm mới dữ liệu hoặc health endpoint.

## Luồng và quyền

SQL/Appointment API/Queue Worker là nguồn dữ liệu chính thức. Outbox Dispatcher publish `QueueChanged` (`queue.changed.v1`) và `AppointmentCancelled` (`appointment.cancelled.v1`) lên exchange topic `mediqueue.events`. Notification Service chỉ consume hai queue `mediqueue.notification.queue-changed.v1` và `mediqueue.notification.appointment-cancelled.v1`, phát tín hiệu nhỏ qua SignalR `/hubs/queues`; browser đọc lại snapshot từ Web MVC → API. Service không truy cập SQL, không thực hiện command đặt lịch/cấp số/điều phối.

Web MVC giữ JWT trong session store phía server. Browser kết nối WebSocket cùng origin `/realtime/hubs/queues` bằng cookie; Web kiểm tra cookie, Origin và HTTPS, sau đó proxy **duy nhất route Hub** qua WSS, gắn JWT trong Authorization header tới Notification Service. Browser không nhận JWT. Notification Service gọi `GET /api/account/me` của Appointment API để xác minh JWT, SecurityStamp, Role và tình trạng tài khoản. Khi `SubscribeAppointment(id)`, Patient phải đọc được `GET /appointments/{id}`; khi `SubscribeQueue(doctorId,date)`, Doctor/Receptionist/Admin phải đọc được `GET /queues/{doctorId}?date=...`. Group được tạo tập trung theo `appointment:{id}` hoặc `queue:{doctorId}:{date}`; browser không truyền tên group. Một connection tối đa một subscription mỗi loại. Trước **mỗi lần phát** service kiểm tra lại phiên và quyền tài nguyên; quyền bị thu hồi sẽ bị gỡ subscription. Proxy đóng kết nối khi JWT trong session hết hạn. API vẫn kiểm tra quyền lại khi Web tải snapshot.

Patient đăng ký theo AppointmentId đã xác thực ngay khi trạng thái còn `PendingNumber`, nên không cần chờ QueueTicket. `QueueChanged` gửi tới group lịch hẹn và queue; `AppointmentCancelled` gửi tới group lịch hẹn. Staff theo dõi group queue của bác sĩ/ngày hiện chọn. Không dùng `Clients.All`, không gửi tên hay thông tin y tế qua SignalR.

## Consumer và delivery

`Notification:ConsumerEnabled` mặc định `false`. Consumer dùng RabbitMQ.Client 7.2.2, manual ACK, prefetch 1 mặc định, hai channel riêng, kết nối sống lâu và reconnect có backoff. Body được copy trong callback. Parser giới hạn 128 KiB, UTF-8 nghiêm ngặt, JSON, type/queue, version 1 và MessageId/CorrelationId trùng properties; chấp nhận contract của producer 04.5–04.10, không yêu cầu PatientId hay QueueVersion trên `AppointmentCancelled`. Không khai báo lại topology nghiệp vụ; consumer chỉ passive-declare hai queue. ACK sau khi dispatch hoàn tất, kể cả khi không có browser online. Dispatch và ACK không nguyên tử: redelivery có thể phát tín hiệu lặp. Đây là tín hiệu invalidation, không phải exactly-once delivery.

Message sai được republish persistent/mandatory với publisher confirm tới exchange đã có `mediqueue.dead-letter`, key `notification.failed.v1`, **chỉ ACK gốc khi đích xác nhận**. Cần tạo riêng queue `mediqueue.notification.dlq` và binding key đó trên vhost nghiệp vụ sau khi review topology; không dùng DLQ cấp số, không purge/recreate queue. Nếu DLQ chưa được bind, message sai giữ Unacked/redelivery và consumer báo reconnect; không âm thầm bỏ message. Lỗi tạm thời giữ delivery và retry có backoff tối đa 60 giây; không hot requeue.

### Kiểm tra cấu hình 04.11.1 và topology cần duyệt

Ngày 21/12/2026: Windows Service `MediQueueRabbitMQ` đang Running; cổng native `5673/15673` và cổng Bài 6 `5672/15672` đều mở. Không có thao tác tới Docker Bài 6. API User Secrets có `RabbitMq:Password`; Notification Service đã được cấp `Notification:Password` vào **UserSecretsId riêng** và đối chiếu khớp credential app hiện có mà không in giá trị. Web cấu hình `wss://localhost:7103/hubs/queues`, Notification trỏ `https://localhost:7101/`. Không cần JWT signing key ở Notification vì `GET /api/account/me` của Appointment API xác minh phiên và SecurityStamp.

Management API từ `mediqueue_app` trả `not_authorised` vì user này không có management tag; DPAPI admin/test không giải mã được trong phiên công cụ. Vì vậy topology và số message thực tế **chưa xác minh** ở vhost `mediqueue`/`mediqueue-test`; không suy ra từ source rằng binding đã tồn tại. Credential test vhost không có trong environment nên chưa provision/test trên `mediqueue-test`. Không bật consumer trên vhost nghiệp vụ.

**Đề xuất provision sau khi được duyệt:** trên vhost `mediqueue-test` trước, rồi trình người dùng xác nhận riêng cho `mediqueue`, kiểm tra nếu queue/binding đã có thì giữ nguyên. Exchange hiện dùng theo source là `mediqueue.dead-letter` loại **direct**, durable. Queue mới `mediqueue.notification.dlq`: durable, non-exclusive, auto-delete=false, arguments rỗng. Binding từ exchange tới queue với routing key `notification.failed.v1`. Không sửa arguments hoặc binding của hai notification queue đang có, không dùng `mediqueue.queue.ticket-issuance.dlq`. Quyền hiện được tài liệu native ghi là `^mediqueue\.` cho configure/write/read của `mediqueue_test` trên test và `mediqueue_app` trên nghiệp vụ; tên exchange/queue mới khớp regex đó, nên **không đề xuất mở rộng quyền**. Quyền thực tế vẫn cần kiểm tra lại bằng tài khoản quản trị được phép trước khi áp dụng. Khai báo cùng tên/cùng thuộc tính và cùng binding là thao tác idempotent; nếu thuộc tính hiện có khác, dừng và báo cáo thay vì ghi đè.

Không thêm Inbox SQL cho tín hiệu invalidation: phiên browser đọc lại API, so `QueueVersion` riêng từng Doctor/ngày và không ghi đè snapshot mới bằng response cũ. Tín hiệu trùng chỉ làm tăng tối đa số lần đọc; trang gộp tín hiệu trong 160 ms, retry snapshot cũ tối đa ba lần, không polling định kỳ. Sau subscribe/reconnect luôn tải snapshot để lấp khoảng trống sự kiện. Khi mất kết nối giữ nguyên nội dung đang hiển thị, báo trạng thái thực; modal và command đang xử lý được giữ, cập nhật sau khi modal đóng.

## Cấu hình và chạy bốn Terminal

### Chẩn đoán `PendingNumber` ngày 21/12/2026

API `/health/dependencies` đã báo Dispatcher `Enabled`, SQL và RabbitMQ `Connected`; Notification `/health` báo consumer `Connected`. Outbox của ứng viên `ECD3457C-31CE-4C6B-86DB-C4027E379FC7` đã publish, nhưng SQL chưa có Inbox/QueueTicket và **Queue Worker không chạy** tại thời điểm kiểm tra. Đây là khoảng đứt giữa broker và cấp số, không phải bằng chứng lỗi SignalR. Worker mặc định tắt; ba process API/Web/Notification không thay thế Worker. Cần xác nhận mã lịch với người dùng và kiểm tra Ready/Unacked/DLQ của `mediqueue.queue.ticket-issuance.v1` trước khi tự bật Worker. Không replay, purge hoặc sửa trạng thái SQL. `PendingNumber` không cần QueueTicketId để đăng ký SignalR: Patient dùng `AppointmentId`.

Sau khi người dùng chủ động bật Worker ở Terminal thứ ba, phải thấy log kết nối đúng vhost `mediqueue`, nhận và ACK message sau SQL commit; tra lại chính AppointmentId để xác nhận `Waiting`, QueueTicket một bản ghi và Inbox `Issued`. Tiếp đó kiểm tra QueueChanged Outbox publish, Notification ACK và giao diện Patient tự cập nhật. Nếu message nằm trong DLQ hoặc không còn ở queue nhưng chưa có Inbox, dừng tại bước điều tra; chỉ replay bằng MessageId/contract cũ sau khi đã kiểm tra idempotency và được phép riêng.

Notification Service có UserSecretsId riêng; `Notification:ApiBaseAddress` mặc định `https://localhost:7101/`, `RealtimeProxy:HubAddress` ở Web là `wss://localhost:7103/hubs/queues`. Không bỏ xác thực chứng chỉ. RabbitMQ Native dùng `127.0.0.1:5673`, vhost `mediqueue`; username development `mediqueue_app`, mật khẩu chỉ cấp qua User Secrets hoặc biến môi trường của Terminal Notification. Kiểm tra backlog Ready/Unacked của **cả hai queue** và Outbox pending trước khi chủ động bật Dispatcher, Worker hoặc Consumer: message cũ có thể được xử lý ngay. Cấu hình binding DLQ riêng trước khi bật Consumer.

Tại thư mục Tuan3, trên bốn PowerShell độc lập:

```powershell
# 1 — Appointment API (chỉ sau khi đã xem Outbox pending)
$env:RabbitMq__DispatcherEnabled = 'true'
dotnet run --project .\src\MediQueue.Appointment.Api --launch-profile https

# 2 — Web MVC
dotnet run --project .\src\MediQueue.Web --launch-profile https

# 3 — Queue Worker (chỉ sau khi đã xem queue cấp số)
$env:QueueWorker__WorkerEnabled = 'true'
dotnet run --project .\src\MediQueue.Queue.Worker --launch-profile MediQueue.Queue.Worker

# 4 — Notification Service (cần secret RabbitMQ riêng)
$env:Notification__ConsumerEnabled = 'true'
dotnet run --project .\src\MediQueue.Notification.Service --launch-profile https
```

Dừng từng process bằng `Ctrl+C`, rồi bỏ các biến enable tương ứng trong Terminal đó. Không bật các flag này trong automated test trên vhost `mediqueue`. `/health` của Notification trả trạng thái host và `consumer=Disabled/Connecting/Connected/Reconnecting/Stopped`; host hoạt động không đồng nghĩa broker hoặc browser đã nhận đủ event.

## Checklist nghiệm thu

1. Trên vhost `mediqueue-test`, kiểm tra QueueChanged/AppointmentCancelled thật, ACK, malformed→DLQ, reconnect và redelivery với credential được phép; không consume vhost nghiệp vụ bằng test tự động.
2. Trên môi trường demo đã chủ động cho phép, mở Patient ở trang `PendingNumber`; đặt lịch, đợi Worker/Dispatcher/Consumer và kiểm tra số thật tự hiện không cần F5. Receptionist check-in; Doctor gọi/hoàn thành hoặc xác nhận NoShow khi đủ điều kiện; Patient và bảng staff tự cập nhật.
3. Hủy lịch đủ điều kiện và đối chiếu `AppointmentCancelled`; thử hai Patient, Doctor khác, logout/thu hồi quyền và kết nối lại. Kiểm tra JWT không nằm trong HTML/JS/storage/URL, không có thông tin bệnh nhân trong SignalR payload.
4. Dừng Notification Service trong demo, xác minh dữ liệu cũ vẫn hiển thị và nhãn mất kết nối; khởi động lại, kiểm tra snapshot mới. So `QueueVersion` và dữ liệu SQL/API, không dùng Ready=0 làm bằng chứng duy nhất.

Test parser, Hub authorization và tín hiệu qua TestServer đã chạy; **broker end-to-end, WebSocket proxy HTTPS thật, browser visual/JS và SQL-backed flow chưa nghiệm thu** trong phiên công cụ. Không cài Node/browser tool để né giới hạn môi trường.

### Cập nhật giao diện Patient 04.12

`Details.cshtml` gắn `data-realtime-kind="appointment"` ngay cả khi `PendingNumber` chưa có QueueTicket. Client chỉ hiển thị loading khi snapshot thật còn PendingNumber; nếu chờ quá 12 giây chỉ đổi lời hướng dẫn, không phát command hoặc tự đổi trạng thái. Khi `QueueChanged` tới, client tải lại Appointment và Queue snapshot có phân quyền, kiểm tra version/phạm vi và bỏ response cũ theo cơ chế hiện có. Số thật được hiển thị ngay; toast cấp số chỉ phát một lần khi phiên đang theo dõi thấy chuyển từ PendingNumber sang Waiting có số. Reconnect tải snapshot nhưng không phát lại toast. Xem [patient-experience.md](patient-experience.md) để nghiệm thu thủ công.

### Cập nhật giao diện nhân viên 04.13

`Queues/Index.cshtml` giữ subscription theo queue của Doctor/ngày đang xem, kể cả khi không có ticket. Ngày mặc định Việt Nam được render vào ô lọc và truyền tường minh tới API; chuyển bác sĩ/ngày làm tải trang mới, kết nối cũ được đóng khi rời trang. Trang hiển thị trạng thái kết nối, snapshot mới thay đúng vùng dữ liệu, giữ nút làm mới thủ công. Không đăng ký Hub toàn hệ thống hoặc chuyển sang polling. Xem [staff-workspace.md](staff-workspace.md).

Smoke 04.11.1: TestServer xác minh cookie/route proxy và tải static client; HTTPS thực tế vẫn **NOT VERIFIED** vì `dotnet dev-certs https --check` báo chưa có certificate hợp lệ. Không tạo/trust certificate hay bỏ kiểm tra TLS chỉ để chạy smoke.
