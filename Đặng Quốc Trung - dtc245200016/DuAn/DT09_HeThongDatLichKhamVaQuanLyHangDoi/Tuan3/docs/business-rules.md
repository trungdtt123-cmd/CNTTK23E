# Quy tắc nghiệp vụ

## Badge vận hành và thời hạn nhắc lịch (04.13.1)

- Badge là số lịch/công việc cần chú ý, không phải số thông báo chưa đọc; click menu không làm giảm số. Patient tính PendingNumber/Waiting chưa check-in chỉ đến **trước** `TimeSlot.EndAtUtc`; Waiting đã check-in và Serving vẫn được tính cho đến khi trạng thái nghiệp vụ đổi. Completed/Cancelled/NoShow không được tính. Mốc đúng `EndAtUtc` đã hết hạn nhắc.
- Hết hạn nhắc lịch chỉ thay đổi read model/badge; không tự Cancelled/NoShow, không hoàn trả sức chứa và không tái sử dụng QueueNumber. Quyền hủy vẫn dựa trên `StartAtUtc`; check-in vẫn dựa trên đúng ngày và Waiting có ticket; Doctor call-next vẫn dựa trên check-in, giờ bắt đầu slot và không có Serving.
- Receptionist badge tiếp nhận dùng lịch Waiting có ticket Waiting, chưa check-in, đúng ngày Việt Nam, kể cả khi slot đã qua giờ nếu backend còn cho phép. Doctor badge gọi lượt chỉ gồm Waiting đã check-in, slot đã đến giờ, đúng Doctor/ngày; Admin chỉ thấy tổng hợp theo ngày. Tất cả ranh giới so sánh trên instant UTC lấy từ TimeProvider của API, ngày nghiệp vụ theo Việt Nam.

## Tra cứu bác sĩ và khung giờ còn chỗ (04.4)

- Guest và Patient được dùng hai route discovery chỉ đọc `/doctors` và `/doctors/{id}/slots`; các API quản trị `/api/doctors` và `/api/time-slots` giữ nguyên quyền cũ. DTO chỉ chứa tên hiển thị, chuyên khoa, phòng và số chỗ, không chứa dữ liệu Identity hoặc bệnh nhân. Chọn slot trước đăng nhập không giữ chỗ, không tạo Appointment/Outbox; chỉ Patient xác nhận POST mới đặt lịch theo kiểm tra capacity hiện có. Slot có thể hết chỗ trong lúc đăng nhập; GET xác nhận phải tải lại preview và hướng dẫn chọn lại.
- Bác sĩ hiển thị khi hồ sơ, tài khoản và chuyên khoa đều hoạt động. Bộ lọc phòng dựa trên lịch làm việc hoặc slot thực tế; bác sĩ không có phòng cố định trong schema.
- Slot còn chỗ khi bác sĩ, tài khoản, chuyên khoa, phòng, lịch nguồn và slot đều hoạt động; slot chưa bắt đầu, gắn đúng bác sĩ/phòng theo lịch, `BookedCount` hợp lệ và nhỏ hơn `Capacity`. Số chỗ còn lại lấy từ `Capacity - BookedCount`, không từ QueueNumber. Dữ liệu vượt sức chứa được đánh dấu lỗi invariant, không hiển thị như còn chỗ.
- Discovery chỉ đọc dữ liệu tại thời điểm truy vấn, không giữ chỗ hoặc tạo Appointment. Giai đoạn đặt lịch phải kiểm tra lại trong transaction.

## Khung giờ khám theo ngày (04.3)

- Từ lịch làm việc định kỳ đang hoạt động, Admin sinh slot vào đúng thứ trong khoảng tối đa 30 ngày. Thời lượng hỗ trợ 15/20/30/45/60 phút, mặc định 30 phút; sức chứa từ 1 đến 100, mặc định 1. Đây là cấu hình triển khai ban đầu, không phải yêu cầu cố định của đề tài.
- Mỗi slot đủ thời lượng nằm trọn trong lịch; phần lẻ cuối buổi bị bỏ qua và hiển thị ở preview. Slot đã qua giờ bắt đầu theo `Asia/Ho_Chi_Minh` không được tạo mới.
- Sinh lại slot giống hệt giữ nguyên, kể cả khi slot đã đóng. Slot giao nhau hoặc khác cấu hình gây 409 cho cả batch. Preview không ghi dữ liệu; generation kiểm tra lại trong transaction `Serializable`.
- `BookedCount` là nguồn số chỗ đã đặt; số chỗ còn lại bằng `Capacity - BookedCount`. Admin không sửa `BookedCount` trực tiếp, không giảm `Capacity` dưới số đã đặt và không sửa slot đã bắt đầu.
- Đóng slot không tự hủy lịch hẹn; nếu đã có bất kỳ Appointment thì trả 409. Mở lại kiểm tra lịch, bác sĩ, chuyên khoa, tài khoản, phòng và xung đột. AuditLog lưu UTC cùng transaction. Chưa triển khai đặt lịch trong 04.3.

