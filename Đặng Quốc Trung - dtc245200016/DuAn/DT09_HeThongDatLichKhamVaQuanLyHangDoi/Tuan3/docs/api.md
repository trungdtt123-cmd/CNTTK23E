# Thiết kế RESTful API dự kiến

## Dashboard vận hành (04.13.1–04.13.2)

- `GET /api/dashboard/operational-summary?date=yyyy-MM-dd` yêu cầu JWT, chỉ trả tổng hợp trong phạm vi Role/danh tính. Bỏ `date` dùng ngày Việt Nam hiện tại để tính sidebar badge; Dashboard truyền ngày được chọn. Các trường `*Today` trong contract cũ mang phạm vi `ServiceDate` của response khi có bộ lọc ngày. Patient/Doctor vẫn chỉ thấy phạm vi của mình. Không có PII trong response.
- `GET /api/dashboard/doctor-activity?date=yyyy-MM-dd&page=1` chỉ cho Admin/Receptionist; phân trang 12 bác sĩ có Appointment trong ngày, aggregate Appointment và QueueTicket theo bác sĩ. Không trả tên/số điện thoại Patient; Receptionist/Admin chỉ đọc, không tạo quyền command mới.
- `GET /appointments?timeline=checkin&from=yyyy-MM-dd&to=yyyy-MM-dd` chỉ cho Receptionist, Waiting có ticket Waiting và chưa check-in trong một ngày. `timeline=closed` chỉ cho Admin/Receptionist, gồm Cancelled và NoShow. Cả hai vẫn chịu phân trang tối đa 50 dòng API. Ngày nghiệp vụ quy đổi theo Việt Nam.

## Hai API discovery bắt buộc đã triển khai

`GET /doctors` và `GET /doctors/{id}/slots` cho phép anonymous và Patient; JWT là tùy chọn. Chúng tách khỏi `/api/doctors` quản trị. Danh sách hỗ trợ `keyword`, `departmentId`, `roomId`, `date`, `hasAvailability`, `page`, `pageSize`. Slot hỗ trợ `date` hoặc cặp `fromDate`/`toDate` tối đa 30 ngày, `roomId`, `includeUnavailable`, phân trang. Mặc định chỉ trả slot còn chỗ và chưa bắt đầu; ngày không có slot trả 200 với `items: []`. Bác sĩ không khả dụng trả 404; bộ lọc sai trả 400. DTO công khai không chứa email cá nhân, tài khoản Identity hoặc thông tin bệnh nhân. `POST /appointments`, lịch cá nhân và queue tiếp tục yêu cầu xác thực/quyền tương ứng.

Ví dụ **minh họa**, không phải dữ liệu thật:

```http
GET /doctors?keyword=An&date=2027-01-04&hasAvailability=true&page=1&pageSize=10
GET /doctors/55555555-5555-5555-5555-555555555555/slots?date=2027-01-04
```

```json
{
  "items": [
    {
      "doctorId": "55555555-5555-5555-5555-555555555555",
      "displayName": "Bác sĩ An",
      "departmentId": "22222222-2222-2222-2222-222222222222",
      "departmentName": "Nội khoa",
      "hasAvailability": true,
      "nextAvailableAtUtc": "2027-01-04T01:00:00+00:00",
      "nextRoomName": "Phòng 101"
    }
  ],
  "page": 1,
  "pageSize": 10,
  "totalCount": 1,
  "totalPages": 1,
  "departments": [{ "id": "22222222-2222-2222-2222-222222222222", "name": "Nội khoa" }],
  "rooms": [{ "id": "33333333-3333-3333-3333-333333333333", "name": "Phòng 101" }]
}
```

