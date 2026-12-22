# MediQueue

MediQueue là hệ thống đặt lịch khám và quản lý hàng đợi cho một cơ sở y tế có nhiều chuyên khoa, bác sĩ và phòng khám.

- Sinh viên: Đặng Quốc Trung — `dtc245200016`
- Mã đề tài: 09 — Hệ thống đặt lịch khám và quản lý hàng đợi
- Phạm vi thư mục: Tuần 3 trong lộ trình 9 tuần
- Bốn vai trò: `Patient`, `Doctor`, `Receptionist`, `Admin`

## Nền tảng kế thừa từ Tuần 2

Tuần 3 kế thừa `361` tệp tracked từ commit `3669b69` của nhánh `origin/duan-tuan2-dtc245200016`. Module 04.2 quản lý lịch làm việc bác sĩ; 04.3 sinh khung giờ theo ngày; 04.4 tra cứu bác sĩ/slot; 04.5 đặt lịch cho Patient và ghi yêu cầu cấp số vào outbox.

- Đăng ký tài khoản Patient; đăng nhập chung cho bốn vai trò; đăng xuất, đổi mật khẩu và cập nhật hồ sơ.
- ASP.NET Core Identity, JWT Access Token cho API và Cookie Authentication cho MVC.
- Dashboard và điều hướng theo vai trò.
- Quản lý tài khoản Doctor/Receptionist dành cho Admin.
- Quản lý chuyên khoa, phòng khám, hồ sơ bác sĩ và hồ sơ bệnh nhân.
- Tìm kiếm, lọc, sắp xếp, phân trang, validation, audit và kiểm soát cập nhật đồng thời ở các module đã triển khai.
- Giao diện MVC responsive, có trạng thái loading/empty/error và hỗ trợ reduced motion.

Lịch làm việc định kỳ có trong 04.2; 04.3 bổ sung sinh khung giờ; 04.4 có tra cứu bác sĩ và slot còn chỗ. 04.5 bổ sung Patient đặt lịch qua `POST /appointments`; 04.6 bổ sung danh sách, chi tiết và hủy lịch có phân quyền qua `GET /appointments`, `GET /appointments/{id}`, `DELETE /appointments/{id}` cùng giao diện MVC. Appointment mới ở `PendingNumber`; outbox yêu cầu cấp số được ghi cùng transaction. Hủy hợp lệ chỉ trước giờ slot và trước check-in, hoàn trả một chỗ đúng một lần. 04.7 có RabbitMQ publisher và outbox dispatcher; 04.7.1 đã xác minh broker native riêng trên 5673/15673. Prompt 04.8 bổ sung Queue Worker cấp số và transactional inbox. Dispatcher và Worker đều mặc định tắt; không tự xử lý message nghiệp vụ còn chờ. Xem [hướng dẫn outbox](docs/rabbitmq-outbox.md), [Queue Worker](docs/queue-worker.md) và [kế hoạch Tuần 3](docs/week03-plan.md). SQL Server concurrency test trên database cô lập chưa được phép/chưa chạy.

Prompt 04.9 bổ sung API `GET /queues/{doctorId}` đọc hàng đợi theo ngày Việt Nam và giao diện theo dõi cho Patient/nhân viên. Patient chỉ nhận các lượt của chính mình; số người đứng trước được đếm từ ticket `Waiting` thực tế. Xem [hướng dẫn Queue Query](docs/queue-query.md). Chưa nghiệm thu query với SQL Server thật; các GET không cấp số hoặc phát message.

Prompt 04.10 bổ sung check-in cho Receptionist và các command gọi lượt, hoàn thành, NoShow cho Doctor. Người dùng đã chốt chỉ gọi bệnh nhân đã check-in. Xem [quy trình điều phối](docs/queue-operations.md). SQL transaction/concurrency thật chưa được nghiệm thu; Worker và Dispatcher vẫn mặc định tắt.

Prompt 04.11 bổ sung Notification Service consume hai event RabbitMQ và SignalR Hub, WebSocket proxy cùng origin với JWT giữ phía server, cùng client tự đồng bộ snapshot sau tín hiệu/reconnect. Consumer mặc định tắt. Xem [thông báo thời gian thực](docs/realtime-notifications.md); broker/HTTPS/browser end-to-end chưa nghiệm thu.

Prompt 04.12 hoàn thiện luồng Patient: tổng quan lấy số liệu thật từ Appointment Query, chọn bác sĩ/slot có vị trí phòng, xác nhận đặt lịch chống gửi lặp, danh sách lịch thân thiện trên điện thoại và chi tiết hàng đợi. Trang `PendingNumber` hiển thị trạng thái chờ theo dữ liệu thật; SignalR tải snapshot mới để tự hiện số, lượt khám và tình trạng tiếp nhận. Xem [hướng dẫn trải nghiệm Patient](docs/patient-experience.md). Nghiệm thu browser và SQL end-to-end cần thực hiện trên môi trường demo được phép.