## Lịch làm việc bác sĩ định kỳ (04.2)

Lịch áp dụng theo thứ trong tuần, theo giờ Việt Nam. Khoảng giờ là nửa mở `[StartTime, EndTime)`; hai lịch liền kề hợp lệ. Trên cùng thứ, lịch hoạt động không được chồng giờ cho cùng bác sĩ hoặc cùng phòng. Bác sĩ, tài khoản, chuyên khoa và phòng phải hoạt động. Tạo/sửa/kích hoạt lại kiểm tra điều kiện trong transaction `Serializable`; xung đột trả 409. Lịch đã có bất kỳ TimeSlot liên kết không được sửa hoặc vô hiệu hóa; không xóa cứng, không tự thay đổi Appointment hoặc QueueTicket. AuditLog lưu UTC cùng transaction. Chưa tạo TimeSlot từ lịch định kỳ.

## 1. Quy ước

- Mọi quy tắc được thực thi ở backend; validation phía client chỉ hỗ trợ trải nghiệm.
- `Appointment` là lịch đã giữ chỗ; `QueueTicket` là số thứ tự được cấp bất đồng bộ.
- Ngày phục vụ và mọi điều kiện thời gian nghiệp vụ được xác định theo `Asia/Ho_Chi_Minh`; timestamp kỹ thuật lưu UTC.
- Database constraint là lớp bảo vệ cuối cho invariant có thể biểu diễn bằng dữ liệu.

## 2. Quy tắc lịch và sức chứa

| Mã | Quy tắc | Cách bảo vệ dự kiến |
|---|---|---|
| BR-APT-01 | Không đặt slot đã qua | So sánh `Slot.StartAt` với thời điểm hiện tại theo múi giờ nghiệp vụ |
| BR-APT-02 | Không đặt slot inactive/cancelled | Kiểm tra trạng thái trong transaction |
| BR-APT-03 | Không đặt slot hết chỗ | Cập nhật `BookedCount` có điều kiện `< Capacity` + concurrency token |
| BR-APT-04 | Patient không có hai Appointment active chồng thời gian | Truy vấn overlap với `SERIALIZABLE` range lock/khóa theo Patient; integration test concurrent |
| BR-APT-05 | Capacity phải lớn hơn 0; `BookedCount` nằm trong `[0, Capacity]` | Check constraint và domain validation |
| BR-APT-06 | Hủy hợp lệ giải phóng đúng một chỗ | State transition có điều kiện trong cùng transaction; hủy lặp là no-op |
| BR-APT-07 | Chỉ hủy trước `Slot.StartAt` khi chưa phục vụ và chưa check-in | Chỉ `PendingNumber`/`Waiting` được chuyển `Cancelled`; so sánh instant UTC tương ứng giờ Việt Nam; `CheckedInAtUtc` phải null |
| BR-APT-08 | Receptionist thao tác hộ phải chỉ rõ Patient và người thực hiện | `PatientUserId`, `CreatedByUserId`, audit log |
| BR-APT-09 | Check-in chỉ là thông tin tiếp nhận | Ghi `CheckedInAtUtc/CheckedInByUserId`; không đổi trạng thái và không quyết định cấp số |

Điều kiện chồng thời gian:

```text
existing.StartAt < requested.EndAt AND requested.StartAt < existing.EndAt
```

Chỉ Appointment ở trạng thái giữ chỗ (`PendingNumber`, `Waiting`, `Serving`) tham gia kiểm tra trùng.

