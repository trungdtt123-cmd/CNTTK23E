# Đối chiếu yêu cầu Đề tài 09

## 1. Nguồn và giới hạn xác minh

Nguồn repository lớp đã kiểm tra là `upstream/main` tại commit `20d0b8f7`. Lịch sử hiện tại đã dọn dữ liệu sinh viên và không chứa đặc tả chi tiết Đề tài 09 để đọc lại trực tiếp. Prompt 04.1 cung cấp tám yêu cầu chức năng và sáu REST API tối thiểu làm baseline bắt buộc cho Tuần 3.

Nguồn này xác nhận:

- Đặng Quốc Trung, MSSV `dtc245200016` được giao đề tài **09 – Hệ thống đặt lịch khám và quản lý hàng đợi**.
- Đường dẫn nộp bắt đầu bằng `Đặng Quốc Trung - dtc245200016/DuAn/DT09_HeThongDatLichKhamVaQuanLyHangDoi/`.
- Dự án kéo dài 9 tuần; mỗi tuần có thư mục và Pull Request riêng.

README lớp xác nhận thông tin sinh viên, đề tài, đường dẫn và quy định 9 tuần nhưng không công bố đặc tả chi tiết về tám nhóm chức năng, sáu REST API tối thiểu, RabbitMQ hoặc SignalR.

> **ORIGINAL TOPIC 09 DOCUMENT – NOT DIRECTLY RE-READ:** bảng dưới dùng nguyên tám yêu cầu và sáu API được cung cấp trong Prompt 04.1. Chúng là baseline bắt buộc của lần triển khai này, nhưng chưa thể dẫn chiếu tới một tệp đặc tả gốc riêng trong workspace.

## 2. Truy vết quy định đã xác minh chính thức

| Mã | Quy định đã xác minh | Bằng chứng trong dự án | Trạng thái |
|---|---|---|---|
| OFF-01 | Đúng sinh viên và MSSV | README này; metadata trong tài liệu | Đạt |
| OFF-02 | Đúng đề tài 09 và tên đề tài | README, `docs/requirements.md` | Đạt |
| OFF-03 | Đúng đường dẫn dự án | `DT09_HeThongDatLichKhamVaQuanLyHangDoi/Tuan3` | Đạt |
| OFF-04 | Phát triển 9 tuần, mỗi tuần một thư mục/PR | `docs/roadmap.md`; cấu trúc `Tuan1`, `Tuan2`, `Tuan3` | Đạt trong phạm vi hiện tại |

## 3. Baseline chức năng chi tiết của MediQueue

Ký hiệu trạng thái:

- **Đã triển khai:** có mã chạy cho đúng luồng yêu cầu.
- **Đã thiết kế/nền tảng:** có tài liệu, Domain/EF/schema nhưng chưa có luồng nghiệp vụ hoàn chỉnh.
- **Chưa triển khai:** được giữ trong roadmap, không xuất hiện như chức năng sẵn có trên UI.
- **Đã kiểm thử thực tế:** có test chạy qua đúng luồng; test entity/metadata riêng lẻ không được tính là test end-to-end của yêu cầu.

| # | Yêu cầu bắt buộc Prompt 04.1 | Thiết kế/nền tảng | Triển khai | Kiểm thử thực tế | Giai đoạn |
|---|---|---|---|---|---|
| 1 | Tra cứu bác sĩ hoặc phòng khám và khung giờ còn chỗ | Doctor/Department/Room/TimeSlot; 04.2 lịch định kỳ, 04.3 slot theo ngày | 04.4 có API Patient và MVC tìm bác sĩ/slot còn chỗ | Route/API/MVC qua test giả lập PASS; SQL Server thật NOT VERIFIED | 04.4 |
| 2 | Đặt hoặc hủy lịch khám | Có Appointment, state, capacity và quy tắc ownership | 04.5 đặt lịch; 04.6 hủy logic, hoàn trả chỗ và giao diện | API/MVC route test giả + unit PASS; SQL transaction/concurrency NOT VERIFIED | 04.5–04.6 |
| 3 | Đưa yêu cầu cấp số vào RabbitMQ để xử lý bất đồng bộ | Có Outbox/Inbox và thiết kế message | 04.5 ghi `TicketIssuanceRequested` vào outbox; 04.7 publisher/dispatcher; 04.7.1 broker native; 04.8 consumer/Inbox | Real broker publish và consumer transport PASS trên vhost test; SQL outbox end-to-end và cấp số thật NOT VERIFIED | 04.5, 04.7, 04.7.1, 04.8 |
| 4 | Queue Worker sinh số và cập nhật trạng thái hàng đợi | Có DailyQueue/QueueTicket và constraint | Worker 04.8 có giao dịch `Serializable`, Inbox, Ticket và QueueChanged Outbox; mặc định tắt | Parser/domain/real transport với fake SQL handler PASS; SQL concurrency/idempotency end-to-end NOT VERIFIED | 04.8 |
| 5 | Cập nhật lượt đang phục vụ theo bác sĩ/phòng khám | Có state machine và unique filtered index `Serving` | 04.10 có check-in, call-next, complete, NoShow và QueueChanged Outbox | Route/Role/MVC test giả PASS; SQL concurrent call-next NOT VERIFIED | 04.10 |
| 6 | Phát sự kiện khi số thứ tự/lượt phục vụ thay đổi | Có Outbox persistence và `QueueChanged` | `OutboxDispatcher` → `queue.changed.v1`; `NotificationConsumer` nhận hai queue, parser trong `NotificationEnvelopeParser` | Parser/Hub TestServer PASS; SQL→broker→consumer end-to-end NOT VERIFIED | 04.7–04.11 |
| 7 | Notification Service gửi cập nhật bằng SignalR | `QueueHub`, `RealtimeDispatcher`, Web proxy/client | Hub `/hubs/queues`, Web `/realtime/hubs/queues`, snapshot qua `QueueApiClient`/Appointment API | Hub authorization và phát QueueChanged qua TestServer PASS; browser/proxy HTTPS và broker thật NOT VERIFIED | 04.11 |
| 8 | Tra cứu lịch hẹn và trạng thái hàng đợi hiện tại | Model/index và snapshot có phân quyền | `AppointmentsController.Details`, `QueuesController.Get`; MVC Details/QueueOverview | Route/Role/MVC test giả PASS; SQL thật và browser realtime NOT VERIFIED | 04.6, 04.9, 04.11 |

