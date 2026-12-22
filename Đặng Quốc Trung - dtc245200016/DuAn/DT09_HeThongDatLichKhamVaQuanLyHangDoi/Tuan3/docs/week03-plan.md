# Kế hoạch triển khai MediQueue — Tuần 3

## Prompt 04.13.2

Receptionist/Admin Dashboard đã được mở rộng theo ngày khám, danh sách tác nghiệp, tổng hợp bác sĩ và biểu đồ trạng thái Admin. Read model chỉ đọc, không thay schema. Quality gate và giới hạn nghiệm thu được ghi ở [progress.md](progress.md); ý nghĩa KPI và cách tự kiểm tra ở [staff-workspace.md](staff-workspace.md). Chưa chuyển sang 04.14.

## Prompt 04.13.1

Dashboard Patient nhiều lịch, danh sách tiếp nhận Receptionist, chỉ số Admin theo ngày/tài nguyên toàn hệ thống và operational badge đã được triển khai trong working tree Tuần 3. API summary chỉ đọc, không có migration. Tiêu chí nghiệm thu còn cần browser thật tại 360/390/768/1024/1366/1920px, hai phiên đăng nhập và môi trường thử nghiệm cô lập cho luồng ghi SQL/RabbitMQ. Xem [patient-experience.md](patient-experience.md), [staff-workspace.md](staff-workspace.md) và [realtime-notifications.md](realtime-notifications.md). Không chuyển sang giai đoạn tiếp theo trước khi báo cáo quality gate và nghiệm thu.

## 1. Mục tiêu và giới hạn

Tuần 3 kế thừa commit Tuần 2 `3669b69` và hướng tới hoàn thiện luồng đặt lịch, cấp số, điều phối hàng đợi và cập nhật realtime. Mỗi giai đoạn chỉ được đánh dấu hoàn thành khi có mã chạy, kiểm thử phù hợp và bằng chứng cập nhật trong `progress.md`.

Các giới hạn xuyên suốt:

- Duy nhất database `MediQueue` trên `LAPTOP-AQFGUM9Q\SQLEXPRESS`; không tạo database theo tuần.
- Không dùng Docker. RabbitMQ/Erlang chỉ cài native tại 04.7 khi sinh viên cho phép.
- Web MVC chỉ gọi Web API; không truy cập DbContext/SQL Server.
- Giữ bốn Role `Patient`, `Doctor`, `Receptionist`, `Admin` và toàn bộ bảo vệ Identity/JWT/Cookie/antiforgery hiện có.
- Không chạy Migration, SQL ghi hoặc test ghi trên database phát triển nếu chưa có phê duyệt và môi trường test cô lập.
- Mỗi thay đổi phải giữ transactional outbox/inbox, idempotency và concurrency control; không thay RabbitMQ bằng xử lý đồng bộ hoặc in-memory queue.

## 2. Trạng thái checkpoint

| Giai đoạn | Phạm vi | Trạng thái sau Prompt 04.1 |
|---|---|---|
| 04.1 | Khởi tạo và xác minh nền tảng Tuần 3 | Hoàn thành, chờ sinh viên review/commit |
| 04.2 | Quản lý lịch làm việc bác sĩ theo thứ trong tuần | Đã có Domain/DTO/service/API/MVC, kiểm thử unit và API giả lập; SQL Server concurrency và visual QA chưa xác minh |
| 04.3 | Khung giờ khám theo ngày, preview, sinh tự động và sức chứa | Có Domain/DTO/service/API/MVC và kiểm thử không ghi database chính; SQL Server concurrency và visual QA chưa xác minh |
| 04.4 | Patient tìm bác sĩ và slot còn chỗ | Hai route bắt buộc, MVC, DTO và test route/UI đã có; SQL Server read-only và browser visual QA chưa xác minh |
| 04.5 | Patient đặt lịch, giữ chỗ, idempotency và outbox | Có mã API/MVC và test route giả; SQL Server transaction/concurrency chưa xác minh |
| 04.6–04.14 | Các module nghiệp vụ tiếp theo | Chưa bắt đầu |

## 3. Các lát cắt triển khai

### 04.1 — Khởi tạo và xác minh nền tảng

- Kế thừa tracked-only từ commit `3669b69`; xác minh hash và phạm vi Git.
- Rà soát 9 project, dependency, auth, entity/configuration/migration và công cụ môi trường.
- Chạy restore/build/test/format, smoke test trong khả năng môi trường và cập nhật truy vết.
- Gate: không có mã nghiệp vụ mới; không thay đổi database; tài liệu phản ánh đúng PASS/NOT VERIFIED.

### 04.2 — Quản lý lịch làm việc bác sĩ

- API/service/MVC cho DoctorSchedule theo đúng phạm vi Role.
- Validation ngày hiệu lực, giờ bắt đầu/kết thúc, overlap và Department/Room đang hoạt động.
- Gate: unit test invariant; integration test authorization, validation và optimistic concurrency.