Từ 04.6, Patient chỉ đọc/hủy lịch của mình, Doctor chỉ đọc lịch của mình; Receptionist tra cứu và hỗ trợ hủy trong một cơ sở theo quyết định Actor đã chốt; Admin tra cứu, không hủy trong giai đoạn này. Hủy lặp sau khi đã `Cancelled` trả thành công mà không giảm `BookedCount`, không ghi thêm AuditLog/Outbox/QueueTransition. Hủy Waiting có QueueTicket thì ticket đổi sang `Cancelled`, tăng `DailyQueue.Version` và ghi QueueTransition trong cùng transaction. Số đã cấp và `DailyQueue.LastIssuedNumber` giữ nguyên. Slot đã đóng không tự mở lại. Worker tương lai phải đọc lại Appointment và bỏ qua yêu cầu cấp số của lịch đã hủy.

## 3. Quy tắc cấp số và hàng đợi

| Mã | Quy tắc | Cách bảo vệ dự kiến |
|---|---|---|
| BR-QUE-01 | Cấp số chỉ qua RabbitMQ/Queue Worker | API chỉ tạo `TicketIssuanceRequested`, không sinh QueueNumber |
| BR-QUE-02 | Một Appointment tối đa một QueueTicket | Unique index trên `QueueTickets.AppointmentId` |
| BR-QUE-03 | QueueNumber duy nhất theo Doctor/ngày | Unique index `(DoctorId, ServiceDate, QueueNumber)` |
| BR-QUE-04 | Không cấp số cho Appointment đã hủy/không hợp lệ | Worker đọc lại trạng thái trong transaction trước khi tạo |
| BR-QUE-05 | Thứ tự phục vụ theo slot rồi QueueNumber trong slot | `ORDER BY Slot.StartAt, QueueNumber`; chỉ xét `Slot.StartAt <= now` |
| BR-QUE-06 | Không gọi ticket `Cancelled`, `NoShow` hoặc `Completed` | State predicate trong command; v1 không gọi lại NoShow |
| BR-QUE-07 | Mỗi Doctor tối đa một ticket `Serving` | `DoctorId` trên QueueTicket + filtered unique index khi `Status='Serving'` |
| BR-QUE-08 | Doctor chỉ điều phối queue của mình | Authorization policy `DoctorQueueOwner` |
| BR-QUE-09 | Chuyển trạng thái phải đúng state machine | Domain method + conditional update/concurrency token |
| BR-QUE-10 | Mọi thay đổi queue tăng `Version` và phát event | DailyQueue version + transactional outbox |
| BR-QUE-11 | QueueNumber bắt đầu từ 1 mỗi Doctor/ngày, không tái sử dụng | `LastIssuedNumber` chỉ tăng; hủy/NoShow không giảm counter |
| BR-QUE-12 | Hiển thị QueueNumber tối thiểu ba chữ số | Lưu số nguyên; định dạng `D3`: 1 → `001`, 12 → `012`, 1000 → `1000` |
| BR-QUE-13 | WaitingCount/peopleAhead không suy ra bằng phép trừ số | Đếm bản ghi `Waiting` thỏa điều kiện và đứng trước theo thứ tự phục vụ |
| BR-QUE-14 | `call-next` không dùng trạng thái Called | Chuyển trực tiếp Appointment/QueueTicket `Waiting → Serving` |
| BR-QUE-15 | Chỉ Doctor xác nhận NoShow cho lượt đủ điều kiện | Lượt phải là Waiting kế tiếp, slot đã đến giờ và Doctor đang không phục vụ lượt khác |

Quyết định Prompt 04.10: Doctor **chỉ gọi lượt đã check-in**; check-in vẫn không phải điều kiện cấp số. Receptionist check-in trong đúng ngày khám Việt Nam, chỉ khi Appointment và QueueTicket đều Waiting. NoShow là xác nhận thủ công cho ticket Waiting đầu tiên đã đến giờ, chưa check-in và khi Doctor không phục vụ lượt khác; không thêm khoảng phạt tùy ý. Xem [queue-operations.md](queue-operations.md).

Mỗi `DailyQueue` giữ `LastIssuedNumber`, khởi tạo 0 cho từng `(DoctorId, ServiceDate)`. Worker khóa/cập nhật hàng trong transaction, tăng một đơn vị rồi dùng giá trị mới; vì vậy số đầu ngày là 1 và số đã hủy không được tái sử dụng. Unique index vẫn là lớp bảo vệ cuối. Không dùng `MAX(QueueNumber) + 1` ngoài transaction.