```json
{
  "doctorId": "55555555-5555-5555-5555-555555555555",
  "doctorName": "Bác sĩ An",
  "departmentName": "Nội khoa",
  "fromDate": "2027-01-04",
  "toDate": "2027-01-04",
  "items": [
    {
      "timeSlotId": "11111111-1111-1111-1111-111111111111",
      "doctorId": "55555555-5555-5555-5555-555555555555",
      "doctorName": "Bác sĩ An",
      "departmentName": "Nội khoa",
      "roomId": "33333333-3333-3333-3333-333333333333",
      "roomName": "Phòng 101",
      "appointmentDate": "2027-01-04",
      "startTime": "08:00:00",
      "endTime": "08:30:00",
      "capacity": 3,
      "bookedCount": 2,
      "remainingCapacity": 1,
      "isAvailable": true,
      "hasCapacityInvariantViolation": false
    }
  ],
  "page": 1,
  "pageSize": 20,
  "totalCount": 1,
  "totalPages": 1
}
```

## Bổ sung Prompt 03.7 — Doctor và Patient

API đã triển khai Admin-only list/detail/create/update cho Doctor, list/detail/update cho Patient và owner endpoints `GET /api/doctors/me`, `GET /api/patients/me`. Query có search/filter/sort/pagination; update dùng rowversion; tạo/sửa có audit; không có DELETE và không trả password/token/security stamp. Chi tiết endpoint và quyền tại [doctor-patient-management.md](doctor-patient-management.md).

## Bổ sung Prompt 03.6 — Department và Room

Hai controller `/api/departments` và `/api/rooms` yêu cầu JWT role `Admin`, `NoStore`, trả DTO chọn lọc và `ProblemDetails`. Mỗi tài nguyên có GET list/detail, POST create, PUT update, POST activate/deactivate; không có DELETE. List hỗ trợ `search`, `status`, `sortBy`, `sortDirection`, `page`, `pageSize` với whitelist và page size `10/20/50`. Chi tiết contract và quy tắc phụ thuộc xem [department-room-management.md](department-room-management.md).

## 1. Quy ước chung

- Base URL Development của Appointment API: `http://localhost:5101` hoặc `https://localhost:7101`.
- Sáu route nghiệp vụ trong baseline nội bộ được giữ ổn định, không thêm prefix version ở giai đoạn đầu. Nguồn chính thức chi tiết chưa được xác minh; xem `topic09-requirements-traceability.md`.
- Content type: `application/json; charset=utf-8`.
- Định danh trong ví dụ dùng UUID giả lập.
- Thời gian kỹ thuật dùng ISO 8601 UTC; ngày nghiệp vụ dùng `yyyy-MM-dd`.
- Endpoint API riêng tư nhận `Authorization: Bearer <JWT>` từ MVC/server caller.
- V1 chỉ có JWT Access Token thời hạn hữu hạn, không có Refresh Token. MVC giữ token trong token store phía server và browser chỉ nhận cookie phiên `HttpOnly`; không đưa token vào JavaScript, HTML, `localStorage` hoặc `sessionStorage`.
- Lỗi theo `application/problem+json` (`ProblemDetails`) và có `traceId`.
- Collection phân trang bằng `page`, `pageSize`; giới hạn `pageSize` ở server.
- Lệnh tạo có nguy cơ retry nhận header `Idempotency-Key` dạng UUID.

## 2. Authentication và authorization

### 2.1 Quy chuẩn tổ chức Controller

Cả Web và Backend chỉ tổ chức theo nghiệp vụ: `AccountController`, `PatientsController`, `DoctorsController`, `AppointmentsController`, `QueuesController`, `DepartmentsController`, `RoomsController`, `TimeSlotsController`, `UsersController` và `DashboardController`. `HomeController` của Web và `HealthController` của API là controller nền tảng.

Không tạo riêng `PatientController`, `DoctorController`, `ReceptionistController` hoặc `AdminController` để biểu diễn Role. Cùng một nghiệp vụ dùng chung controller/service; Role-based authorization và resource ownership quyết định Actor nào được thao tác. Frontend vẫn có các khu vực Auth/Patient/Doctor/Receptionist/Admin.

