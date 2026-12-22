# Lộ trình phát triển và nộp dự án trong 9 tuần

## 1. Nguyên tắc

- Đây là lộ trình nội bộ của MediQueue, không phải tiến độ bắt buộc do giảng viên ban hành.
- Mỗi tuần làm việc trong một thư mục riêng `Tuan1` đến `Tuan9` và chỉ có một Pull Request riêng; một PR có thể chứa nhiều commit thực tế.
- Tuần sau kế thừa tuần trước, không sửa thư mục/PR đã nộp và không làm lại dự án từ đầu.
- Mỗi kết quả phải phân biệt rõ đã triển khai, đã kiểm tra và mới chỉ thiết kế.
- Chỉ commit/push/tạo PR khi sinh viên review và chủ động thực hiện hoặc cho phép.
- Không dùng Docker; không hard-code secret; không tự chạy Migration hay thay đổi hạ tầng khi chưa được duyệt.

Tuần 1 nằm tại `Tuan1`, đã hoàn tất nền tảng đến commit nguồn `dcee864`. Tuần 2 nằm tại `Tuan2` và được chốt tại commit `3669b69`. Tuần 3 nằm tại `Tuan3`, nhánh `duan-tuan3-dtc245200016`, kế thừa snapshot tracked-only của commit Tuần 2; PR dự kiến `DuAn-Tuan3 - dtc245200016 - Đặng Quốc Trung` và chưa có hạn nộp chính thức trong yêu cầu hiện tại.

## 2. Kế hoạch theo tuần

| Tuần / thư mục | Mục tiêu | Sản phẩm dự kiến | Gate chất lượng |
|---|---|---|---|
| Tuần 1 / `Tuan1` | Phân tích, thiết kế và nền tảng | 9 project .NET 10; MVC/API host; Domain/EF/Identity persistence; InitialCreate | Đã hoàn thành: build/test/smoke và schema được xác minh |
| Tuần 2 / `Tuan2` | Identity, Authentication, Authorization, dashboard và danh mục | JWT API, MVC Cookie, 4 dashboard; quản lý User, Department, Room, Doctor và Patient | Role + ownership, CSRF/session, concurrency và không lộ token được kiểm thử |
| Tuần 3 / `Tuan3` | Hoàn thiện luồng đặt lịch và hàng đợi phân tán theo `04.1`–`04.14` | Lịch/slot, sáu API, outbox + RabbitMQ, Queue Worker, queue commands, SignalR và UI bốn Actor | Capacity/concurrency/idempotency, authorization, redelivery, group auth và end-to-end có test |
| Tuần 4 / `Tuan4` | Ổn định sau luồng Tuần 3 | Sửa lỗi tích hợp, bổ sung edge case và hoàn thiện minh chứng còn thiếu | Regression sạch, không làm yếu assertion hoặc thay đổi quy tắc đã chốt |
| Tuần 5 / `Tuan5` | Độ tin cậy messaging | Recovery outbox/inbox, retry/DLQ, quan sát và vận hành Windows | Redelivery không cấp trùng; sự cố tạm thời có đường phục hồi |
| Tuần 6 / `Tuan6` | Realtime và trải nghiệm hàng đợi | Tối ưu snapshot/reconnect, queue version và UX theo Role | Không lộ dữ liệu Patient khác; reconnect không mất trạng thái |
| Tuần 7 / `Tuan7` | Hoàn thiện chức năng và UI/UX | Luồng end-to-end; responsive UI; trạng thái loading/empty/error | Đủ 4 Actor và 8 yêu cầu cốt lõi; UI không thay backend auth |
| Tuần 8 / `Tuan8` | Kiểm thử, bảo mật và tối ưu | Concurrency, idempotency, authorization, performance, hardening | Regression sạch; không secret/PII; recovery paths được kiểm tra |
| Tuần 9 / `Tuan9` | Báo cáo và bảo vệ | Tài liệu chạy Windows; demo script; báo cáo/traceability | Build/test sạch; minh chứng thật; tài liệu nhất quán |

Tiến độ 04.2–04.3: lịch định kỳ và TimeSlot theo ngày có API/MVC. Kiểm chứng concurrency SQL Server cần môi trường test cô lập.

Tiến độ 04.4–04.6: Patient đã có tra cứu bác sĩ/slot, đặt lịch và hủy lịch; bốn Role có danh sách/chi tiết scoped. Route/MVC test chạy trên host giả lập; SQL Server concurrency và browser visual QA vẫn NOT VERIFIED. Queue snapshot thuộc giai đoạn sau.

## 3. Truy vết tám nhóm baseline cốt lõi