## 4. Quy tắc message và thời gian thực

| Mã | Quy tắc | Cách bảo vệ dự kiến |
|---|---|---|
| BR-MSG-01 | Mọi message có `MessageId`, `OccurredAtUtc`, `CorrelationId`, version schema | Message envelope trong Contracts |
| BR-MSG-02 | Consumer idempotent với giao hàng lặp | Unique `InboxMessages(MessageId, Consumer)` |
| BR-MSG-03 | Chỉ ack sau khi transaction xử lý commit | Manual acknowledgement |
| BR-MSG-04 | Không mất message khi DB commit nhưng RabbitMQ lỗi | Transactional outbox và publisher retry |
| BR-MSG-05 | Lỗi tạm thời retry có giới hạn; poison message vào DLQ | Retry/backoff + dead-letter exchange |
| BR-RT-01 | Client không coi SignalR là nguồn dữ liệu chuẩn | SQL snapshot/API là source of truth |
| BR-RT-02 | Client bỏ event cũ/trùng | So sánh `QueueVersion`/`EventId` |
| BR-RT-03 | Reconnect phải đồng bộ lại snapshot | Automatic reconnect + `GET /queues/{doctorId}` |

Checkpoint 04.7: publisher đã chờ confirm, kiểm tra mandatory return, giữ outbox pending khi lỗi và backoff tối đa một giờ; SQL session application lock điều phối nhiều dispatcher. Queue cấp số đã có DLX/DLQ nhưng consumer, giới hạn số lần retry của consumer và thao tác ack/reject chỉ thuộc 04.8. Dispatcher mặc định tắt khi chưa xác minh broker native; xem [rabbitmq-outbox.md](rabbitmq-outbox.md).

## 5. Quy tắc quyền và riêng tư

| Mã | Quy tắc |
|---|---|
| BR-AUTH-01 | Chỉ Patient tự đăng ký; Role do server gán, không nhận từ form đăng ký |
| BR-AUTH-02 | Doctor và Receptionist do Admin tạo/cấp Role |
| BR-AUTH-03 | Patient chỉ truy cập Appointment/QueueTicket của mình |
| BR-AUTH-04 | Doctor chỉ xem lịch và điều phối queue liên kết với chính mình |
| BR-AUTH-05 | Receptionist chỉ dùng các endpoint hỗ trợ được cấp; thao tác phải audit |
| BR-AUTH-06 | Admin mới quản lý Role/dữ liệu nền/báo cáo |
| BR-AUTH-07 | Queue yêu cầu đăng nhập; payload Patient không chứa dữ liệu Patient khác |
| BR-AUTH-08 | SignalR xác thực JWT và server kiểm tra quyền trước khi join group |
| BR-AUTH-09 | V1 chỉ có JWT Access Token thời hạn hữu hạn, không Refresh Token và không lưu bền vững trong local/session storage |
| BR-AUTH-10 | MVC dùng Cookie Authentication; JWT chỉ lưu phía server và không lộ cho JavaScript/browser storage |
| BR-AUTH-11 | Cookie sống tối đa 30 phút, không sliding và không vượt thời hạn JWT; restart Web làm mất session in-memory |
| BR-AUTH-12 | Mọi POST MVC có antiforgery; logout chỉ nhận POST và luôn xóa phiên local kể cả API tạm lỗi |
| BR-AUTH-13 | Return URL sau login chỉ chấp nhận URL local; URL ngoài site bị bỏ qua |
| BR-AUTH-14 | Trước nội dung riêng tư, Web đối chiếu session với Account API; 401 kết thúc phiên, 403 không được nâng quyền |
| BR-AUTH-15 | Dashboard API chỉ lấy UserId/Role từ JWT đã xác minh; không cho query/form ghi đè danh tính hoặc ownership |
| BR-AUTH-16 | Doctor/Patient Dashboard chỉ trả profile gắn với UserId hiện tại; Receptionist/Admin chỉ nhận aggregate đúng phạm vi |
| BR-AUTH-17 | Response Dashboard không cache và không chứa password hash, security stamp, JWT hoặc entity persistence |
| BR-AUTH-11 | Mọi MVC form thay đổi trạng thái phải kiểm tra antiforgery; cookie dùng HttpOnly/Secure/SameSite phù hợp |
| BR-AUTH-12 | Thời hạn cookie không vượt JWT; logout, khóa tài khoản hoặc thay đổi quyền phải xử lý phiên cũ theo chiến lược thu hồi đã duyệt |
| BR-AUTH-13 | Chỉ Patient tự đăng ký; tài khoản Doctor/Receptionist do Admin cấp; backend không tin Role từ client |
| BR-AUTH-14 | Password tối thiểu 12 ký tự; khóa 15 phút sau 5 lần sai; login/register có rate limit |
| BR-AUTH-15 | JWT HS256 có issuer/audience cố định, hạn 30 phút, clock skew tối đa 30 giây và key ngẫu nhiên tối thiểu 256 bit |
| BR-AUTH-16 | Mỗi request xác thực phải kiểm tra user còn active, không lock, đúng duy nhất một Role và fingerprint SecurityStamp còn khớp |
| BR-AUTH-17 | Logout/đổi mật khẩu/khóa/đổi Role làm Access Token cũ mất hiệu lực; v1 thu hồi toàn bộ phiên của user |