MVC Controller kế thừa `Controller`, nhận tương tác UI, dùng ViewModel và gọi backend qua HTTP API; không tham chiếu DbContext/Infrastructure. API Controller kế thừa `ControllerBase`, dùng `[ApiController]`, kiểm tra Role/quyền trên tài nguyên, gọi service/domain và trả DTO hoặc `ProblemDetails`. Không lặp nghiệp vụ đặt lịch giữa Patient/Receptionist, không truy cập SQL trực tiếp và không gọi controller khác. Route API được khai báo tường minh để bảo toàn sáu route trong baseline.

Hiện trạng Tuần 3: API và Web MVC có controller/client thật cho Account, Dashboard, Users, Departments, Rooms, Doctors, Patients và DoctorSchedules. Booking/queue/slot chưa được triển khai. Không có endpoint placeholder giả thành công.

### DoctorSchedule

JWT `Admin` được gọi `GET/POST /api/doctor-schedules`, `GET/PUT /api/doctor-schedules/{id}`, `POST /api/doctor-schedules/{id}/activate|deactivate`, `GET /api/doctor-schedules/options`. `Receptionist` chỉ được GET danh sách, chi tiết và options. `Doctor` chỉ được `GET /api/doctor-schedules/me`, ánh xạ hồ sơ từ UserId trong token. `Patient` bị từ chối. Danh sách hỗ trợ lọc chuyên khoa/bác sĩ/phòng/thứ/trạng thái, tìm tên bác sĩ hoặc mã phòng, sắp xếp và phân trang 10/20/50.

Lịch định kỳ dùng `DayOfWeek`, `StartTime`, `EndTime`; không có ngày cụ thể. API trả 201 khi tạo, 200 khi đọc/sửa, 204 khi đổi trạng thái, 400 cho dữ liệu sai, 401/403 theo xác thực/phân quyền, 404 khi không tồn tại, 409 khi chồng lấn hoặc có khung giờ liên kết. Không có DELETE. Web gửi command bằng POST có antiforgery và giữ JWT phía server.

### TimeSlot

`GET /api/time-slots` và `/{id}` dành cho Admin/Receptionist; `GET /me` dành riêng cho Doctor và lấy DoctorId từ JWT. Admin được `POST /preview`, `POST /generate`, `PUT /{id}/capacity`, `POST /{id}/open|close`. `GET /options` cung cấp bộ lọc và lịch làm việc đang hoạt động cho Admin/Receptionist. Patient/anonymous không được truy cập module quản trị. Không có DELETE. Guest và Patient dùng route discovery công khai `GET /doctors/{id}/slots` riêng.

Request generation gồm `doctorScheduleId`, `from`, `to`, `durationMinutes`, `capacity`. Preview trả số slot mới, đã tồn tại, xung đột, đã qua, phần phút lẻ và tổng sức chứa mới. Generation trả số đã tạo/bỏ qua, kiểm tra lại trong transaction. List lọc Doctor/Department/Room/ngày/trạng thái/số chỗ, phân trang 10/20/50. API trả 200/204 khi thành công, 400/401/403/404/409 tương ứng lỗi dữ liệu, xác thực, quyền, tài nguyên hoặc xung đột. MVC giữ JWT phía server và dùng POST antiforgery.

Web không proxy JWT ra browser. `AccountApiClient` và `DashboardApiClient` tạo request riêng, gắn Bearer theo session phía server, đặt timeout 15 giây, hỗ trợ cancellation và ánh xạ lỗi API thành kết quả có kiểu. Không có retry tự động.

### 2.2 Dashboard API đã triển khai

`GET /api/dashboard/me` yêu cầu Bearer JWT và không nhận UserId/Role từ client. API đọc `sub`/`role` đã xác minh, trả `DashboardResponse` đúng một payload Role, `Cache-Control: no-store`; 401 cho phiên không hợp lệ, 403 cho Role ngoài bốn Role, 404 khi tài khoản không còn tồn tại. Doctor/Patient chỉ nhận profile thuộc chính `sub`; response không chứa trường Identity nhạy cảm. Chi tiết tại [dashboard.md](dashboard.md).