Các nhóm dưới đây là baseline bắt buộc được cung cấp trong Prompt 04.1. Đặc tả gốc chi tiết của giảng viên chưa được đọc lại trực tiếp; xem [topic09-requirements-traceability.md](topic09-requirements-traceability.md).

| Yêu cầu | Tuần chính |
|---|---|
| Tra cứu Doctor/phòng và slot còn chỗ | Tuần 3: 04.2–04.4 |
| Đặt/hủy Appointment | Tuần 3: 04.5–04.6 |
| API phát yêu cầu cấp số qua RabbitMQ | Tuần 3: 04.5 ghi outbox, 04.7 có dispatcher mặc định tắt; 04.7.1 đã xác minh broker thật trên vhost test |
| Worker sinh số và cập nhật queue | Tuần 3: 04.8 đã triển khai consumer/Inbox; SQL end-to-end và concurrency thật chưa xác minh |
| Doctor gọi/hoàn thành/NoShow | Tuần 3: 04.10 |
| Phát QueueChanged qua RabbitMQ | Tuần 3: 04.8, 04.10 |
| Notification Service đẩy SignalR | Tuần 3: 04.11 |
| Tra cứu Appointment/queue có phân quyền | Tuần 3: 04.6, 04.9, 04.12–04.13 |

Sáu REST API tối thiểu có trong `api.md` đã có route và test qua host giả lập (6/6), gồm `GET /queues/{doctorId}` từ Prompt 04.9. Query queue với SQL thật và kiểm thử SQL Server cho các luồng ghi vẫn chưa xác minh.

Prompt 04.10 đã bổ sung bốn command check-in/call-next/complete/no-show và giao diện theo Role. Test route/MVC không thay thế nghiệm thu transaction và concurrency trên SQL Server cô lập; xem [queue-operations.md](queue-operations.md).

Prompt 04.11 đã thêm consumer Notification Service, SignalR Hub, proxy Web MVC và client đồng bộ snapshot. Parser/Hub test không thay thế kiểm tra RabbitMQ–HTTPS–browser end-to-end; xem [realtime-notifications.md](realtime-notifications.md).

## 4. Chiến lược kiểm thử tăng dần

| Lớp | Trọng tâm |
|---|---|
| Domain | State, overlap, capacity, queue order, hạn hủy/NoShow |
| API | Validation, Role/ownership, idempotency, ProblemDetails |
| MVC | Cookie, antiforgery, redirect, access denied, token không lộ browser |
| Database | Constraint, rowversion, hai booking tranh chỗ, exact-target guard |
| Messaging | Duplicate, redelivery, retry/DLQ, outbox recovery |
| Realtime | Group authorization, reconnect, version/snapshot |
| End-to-end | Bốn Actor và luồng đề tài 09 trên Windows |

## 5. Rủi ro xuyên suốt

| Rủi ro | Kiểm soát |
|---|---|
| Ghi nhầm database test vào database chính | Duy nhất `MediQueue` cho runtime; write test dùng DB test cô lập và exact-target guard |
| JWT/session lộ hoặc quyền cũ kéo dài | Token server-side, cookie bảo vệ, token ngắn hạn và revocation |
| Overbooking đồng thời | Transaction, conditional update/rowversion và integration test |
| RabbitMQ gửi lặp | Inbox unique, idempotent handler và unique constraint |
| SignalR mất sự kiện | Version + snapshot là source of truth |
| Phạm vi mở rộng quá sớm | Hoàn thành baseline cốt lõi và test trước mục tiêu tùy chọn |

## 6. Quy tắc commit và Pull Request

Không làm giả lịch sử. Mỗi tuần chỉ mở một Pull Request nhưng được phép có nhiều commit. Commit chỉ mô tả kết quả thực tế đã hoàn thành và được review. Kế hoạch Tuần 3 được chia chi tiết tại [week03-plan.md](week03-plan.md).

PR Tuần 3 dự kiến:

```text
DuAn-Tuan3 - dtc245200016 - Đặng Quốc Trung
```

Prompt 04.1 đề xuất commit:

```text
chore(tuan3): initialize week three foundation
```

Prompt 04.12 đã bổ sung luồng Patient trên MVC và contract vị trí phòng tương thích ngược; phần browser/SQL end-to-end nằm ở gate nghiệm thu Tuần 3. Xem [patient-experience.md](patient-experience.md). Không chuyển công việc giao diện Doctor/Receptionist/Admin của 04.13 vào 04.12.

Prompt 04.13 cải thiện không gian Doctor/Receptionist/Admin trên MVC và giữ nguyên quyền API/Hub. Nghiệm thu browser, SQL transaction và broker thật tiếp tục ở gate Tuần 3; xem [staff-workspace.md](staff-workspace.md). Receptionist đặt lịch hộ cần contract/backend riêng vì API đặt lịch hiện chỉ dành cho Patient.