## 6. State machine Appointment

```mermaid
stateDiagram-v2
    [*] --> PendingNumber: Đặt lịch thành công
    PendingNumber --> Waiting: Worker cấp QueueTicket
    PendingNumber --> Cancelled: Hủy trước Slot.StartAt
    Waiting --> Cancelled: Hủy trước Slot.StartAt
    Waiting --> Serving: Doctor gọi lượt kế tiếp đủ điều kiện
    Waiting --> NoShow: Doctor xác nhận vắng mặt đúng lượt
    Serving --> Completed: Doctor hoàn thành khám
    Cancelled --> [*]
    Completed --> [*]
    NoShow --> [*]
```

Check-in không xuất hiện trong state machine vì chỉ là metadata tiếp nhận. `NoShow` là trạng thái kết thúc trong phiên bản đầu, không có luồng gọi lại.

## 7. State machine QueueTicket

```mermaid
stateDiagram-v2
    [*] --> Waiting: Worker cấp số
    Waiting --> Serving: Doctor gọi lượt kế tiếp đủ điều kiện
    Waiting --> Cancelled: Appointment bị hủy
    Waiting --> NoShow: Doctor xác nhận vắng mặt
    Serving --> Completed: Hoàn thành
    Cancelled --> [*]
    NoShow --> [*]
    Completed --> [*]
```

## 8. Bảng chuyển trạng thái được phép

| Aggregate | Từ | Sang | Actor/nguồn |
|---|---|---|---|
| Appointment | — | PendingNumber | Patient/Receptionist qua API |
| Appointment | PendingNumber | Waiting | Queue Worker cấp số |
| Appointment | PendingNumber/Waiting | Cancelled | Patient/Receptionist trước Slot.StartAt |
| Appointment | Waiting | Serving | Doctor gọi lượt kế tiếp đủ điều kiện |
| Appointment | Waiting | NoShow | Doctor phụ trách xác nhận đúng lượt |
| Appointment | Serving | Completed | Doctor command |
| QueueTicket | — | Waiting | Queue Worker |
| QueueTicket | Waiting | Serving | Doctor gọi lượt kế tiếp đủ điều kiện |
| QueueTicket | Waiting | NoShow | Doctor phụ trách xác nhận đúng lượt |
| QueueTicket | Serving | Completed | Doctor |
| QueueTicket | Waiting | Cancelled | Hủy Appointment trước Slot.StartAt |

## 9. Tình huống cạnh tranh cần kiểm thử

1. Hai Patient giành chỗ cuối cùng: chỉ một request thành công.
2. Cùng Patient gửi lặp POST do retry: chỉ một Appointment.
3. Worker nhận cùng message nhiều lần: chỉ một QueueTicket.
4. Hai Worker cấp số cho cùng Doctor/ngày: số không trùng.
5. Hai thao tác gọi lượt cùng lúc: chỉ một ticket chuyển `Serving` và DailyQueue version tăng nhất quán.
6. Hủy đồng thời với cấp số: kết quả cuối không có ticket active cho Appointment đã hủy.
7. Hủy đồng thời hai lần: `BookedCount` chỉ giảm một.
8. SignalR event tới sai thứ tự/trùng: client giữ snapshot có version mới nhất.
9. RabbitMQ redeliver yêu cầu cấp số: Inbox/unique constraint giữ nguyên một QueueTicket và một QueueNumber.
10. Hủy ticket số `005`: counter tiếp tục cấp `006`, tuyệt đối không cấp lại `005`.
11. Gọi lượt khi slot tương lai đứng đầu danh sách: không chuyển sang Serving.
12. WaitingCount có khoảng trống số do hủy/NoShow: kết quả bằng số bản ghi Waiting, không bằng hiệu hai số.