Prompt 04.13 hoàn thiện dashboard và trang hàng đợi của Doctor, Receptionist và Admin bằng dữ liệu theo đúng ngày/phạm vi, cải thiện tra cứu lịch và giao diện điện thoại. Các command chuyên môn giữ nguyên quyền và điều kiện Backend. Xem [không gian nhân viên](docs/staff-workspace.md); browser và SQL/broker end-to-end vẫn cần nghiệm thu riêng.

## Công nghệ và kiến trúc

| Thành phần | Công nghệ |
|---|---|
| Frontend | ASP.NET Core MVC, Razor Views, HTML/CSS/JavaScript, Bootstrap 5 |
| Backend | ASP.NET Core Web API dùng Controller |
| Dữ liệu | EF Core 10, SQL Server Express, ASP.NET Core Identity |
| Bảo mật | JWT ngắn hạn cho API; Cookie HttpOnly/Secure và token store phía server cho MVC |
| Kiểm thử | xUnit, TestServer/WebApplicationFactory, SQL Server read-only opt-in |
| Runtime | .NET 10 trên Windows; không sử dụng Docker |

Solution có chín project:

```text
Tuan3/
├── src/
│   ├── MediQueue.Appointment.Api/
│   ├── MediQueue.Web/
│   ├── MediQueue.Queue.Worker/
│   ├── MediQueue.Notification.Service/
│   ├── MediQueue.Domain/
│   ├── MediQueue.Infrastructure/
│   └── MediQueue.Contracts/
├── tests/
│   ├── MediQueue.UnitTests/
│   └── MediQueue.IntegrationTests/
├── docs/
└── MediQueue.slnx
```

`MediQueue.Web` gọi backend bằng typed `HttpClient`; Web không tham chiếu `Infrastructure` hoặc `DbContext`. `Infrastructure` triển khai persistence/Identity cho API và các dịch vụ nền. Chi tiết xem [docs/architecture.md](docs/architecture.md).

## Yêu cầu môi trường

- .NET SDK theo `global.json` (`10.0.102` hoặc patch tương thích).
- SQL Server `LAPTOP-AQFGUM9Q\SQLEXPRESS` và database hiện có `MediQueue` khi chạy chức năng dùng dữ liệu.
- HTTPS development certificate hợp lệ khi chạy luồng đăng nhập MVC.
- Không cần Docker.

## Cấu hình Development

Không lưu secret hoặc connection string nhạy cảm trong source control. Dùng User Secrets hoặc biến môi trường cho API:

```powershell
dotnet user-secrets set "ConnectionStrings:MediQueue" "<connection-string>" --project .\src\MediQueue.Appointment.Api
dotnet user-secrets set "Jwt:SigningKey" "<random-key-at-least-256-bits>" --project .\src\MediQueue.Appointment.Api
```

Web mặc định gọi API tại `https://localhost:7101/`; cấu hình nằm trong `src/MediQueue.Web/appsettings*.json`. Hướng dẫn đầy đủ và cách bootstrap Admin an toàn xem [docs/setup.md](docs/setup.md) và [docs/authentication.md](docs/authentication.md).

Ứng dụng không tự động chạy Migration khi khởi động. Không xóa hoặc tạo lại database `MediQueue`.

## Chạy ứng dụng

```powershell
dotnet restore .\MediQueue.slnx
dotnet build .\MediQueue.slnx --no-restore
dotnet run --project .\src\MediQueue.Appointment.Api --launch-profile https --no-build
dotnet run --project .\src\MediQueue.Web --launch-profile https --no-build
```

Build toàn Solution trước khi khởi chạy các dịch vụ. Nếu gặp `MSB3021`/`MSB3027`, kiểm tra tiến trình MediQueue đang dùng `bin/Debug`; dừng đúng dịch vụ tương ứng bằng `Ctrl+C` trong terminal của nó rồi build lại. Chỉ chạy một Appointment API trên cổng 7101. `--no-build` dùng binary đã build và tránh build lại khi khởi động terminal.

Các địa chỉ mặc định:

| Dịch vụ | HTTPS | Health |
|---|---|---|
| Appointment API | `https://localhost:7101` | `http://localhost:5101/health` |
| MVC Web | `https://localhost:7102` | `http://localhost:5102/health` |
| Notification Service | `https://localhost:7103` | `http://localhost:5103/health` |

Queue Worker đã có consumer RabbitMQ cấp số và mặc định tắt. Notification Service đã có consumer QueueChanged/AppointmentCancelled và SignalR Hub, cũng mặc định tắt. API có outbox dispatcher 04.7 nhưng chưa bật trên database thật trong automated test.