| Method | Route dự kiến | Quyền | Mức | Mục đích |
|---|---|---|---|---|
| POST | `/api/account/register` | Anonymous, rate limit | Đã triển khai | Chỉ đăng ký Patient; server tự gán Role |
| POST | `/api/account/login` | Anonymous, rate limit | Đã triển khai | Form chung cho 4 Role, phát JWT và Role |
| POST | `/api/account/logout` | Authenticated | Đã triển khai | Đổi SecurityStamp, thu hồi tất cả Access Token hiện tại |
| GET | `/api/account/me` | Authenticated | Đã triển khai | Trả user, Role và hồ sơ tối thiểu |
| PUT | `/api/account/profile` | Authenticated | Đã triển khai | Cập nhật hồ sơ được phép theo Role |
| POST | `/api/account/change-password` | Authenticated | Đã triển khai | Đổi mật khẩu và làm token cũ mất hiệu lực |

Ví dụ login:

```http
POST /api/account/login
Content-Type: application/json

{
  "email": "patient.demo@example.test",
  "password": "<not-a-real-password>"
}
```

```json
{
  "accessToken": "<jwt>",
  "tokenType": "Bearer",
  "expiresAtUtc": "2026-11-19T09:00:00Z",
  "userId": "d59a0d4c-fcbe-4dc6-9aee-b55c86be3ffd",
  "fullName": "Bệnh nhân minh họa",
  "email": "patient.demo@example.test",
  "role": "Patient"
}
```

Không nhận `role` từ request đăng ký. Doctor và Receptionist chỉ do Admin cấp.

Khi Access Token hết hạn, v1 yêu cầu đăng nhập lại; cookie không được gia hạn vượt quá hạn token. API/SignalR không ghi token vào log. Thiết kế SignalR ở giai đoạn sau phải xác thực và kiểm tra group mà không làm lộ JWT cho JavaScript.

## 3. API nghiệp vụ trong baseline nội bộ

| Method | Route | Quyền dự kiến | Requirement |
|---|---|---|---|
| GET | `/doctors` | Anonymous/Authenticated | FR-DOC-01 |
| GET | `/doctors/{id}/slots` | Anonymous/Authenticated | FR-SLOT-01 |
| POST | `/appointments` | Patient, Receptionist | FR-APT-01, FR-QUE-01 |
| DELETE | `/appointments/{id}` | Owner Patient, Receptionist | FR-APT-02 |
| GET | `/appointments/{id}` | Owner/scoped staff | FR-APT-03 |
| GET | `/queues/{doctorId}` | Theo policy queue | FR-QUE-08 |

## 4. Doctor và slot

### `GET /doctors`

Contract và ví dụ hiện hành được ghi ở đầu tài liệu. Route này yêu cầu Patient và trả `DoctorDiscoveryPage`.

### `GET /doctors/{id}/slots`

Hỗ trợ một `date` hoặc cặp `fromDate`/`toDate` tối đa 30 ngày. Response `200`, lỗi `400`/`404`; số chỗ còn lại chỉ là snapshot, thao tác đặt lịch sau này phải kiểm tra lại.

## 5. Appointment

### `POST /appointments`

Headers:

```http
Authorization: Bearer <token>
Idempotency-Key: 86a1eb80-9d18-432d-b11c-b99bd99f2cf8
```

Patient request (04.5):

```json
{
  "timeSlotId": "1e9b31c5-6975-4298-ac44-f1e30ff03d40"
}
```

04.5 chỉ cho Role `Patient` đặt lịch cho chính mình. API lấy `PatientId` từ tài khoản đã xác thực; không nhận `patientId`, `reason`, `capacity`, `status` hoặc số thứ tự từ client. Entity hiện tại chưa có trường lý do khám. Receptionist đặt hộ thuộc giai đoạn sau.

Response `201 Created`, header `Location: /appointments/{id}`:

```json
{
  "appointmentId": "eb84dc9d-38c4-40aa-92d3-2587f1b05c86",
  "doctorId": "41879991-b095-414a-a959-c42b7b388a34",
  "doctorName": "Bác sĩ minh họa",
  "departmentName": "Nội khoa",
  "roomName": "Phòng A",
  "timeSlotId": "1e9b31c5-6975-4298-ac44-f1e30ff03d40",
  "appointmentDate": "2026-11-20",
  "startTime": "08:00:00",
  "endTime": "08:30:00",
  "status": "PendingNumber",
  "queueNumber": null
}
```

| Mã | Khi nào |
|---|---|
| `201` | Appointment và outbox đã commit |
| `400` | Payload hoặc `Idempotency-Key` không hợp lệ; key phải là UUID dạng chuẩn, khác rỗng |
| `401/403` | Chưa đăng nhập/sai Role hoặc scope |
| `404` | TimeSlot không tồn tại |
| `409` | Hết chỗ, trùng giờ, key khác payload hoặc concurrency conflict |

Lỗi đặt lịch dùng `ProblemDetails.type` ổn định dạng `urn:mediqueue:problem:<code>`; ví dụ `slot-unavailable`, `appointment-overlap`, `idempotency-conflict`, `booking-concurrency-conflict`.

Lần gửi lại cùng user/key/payload trả cùng lịch hẹn với `201`, không giữ chỗ hay tạo outbox lần nữa; cùng key nhưng payload khác trả `409`. Transaction `Serializable` bao trùm kiểm tra Patient/slot/chồng giờ, tăng `BookedCount`, tạo Appointment `PendingNumber`, Outbox `TicketIssuanceRequested`, IdempotencyRequest và AuditLog. `rowversion` của TimeSlot giúp phát hiện thay đổi đồng thời. Khi lỗi, transaction rollback; không retry mù với key mới.

Outbox chỉ ghi message chưa publish, payload gồm `MessageId`, `AppointmentId`, `DoctorId`, `ServiceDate`, `OccurredAtUtc`, `CorrelationId`, `Version`. Dispatcher RabbitMQ đã có từ 04.7 và Queue Worker cấp số từ 04.8; cả hai mặc định tắt cho tới khi người dùng chủ động nghiệm thu dữ liệu thật. Việc trả `201` không có nghĩa QueueTicket đã được cấp. Tải lại `GET /appointments/{id}` để xem trạng thái `Waiting` và QueueNumber thật sau khi Worker hoàn tất. Check-in không tham gia luồng cấp số.

### `GET /appointments/preview/{slotId}`

API phụ trợ màn xác nhận: Patient-only, trả tên Patient, liên hệ, bác sĩ, chuyên khoa, phòng, ngày/giờ và số chỗ còn lại tại thời điểm đọc. Kết quả là snapshot; POST luôn kiểm tra lại trong transaction. Trả `401/403/404/409` theo tình huống.

### `GET /appointments/{id}`

```json
{
  "appointmentId": "eb84dc9d-38c4-40aa-92d3-2587f1b05c86",
  "doctorId": "41879991-b095-414a-a959-c42b7b388a34",
  "doctorName": "Bác sĩ minh họa",
  "departmentName": "Nội khoa",
  "roomName": "Phòng A",
  "timeSlotId": "1e9b31c5-6975-4298-ac44-f1e30ff03d40",
  "appointmentDate": "2026-11-20",
  "startTime": "08:00:00",
  "endTime": "08:30:00",
  "status": "PendingNumber",
  "queueNumber": null
}
```

Response `200`, `401/403`, `404`. Từ 04.6, Patient xem lịch của mình; Doctor xem lịch của mình; Receptionist/Admin xem lịch trong một cơ sở. Ngoài scope trả `404`. DTO còn có `patientName` cho nhân viên, `roomLocation`, `createdAtUtc`, `cancelledAtUtc`, `canCancel`; không trả entity hoặc thông tin Identity. `canCancel` do server tính lại ở thời điểm đọc, thao tác DELETE vẫn kiểm tra lại trong transaction.