Đến 04.13, tám nhóm đều có đường triển khai trong source. Giao diện Patient đã bổ sung tổng quan, đặt lịch và theo dõi PendingNumber/Waiting; Doctor/Receptionist/Admin có dashboard và hàng đợi theo đúng phạm vi API, trong đó Doctor gọi/hoàn thành/NoShow và Receptionist check-in qua command hiện có. Yêu cầu 6–7 mới được xác minh ở mức parser/Hub và MVC TestServer, chưa có nghiệm thu RabbitMQ→browser đầy đủ cho mọi trạng thái. Các kết quả test route/MVC dùng service giả không thay thế kiểm thử SQL Server hoặc HTTPS end-to-end. Sáu REST API tối thiểu ở bảng dưới giữ nguyên contract. Xem [staff-workspace.md](staff-workspace.md).

## 4. Sáu REST API tối thiểu của Prompt 04.1

| Route bắt buộc | Thiết kế | Triển khai/kiểm thử | Ghi chú |
|---|---|---|---|
| `GET /doctors` | Đã thiết kế | Đã triển khai; anonymous API/MVC test PASS | DTO công khai, tách `GET /api/doctors` quản trị; SQL read-only PASS |
| `GET /doctors/{id}/slots` | Đã thiết kế | Đã triển khai; anonymous API/MVC test PASS | Slot còn chỗ theo `BookedCount`; SQL read-only PASS |
| `POST /appointments` | Đã thiết kế | Đã triển khai; route/Role/idempotency test giả PASS | SQL Server transaction/concurrency NOT VERIFIED; ghi outbox, không cấp số đồng bộ |
| `DELETE /appointments/{id}` | Đã thiết kế | Đã triển khai; API/MVC route test giả PASS | Ownership, hạn hủy và giải phóng chỗ trong transaction; SQL thật NOT VERIFIED |
| `GET /appointments/{id}` | Đã thiết kế | Đã triển khai cho bốn Role; route test giả PASS | Patient/Doctor scoped; truy vấn SQL thật NOT VERIFIED |
| `GET /queues/{doctorId}` | Đã thiết kế | Đã triển khai API/MVC và kiểm thử route/Role bằng fake service | SQL thật và concurrency chưa xác minh; xem [queue-query.md](queue-query.md) |

Sáu route này vẫn được giữ trong `docs/api.md` và `docs/roadmap.md`; không dùng các endpoint quản trị Tuần 2 để báo cáo thay thế.

## 5. Chức năng thực tế của Tuần 2

| Phạm vi | Mã/API chính | Kiểm thử |
|---|---|---|
| Authentication/Profile | `/api/account/*`, MVC `/account/*` | Unit + API/MVC integration |
| Dashboard bốn vai trò | `/api/dashboard`, MVC `/dashboard` | Authorization và Web flow |
| User management | `/api/users`, MVC `/Users` | API, MVC, query/validation/security |
| Department/Room | `/api/departments`, `/api/rooms`, MVC tương ứng | API, MVC, dependency rules |
| Doctor/Patient profile | `/api/doctors`, `/api/patients`, MVC tương ứng | API, MVC, ownership/concurrency |

Các endpoint trong bảng này là chức năng quản trị và hồ sơ đã triển khai; chúng không chứng minh hệ thống đặt lịch/hàng đợi đã hoàn tất.

## 6. Điều kiện cập nhật

Khi giảng viên cung cấp đặc tả chi tiết, cần:

1. Lưu đường dẫn/commit/ngày của nguồn chính thức.
2. Đối chiếu từng yêu cầu với baseline hiện tại.
3. Sửa nhãn nguồn và khoảng trống; không tự thêm hoặc bỏ yêu cầu.
4. Cập nhật `requirements.md`, `api.md`, `roadmap.md` và báo cáo nghiệm thu tương ứng.

### Cập nhật Prompt 04.13.4

`GET /doctors` và `GET /doctors/{id}/slots` đã mở anonymous chỉ đọc với DTO discovery hiện có; `/api/doctors` quản trị, `POST /appointments`, lịch cá nhân và queue vẫn được bảo vệ. MVC public đi từ trang chủ → bác sĩ → slot → Login/Register nếu cần → GET preview Patient → POST xác nhận. SQL discovery được kiểm tra bằng test opt-in chỉ đọc; browser thực và broker end-to-end cần nghiệm thu riêng.