Prompt 04.7.1 đã cài RabbitMQ Native Windows riêng cho MediQueue: service `MediQueueRabbitMQ`, node `mediqueue@localhost`, AMQP `127.0.0.1:5673`, Management `http://127.0.0.1:15673`. Erlang/OTP 28.5 và RabbitMQ 4.4.2 đã xác minh. Vhost, user và ba real broker integration test đã kiểm tra; Dispatcher vẫn tắt để không phát Outbox còn pending trên database thật. Xem [hướng dẫn native broker](docs/rabbitmq-native-windows.md) và [nghiệm thu outbox](docs/rabbitmq-outbox.md).

## Kiểm thử

```powershell
dotnet test .\MediQueue.slnx --no-build
dotnet format .\MediQueue.slnx --verify-no-changes --no-restore
```

Bốn test SQL Server read-only chỉ chạy khi có biến `ConnectionStrings__MediQueue`; nếu không có, chúng được skip có chủ đích. Không dùng database phát triển chính thức cho test ghi dữ liệu.

Baseline kiểm tra Prompt 04.1 ngày 19/12/2026: restore thành công; build thành công với `0` error và `5` cảnh báo `NU1900` do nguồn NuGet advisory không truy cập được; `156` test passed, `0` failed, `4` SQL read-only opt-in skipped; format verification đạt. SQL Express đang chạy nhưng kết nối mã hóa từ môi trường hiện tại không thành công, vì vậy schema/Migration History thực tế là **NOT VERIFIED** và không hạ chuẩn TLS để vượt lỗi. HTTPS smoke test cũng **NOT VERIFIED** do chưa có development certificate hợp lệ.

## Tài liệu chính

Prompt 04.13.2 bổ sung Dashboard Receptionist/Admin theo ngày khám, danh sách cần tiếp nhận, lịch hẹn có bộ lọc, tổng hợp bác sĩ và biểu đồ trạng thái Admin. API chỉ đọc, không có Migration. Xem [không gian nhân viên](docs/staff-workspace.md), [API](docs/api.md) và [tiến độ](docs/progress.md).

Prompt 04.13.1 bổ sung Dashboard nhiều lịch cho Patient, danh sách tiếp nhận Receptionist, chỉ số Admin tách theo ngày và badge vận hành có scope theo Role. Badge chỉ là read model; hết hạn nhắc lịch không tự thay đổi trạng thái nghiệp vụ. Xem [trải nghiệm Patient](docs/patient-experience.md), [không gian nhân viên](docs/staff-workspace.md), [quy tắc nghiệp vụ](docs/business-rules.md) và [realtime](docs/realtime-notifications.md).

- [Đối chiếu Đề tài 09](docs/topic09-requirements-traceability.md)
- [Kế hoạch Tuần 3](docs/week03-plan.md)
- [Báo cáo nghiệm thu Tuần 2](docs/week02-acceptance-report.md)
- [Yêu cầu hệ thống](docs/requirements.md)
- [Kiến trúc](docs/architecture.md)
- [Database](docs/database.md) và [kết quả xác minh schema](docs/database-validation.md)
- [API](docs/api.md), [xác thực](docs/authentication.md) và [Actor](docs/actors.md)
- [Design system](docs/ui-design-system.md)
- [Roadmap 9 tuần](docs/roadmap.md) và [tiến độ](docs/progress.md)

## Quy định nộp

Dự án được phát triển trong chín thư mục `Tuan1`–`Tuan9`. Mỗi tuần có một Pull Request và có thể có nhiều commit. Pull Request Tuần 3 dự kiến: `DuAn-Tuan3 - dtc245200016 - Đặng Quốc Trung`.
## Website công khai và tiếp tục đặt lịch (Prompt 04.13.4)

Khách truy cập `/` và `/find-doctors` không cần đăng nhập. Trang chủ lấy chuyên khoa, phòng khám và bác sĩ đang hoạt động từ API discovery; `/find-doctors/{id}/slots` cho xem khung giờ còn mở. Nút đặt lịch dẫn tới GET xác nhận được bảo vệ bởi Role `Patient`. Sau đăng nhập hoặc đăng ký Patient, chỉ ReturnUrl nội bộ đúng mẫu xác nhận slot được giữ lại; hệ thống tải lại preview và chỉ đặt lịch khi bệnh nhân chủ động gửi form. Nhân viên về workspace của mình. Đăng xuất trở về trang chủ; không có Guest Role, Migration hoặc thay đổi thuật toán cấp số. Xem [API](docs/api.md), [quy tắc nghiệp vụ](docs/business-rules.md) và [tiến độ](docs/progress.md).