### `DELETE /appointments/{id}`

Không có body. Patient hủy lịch của mình; Receptionist hỗ trợ hủy lịch trong một cơ sở theo quy tắc nghiệp vụ đã duyệt. Doctor/Admin chỉ đọc trong 04.6.

- `204`: hủy thành công hoặc đã hủy trước đó (idempotent).
- `401/403`: thiếu xác thực hoặc vai trò không có quyền.
- `404`: không tồn tại/không thuộc scope theo policy.
- `409`: đã tới `Slot.StartAt`, đã check-in, trạng thái không còn là `PendingNumber/Waiting` hoặc xung đột cập nhật.

Hủy dùng transaction `Serializable`: `Appointment → Cancelled`, `TimeSlot.BookedCount` giảm một, QueueTicket Waiting chuyển Cancelled nếu tồn tại, tăng `DailyQueue.Version`, ghi QueueTransition, AuditLog và Outbox. Slot đóng không tự mở lại; Capacity không đổi. Không giảm DailyQueue counter hoặc tái sử dụng QueueNumber. Outbox `TicketIssuanceRequested` cũ không bị xóa; Worker 04.8 đọc lại Appointment và ghi Inbox `Cancelled` rồi ACK mà không cấp số.

### `GET /appointments`

Danh sách `200` có `items`, `totalCount`, `page`, `pageSize`. Bộ lọc: `from`, `to`, `status`, `doctorId`, `departmentId`, `roomId`, `search`, `timeline=upcoming|history`, `page`, `pageSize` (tối đa 50). `upcoming` lấy lịch active chưa đến giờ; `history` lấy lịch đã qua hoặc đã kết thúc/hủy/vắng mặt. Áp scope theo vai trò trước khi lọc/đếm/phân trang; Patient chỉ thấy của mình, Doctor chỉ thấy lịch của mình, Receptionist/Admin xem trong một cơ sở. Khoảng ngày nếu có hai đầu không vượt 366 ngày. Sắp xếp theo giờ khám giảm dần và ID để ổn định. Không có PatientId trong filter.

### API mở rộng về Appointment

| Method | Route | Quyền | Mục đích |
|---|---|---|---|
| GET | `/appointments?from=&to=&status=&page=` | Authenticated, scoped | Danh sách/lịch sử |
| GET | `/patients?search=` | Receptionist, Admin | Tìm Patient để hỗ trợ; dữ liệu tối thiểu |
| POST | `/appointments/{id}/check-in` | Receptionist | Ghi nhận tiếp nhận; không đổi trạng thái/cấp số |

## 6. Queue query và command

### `GET /queues/{doctorId}`

Đã triển khai ở Prompt 04.9. Query: `date=2026-12-21`; mặc định ngày nghiệp vụ hiện tại tại Việt Nam. Patient có thể thêm `appointmentId` để chọn đúng lượt của mình. Nhân viên dùng `GET /queues/doctors` để lấy danh sách bác sĩ được xem.

Payload rút gọn dành cho Patient đã đăng nhập không chứa danh tính Patient khác:

```json
{
  "doctorId": "41879991-b095-414a-a959-c42b7b388a34",
  "serviceDate": "2026-12-21",
  "doctorName": "Bác sĩ An",
  "departmentName": "Nội khoa",
  "lastIssuedNumber": 8,
  "currentServingNumber": 5,
  "waitingCount": 2,
  "servingCount": 1,
  "completedCount": 3,
  "cancelledCount": 1,
  "noShowCount": 1,
  "myVisits": [{
    "appointmentId": "9a6eceb1-5d6e-48df-82bc-221b7324c8ad",
    "timeSlotId": "c20cfa16-bf5f-4520-b54f-067695f3aa83",
    "queueNumber": 8,
    "status": "Waiting",
    "peopleAhead": 1,
    "roomName": "Phòng 101",
    "startAtUtc": "2026-12-21T01:00:00Z"
  }],
  "tickets": [],
  "version": 12,
  "snapshotAtUtc": "2026-12-21T01:00:00Z"
}
```