### 04.3 — TimeSlot và Capacity

- Sinh/quản lý TimeSlot từ lịch làm việc; tách `Capacity` và `BookedCount`.
- Xử lý trùng slot, giờ Việt Nam, slot quá khứ và cập nhật lịch đã có booking.
- Gate: test boundary thời gian, overlap, capacity và race condition.

### 04.4 — Tra cứu bác sĩ và khung giờ còn chỗ

- Hoàn thiện contract Patient cho `GET /doctors` và `GET /doctors/{id}/slots`.
- Lọc theo chuyên khoa/phòng/bác sĩ/ngày; chỉ trả slot hợp lệ và còn chỗ.
- Gate: API contract, pagination/filter, dữ liệu tối thiểu và không dùng API quản trị để thay thế.

### 04.5 — Đặt lịch khám

- `POST /appointments` kiểm tra ownership, slot tương lai, trùng giờ và capacity.
- Transaction nguyên tử: giữ chỗ, tạo Appointment `PendingNumber`, ghi idempotency và outbox yêu cầu cấp số.
- Không tạo QueueTicket hoặc QueueNumber trong HTTP request.
- Gate: duplicate request không tạo lịch lặp; hai request tranh chỗ không overbook; rollback không để dữ liệu dở dang.

### 04.6 — Tra cứu và hủy lịch

- `GET /appointments/{id}` và `DELETE /appointments/{id}` đúng Role/ownership.
- Hủy trước `Slot.StartAt`, chưa phục vụ; giải phóng chỗ đúng một lần và không tái sử dụng số đã cấp.
- Gate: kiểm thử 401/403/404, hủy lặp, deadline và race với cấp số/phục vụ.
- Đã có mã 04.6: danh sách/chi tiết/hủy và MVC bốn Role; test route/MVC/unit chạy trên test host. SQL concurrency harness chỉ chạy trên database test đã được phê duyệt; chưa xác minh giao dịch thật.

### 04.7 — RabbitMQ và outbox dispatcher

- Prompt 04.7.1 đã cài Erlang/OTP 28.5 và RabbitMQ Native 4.4.2 riêng cho MediQueue; service `MediQueueRabbitMQ`, node `mediqueue@localhost`, AMQP 5673 và Management 15673 chỉ trên loopback. Container Docker Bài 6 giữ nguyên cổng 5672/15672.
- Đã thêm cấu hình User Secrets/biến môi trường, topology durable, DLQ cho queue cấp số, publisher confirm/mandatory và retry backoff.
- Đã thêm dispatcher với SQL application lock, log mã lỗi không chứa secret/PII; mặc định tắt. Chi tiết tại [rabbitmq-outbox.md](rabbitmq-outbox.md).
- Gate broker topology, publish confirm, mandatory return, sai credential/vhost và cổng lỗi: **PASS** qua 3 real integration test trên `mediqueue-test`. Gate SQL outbox end-to-end và recovery bằng restart: **NOT VERIFIED**, vì chưa có database test cô lập được phép ghi. Dispatcher trên `MediQueue` vẫn tắt.

### 04.8 — Queue Worker cấp số

- Đã triển khai consumer async/manual ACK, Inbox `(MessageId, ConsumerName)`, cấp QueueNumber theo Doctor/ngày và ghi QueueTicket, Appointment Waiting, Audit, QueueChanged Outbox cùng transaction `Serializable`.
- Worker mặc định tắt; real broker transport test chỉ trên `mediqueue-test` với fake SQL handler. Xem [queue-worker.md](queue-worker.md).
- Gate SQL concurrency/redelivery end-to-end vẫn **NOT VERIFIED** vì chưa có database test cô lập được phép ghi. Số hiển thị tối thiểu ba chữ số qua View hiện có.

### 04.9 — API tra cứu hàng đợi

Đã triển khai API read-only, MVC theo Role và test giả lập. Query trên SQL Server thật/concurrency chưa xác minh; xem [queue-query.md](queue-query.md).

- `GET /queues/{doctorId}` trả snapshot đúng Role và phạm vi dữ liệu.
- Waiting count/số người phía trước được đếm từ record/trạng thái/thứ tự, không lấy hiệu QueueNumber.
- Gate: authorization/ownership, thứ tự slot rồi QueueNumber, không lộ Patient khác.

### 04.10 — Check-in và điều phối lượt

Đã triển khai command và giao diện theo Role. Người dùng chốt check-in là điều kiện gọi lượt; SQL transaction/concurrency thật chưa nghiệm thu. Xem [queue-operations.md](queue-operations.md).