## 10. Quyết định nghiệp vụ đã chốt

- QueueNumber riêng theo Doctor/ngày, bắt đầu 1, hiển thị `D3`, không tái sử dụng.
- QueueTicket được cấp ngay sau đặt lịch qua RabbitMQ/Worker; check-in độc lập với cấp số.
- Không có trạng thái `Called` trong v1; gọi lượt chuyển thẳng `Waiting → Serving`.
- Chỉ Doctor phụ trách gọi, hoàn thành và xác nhận `NoShow`; Receptionist chỉ hỗ trợ lịch/check-in/theo dõi.
- Chỉ hủy trước `Slot.StartAt` khi chưa phục vụ; v1 không gọi lại `NoShow`.
- Queue yêu cầu đăng nhập và không công khai dữ liệu Patient khác.
- Một cơ sở y tế, mỗi Doctor thuộc đúng một Department (chuyên khoa).

## 11. Thực thi cấp số trong Prompt 04.8

- Worker chỉ thực hiện `PendingNumber → Waiting` sau khi đọc lại Appointment và TimeSlot từ SQL. Ngày khám lấy từ slot theo `Asia/Ho_Chi_Minh`, không lấy ngày máy Worker hoặc tin mù quáng payload.
- DailyQueue `(DoctorId, ServiceDate)` có một counter; `IssueNextNumber()` tăng cùng Version. QueueTicket có unique key theo Appointment và Doctor/ngày/số, không tái sử dụng số đã hủy.
- Appointment đã Cancelled hoặc đã có ticket hợp lệ được ghi Inbox và ACK an toàn, không cấp thêm số. Trạng thái mâu thuẫn chuyển kiểm tra DLQ, không tự sửa dữ liệu.
- Inbox, QueueTicket, Appointment, DailyQueue, Audit và QueueChanged Outbox nằm trong cùng SQL transaction `Serializable`. ACK sau commit; redelivery có thể xảy ra và phải idempotent.
- Không phát SignalR, không gọi lượt, không check-in hoặc chỉnh `BookedCount` trong Worker. Chi tiết tại [queue-worker.md](queue-worker.md).
## Triển khai đặt lịch Patient trong 04.5

- `POST /appointments` chỉ nhận `timeSlotId` và header `Idempotency-Key` UUID; Patient được xác định từ JWT, tài khoản và hồ sơ đang hoạt động. Chưa lưu lý do khám vì entity hiện tại không có trường tương ứng.
- Slot phải đang mở, chưa bắt đầu, còn chỗ, nằm trong DoctorSchedule đúng thứ/ngày/giờ, Doctor/Department/Room/tài khoản Doctor còn hoạt động.
- Lịch chiếm thời gian là `PendingNumber`, `Waiting`, `Serving`. Kiểm tra chồng lấn trên khoảng nửa mở `[start,end)` cho mọi Doctor của cùng Patient; lịch liền kề hợp lệ. `Cancelled`, `Completed`, `NoShow` không giữ một khoảng đặt lịch đang hoạt động.
- `TimeSlot.BookedCount` là nguồn sức chứa đã đặt; tăng đúng một lần cùng Appointment. Transaction `Serializable` và `rowversion` bảo vệ các thao tác cạnh tranh. Mọi quyết định đặt lịch được kiểm tra lại trong transaction.
- Appointment mới là `PendingNumber`, không có QueueTicket/QueueNumber. Outbox `TicketIssuanceRequested` chưa publish được ghi trong cùng transaction với Appointment, IdempotencyRequest và AuditLog. Worker cấp số thuộc 04.8.
- Cùng user/key/payload trả lại cùng Appointment; cùng user/key/payload khác trả `409`. Bất kỳ yêu cầu bị lỗi không ghi bản idempotency success.