Endpoint luôn yêu cầu đăng nhập. `waitingCount` là số ticket `Waiting`; `peopleAhead` là số bản ghi Waiting đứng trước theo `Slot.StartAt, QueueNumber`, không phải phép trừ QueueNumber. Doctor chỉ xem queue của mình; Receptionist/Admin xem trong cơ sở hiện tại. Patient không nhận danh sách `tickets`; Doctor/Receptionist nhận tên bệnh nhân để điều phối, còn Admin nhận số/trạng thái/slot/phòng nhưng không nhận tên. API trả số nguyên; MVC định dạng `D3`. Response: `200`, `400`, `401/403`, `404`. Xem [queue-query.md](queue-query.md) để biết trường hợp queue rỗng và giới hạn kiểm thử.

### Queue command đã triển khai

| Method | Route | Role | State effect |
|---|---|---|---|
| POST | `/queues/{doctorId}/call-next` | Doctor owner | Lượt đủ điều kiện `Waiting → Serving` |
| POST | `/queue-tickets/{ticketId}/complete` | Doctor owner | `Serving → Completed` |
| POST | `/queue-tickets/{ticketId}/no-show` | Doctor owner | Lượt Waiting kế tiếp đủ điều kiện → `NoShow` |
| POST | `/appointments/{id}/check-in` | Receptionist | Ghi metadata tiếp nhận, trạng thái vẫn `Waiting` |

`call-next` chỉ xét ticket `Waiting` đã check-in, có slot đã đến giờ Việt Nam và sắp theo `Slot.StartAt`, rồi `QueueNumber`; v1 không có trạng thái `Called`. Call-next yêu cầu `Idempotency-Key`; các command theo ticket ID lặp lại an toàn khi đã ở trạng thái đích. State/concurrency conflict trả `409`. DoctorId trong token/resource mapping phải trùng route; không tin DoctorId do UI gửi. Receptionist không được gọi/complete/no-show.

Prompt 04.10 đã triển khai bốn POST trong bảng. `call-next` **bắt buộc** có `Idempotency-Key` UUID, chỉ chọn ticket đã check-in, đúng Doctor và slot đã tới giờ; `200` với `outcome=NoEligible` khi chưa có bệnh nhân đủ điều kiện. Complete/NoShow dùng ticket ID, Doctor owner; gửi lại ticket đã ở trạng thái đích không ghi thêm. Check-in lặp giữ nguyên thời điểm đầu. Cả bốn command dùng transaction và QueueChanged Outbox; xem [queue-operations.md](queue-operations.md).

Prompt 04.11 giữ nguyên các REST API này. SignalR Hub `/hubs/queues` ở Notification Service có `SubscribeQueue(doctorId, date)`, `UnsubscribeQueue`, `SubscribeAppointment(appointmentId)`, `UnsubscribeAppointment`; mọi subscription xác minh phiên/quyền qua Appointment API. Browser chỉ kết nối Web MVC cùng origin `/realtime/hubs/queues` bằng cookie, không nhận JWT. Event `QueueChanged` chứa ID/ngày/version/thời điểm; `AppointmentCancelled` chứa AppointmentId/thời điểm. Client phải đọc lại REST snapshot, không coi tín hiệu là dữ liệu chính thức. Xem [realtime-notifications.md](realtime-notifications.md).

Ví dụ `POST /queues/{doctorId}/call-next` response:

```json
{
  "outcome": "Serving",
  "queueTicketId": "70be2230-4edc-40db-bbe6-48588070dc7d",
  "appointmentId": "9a6eceb1-5d6e-48df-82bc-221b7324c8ad",
  "queueNumber": 5,
  "queueVersion": 13,
  "changedAtUtc": "2026-11-20T01:31:00Z",
  "replayed": false
}
```

## 7. Admin API mở rộng