- Receptionist ghi check-in metadata; check-in không cấp số và không thêm trạng thái Appointment.
- Chỉ Doctor phụ trách được call-next, complete, no-show; call-next là `Waiting → Serving` và không gọi slot tương lai.
- Gate: mỗi Doctor tối đa một `Serving`; race giữa command không phá state; mọi thay đổi ghi `QueueChanged`.

### 04.11 — Notification Service và SignalR

Đã triển khai Notification consumer cho QueueChanged/AppointmentCancelled, Hub có quyền theo tài nguyên, Web proxy và client snapshot/reconnect. Consumer mặc định tắt; broker/HTTPS/browser end-to-end còn NOT VERIFIED. Xem [realtime-notifications.md](realtime-notifications.md).

- Consumer nhận `QueueChanged` qua RabbitMQ rồi phát SignalR; không phát trực tiếp từ transaction nghiệp vụ.
- Hub xác thực và kiểm tra quyền group ở server; client reconnect và tải snapshot sau reconnect.
- Gate: group isolation, duplicate event, reconnect/version và không lộ PII.

### 04.12 — Quy trình Patient

- Tra cứu, đặt/hủy lịch, xem lịch và theo dõi hàng đợi bằng MVC responsive.
- Giữ JWT phía server, loading/empty/error, accessibility và reduced motion.
- Gate: luồng Patient end-to-end, antiforgery, ownership và trải nghiệm mobile.
- Đã triển khai giao diện tổng quan, bộ lọc, chọn slot, xác nhận, danh sách và chi tiết theo dữ liệu API; loading PendingNumber và cập nhật số qua snapshot SignalR. Xem [patient-experience.md](patient-experience.md). Nghiệm thu browser/SQL thật vẫn là gate riêng, không suy ra từ TestServer.

### 04.13 — Quy trình Doctor, Receptionist và Admin

- Doctor quản lý lịch/hàng đợi của mình; Receptionist hỗ trợ đặt/hủy/check-in/theo dõi; Admin quản trị cấu hình và giám sát.
- Không hiển thị placeholder, số liệu giả hoặc nội dung kỹ thuật cho người dùng cuối.
- Gate: authorization backend cho từng command và visual/responsive regression.
- Đã bổ sung dashboard theo phạm vi dữ liệu thật, hàng đợi Doctor có phân khu và trạng thái thao tác, danh sách lọc cho Receptionist/Admin, thẻ mobile và giữ realtime theo Doctor/ngày. Xem [staff-workspace.md](staff-workspace.md). Browser/SQL thật chưa được suy ra từ TestServer.

### 04.14 — Quality gate Tuần 3

- Restore/build/unit/integration/messaging/realtime/end-to-end, concurrency, security, format và smoke.
- Đối chiếu đủ tám yêu cầu, sáu API và minh chứng thực tế; mục chưa kiểm tra phải ghi NOT VERIFIED.
- Gate: không secret/bin/obj trong file dự kiến nộp, Git diff chỉ thuộc `Tuan3`, tài liệu và mã nguồn nhất quán.

## 4. Thứ tự phụ thuộc

`04.2 → 04.3 → 04.4 → 04.5 → 04.6 → 04.7 → 04.8 → 04.9 → 04.10 → 04.11 → 04.12/04.13 → 04.14`

Mỗi giai đoạn phải giữ regression của Tuần 2. Thay đổi schema, package hoặc hạ tầng phải được tách rõ, review trước và không được ngầm thực hiện như một bước phụ.

## 5. Git và bàn giao

- Nhánh: `duan-tuan3-dtc245200016`.
- Một Pull Request Tuần 3: `DuAn-Tuan3 - dtc245200016 - Đặng Quốc Trung`.
- Có thể có nhiều commit thật theo lát cắt; không commit/push/PR tự động.
- Commit khởi tạo đề xuất sau khi sinh viên nghiệm thu 04.1: `chore(tuan3): initialize week three foundation`.
## Prompt 04.13.4 — Website công khai

- Public: `/`, `/find-doctors`, `/find-doctors/{id}/slots`, Login/Register. Chỉ hai GET API discovery mở anonymous; DTO tối thiểu, lọc/phân trang dùng cùng service hiện có.
- Protected: `/dashboard`, GET/POST xác nhận booking, lịch và queue cá nhân, hồ sơ, notification/SignalR, các route nhân viên/quản trị.
- Chọn slot không giữ chỗ. ReturnUrl chỉ chấp nhận path xác nhận slot GUID cùng query `doctorId` GUID và `date` ISO hợp lệ; POST Login/Register luôn lọc lại và xóa ModelState cũ trước render. Patient trở lại preview, staff về Dashboard; lỗi slot hướng dẫn chọn lại.
- Test: anonymous API/MVC, ReturnUrl độc hại, Role, SQL read-only opt-in, build/format. Browser đăng nhập thật và RabbitMQ→SignalR cần nghiệm thu riêng; không ghi dữ liệu vào `MediQueue` trong test.