Các endpoint sau thuộc phạm vi sản phẩm nhưng không phải API tối thiểu; chi tiết DTO sẽ được chốt ở giai đoạn triển khai.

| Resource | Route dự kiến | Hành động |
|---|---|---|
| Users | `/api/users` | GET list/detail, POST staff, PUT staff info, POST activate/deactivate/unlock; đã triển khai Admin-only |
| Doctors | `/admin/doctors` | GET, POST, PUT/PATCH, deactivate |
| Departments | `/admin/departments` | CRUD có kiểm soát |
| Rooms | `/admin/rooms` | CRUD có kiểm soát |
| Schedules | `/api/doctor-schedules` | GET/POST/PUT và activate/deactivate; chống chồng lịch; không DELETE |
| Slots | `/admin/appointment-slots` | Generate/list/lock theo schedule |
| Reports | `/admin/reports/appointments` | GET aggregate có bộ lọc |

Admin endpoints đều yêu cầu policy `AdminOnly` và audit.

## 8. ProblemDetails

```json
{
  "type": "https://mediqueue.local/problems/slot-capacity-exhausted",
  "title": "Khung giờ đã hết chỗ",
  "status": 409,
  "detail": "Vui lòng chọn một khung giờ khác.",
  "instance": "/appointments",
  "code": "SLOT_CAPACITY_EXHAUSTED",
  "traceId": "00-example"
}
```

Mã lỗi dự kiến:

- `VALIDATION_FAILED`
- `APPOINTMENT_TIME_OVERLAP`
- `SLOT_CAPACITY_EXHAUSTED`
- `APPOINTMENT_STATE_CONFLICT`
- `QUEUE_STATE_CONFLICT`
- `IDEMPOTENCY_KEY_REUSED`
- `RESOURCE_NOT_FOUND`

Không trả stack trace, SQL exception, token hoặc thông tin nhạy cảm.

## 9. SignalR contract

- Hub endpoint dự kiến: `/hubs/queues` trên Notification Service; không chấp nhận Anonymous.
- Server event: `QueueChanged`.
- Client không gửi DoctorId để tự join tùy ý; server suy ra/kiểm tra scope.

```json
{
  "eventId": "e02bdf54-186e-4a99-87a2-e74213871896",
  "doctorId": "41879991-b095-414a-a959-c42b7b388a34",
  "serviceDate": "2026-11-20",
  "changeType": "TicketServing",
  "currentServingNumber": 3,
  "queueVersion": 13,
  "occurredAtUtc": "2026-11-20T01:31:00Z"
}
```

Event cá nhân có thể thêm `myTicket`, nhưng chỉ phát group `user:{userId}`. Client:

1. Đăng nhập, tải snapshot trước khi subscribe.
2. Chỉ áp dụng event có version mới hơn.
3. Automatic reconnect.
4. Tải lại snapshot sau reconnect hoặc khi phát hiện khoảng trống version.
5. Khi Access Token hết hạn, dừng reconnect và yêu cầu đăng nhập lại; v1 không Refresh Token.

## 10. OpenAPI và kiểm thử hợp đồng

Ở giai đoạn code:

- Sinh OpenAPI từ API và giữ ví dụ/response code đồng bộ tài liệu.
- Tạo `.http` REST Client cho happy path, authorization failure, conflict, idempotency.
- Integration test tối thiểu cho sáu endpoint trong baseline.
- Test resource-based authorization để Patient/Doctor không vượt scope.

## 11. Tham số kỹ thuật sẽ chốt khi triển khai

- Thời lượng JWT Access Token và giới hạn khoảng ngày tra cứu slot.
- `reason` khi hủy có bắt buộc hay chỉ phục vụ audit.
- CORS và chính sách HTTPS/WSS giữa các tiến trình Windows; port phát triển đã chốt: API `5101/7101`, Web `5102/7102`, Notification `5103/7103`.
- Route versioning (`/api/v1`) chỉ bổ sung nếu vẫn duy trì sáu route baseline hoặc khi đặc tả chính thức yêu cầu khác.

