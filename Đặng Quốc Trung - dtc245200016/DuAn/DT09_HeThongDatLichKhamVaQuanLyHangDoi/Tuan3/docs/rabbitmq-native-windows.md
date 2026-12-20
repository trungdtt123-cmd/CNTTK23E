# RabbitMQ Native Windows cho MediQueue — Prompt 04.7.1

## Trạng thái thực tế ngày 20/12/2026

- Nhánh `duan-tuan3-dtc245200016`, HEAD `55f9bc3`; giữ nguyên các thay đổi 04.7 chưa commit.
- Windows 11 64 bit, PowerShell 5.1. Đã cài Erlang/OTP **28.5** tại `C:\Program Files\Erlang OTP` và RabbitMQ **4.4.2** từ gói ZIP chính thức. [Bảng tương thích](https://www.rabbitmq.com/docs/which-erlang) xác nhận nhánh 4.4 hỗ trợ OTP 28. RabbitMQ.Client của dự án giữ phiên bản 7.2.2.
- SHA-256 đã đối chiếu release chính thức: Erlang installer `46F56351E2E67865C6AAFF83BCD0A7D97D73BEA643A0531774DD9BA8FBEE7DC0`; RabbitMQ ZIP `DEE31C532F3A8CC83AFF202D2C07F0D0C076EA4122D3164BBC2BE17CFF5F331F`. Bộ cài nằm ngoài Git trong `%TEMP%\MediQueueNativeSetup`.
- Windows Service **`MediQueueRabbitMQ`** đang Running; node **`mediqueue@localhost`**. AMQP `127.0.0.1:5673`, Management `http://127.0.0.1:15673`, distribution `127.0.0.1:25673`, EPMD chỉ trên `127.0.0.1`/`::1:4369`. Các cổng Bài 6 `5672`/`15672` vẫn thuộc container Docker `edusubmit-rabbitmq` và không bị thao tác.
- Thư mục runtime `C:\ProgramData\MediQueue\RabbitMQ`: `config\rabbitmq.conf`, `logs`, `data`, `server`, `secrets`. Không đặt binary, cookie, log hoặc secret vào repository.
- Plugin `rabbitmq_management` đã bật. Vhost `mediqueue` dành cho ứng dụng, `mediqueue-test` dành riêng cho test. User `mediqueue_admin` có tag administrator; `mediqueue_app` chỉ có quyền configure/write/read với tên tài nguyên bắt đầu bằng `mediqueue.` trên vhost `mediqueue`; `mediqueue_test` có giới hạn tương tự chỉ trên `mediqueue-test`. Đã xác minh regex quyền qua Management API và chạy lại real tests. Mật khẩu ngẫu nhiên 64 ký tự, khác nhau, được lưu bằng Windows DPAPI CurrentUser ngoài Git. Mật khẩu app cũng đã lưu vào .NET User Secrets của Appointment API. Không dùng `guest` cho ứng dụng.
- Real RabbitMQ integration test: 3 PASS, 0 FAIL. Test dùng vhost `mediqueue-test`, message tổng hợp, kiểm tra topology, ba route, JSON/MessageId/persistence, publisher confirm, mandatory return, sai mật khẩu, sai vhost và cổng không hoạt động. Không có SQL write hay Dispatcher trên database thật.

## Kiểm tra và vận hành

Từ `Tuan3`:

```powershell
.\scripts\Test-RabbitMqNative.ps1
Get-Service MediQueueRabbitMQ
Get-NetTCPConnection -State Listen -LocalPort 5672,15672,5673,15673
docker ps --filter name=edusubmit-rabbitmq --format '{{.ID}}|{{.Names}}|{{.Status}}|{{.Ports}}'
```

Các lệnh trên chỉ đọc. Chỉ Windows Service `MediQueueRabbitMQ` được phép start/stop khi cần; không thao tác container Bài 6. Từ PowerShell Administrator: `Start-Service MediQueueRabbitMQ` hoặc `Stop-Service MediQueueRabbitMQ`. Nếu cần CLI RabbitMQ, dùng node cụ thể `mediqueue@localhost` và cookie của service qua thư mục CLI cô lập; xem [script kiểm tra node](../scripts/Inspect-MediQueueRabbitMqNode.ps1). Không sao chép cookie vào Git hoặc thay cookie của người dùng khác.

Để đăng nhập Management, người dùng có thể chạy **trên máy của mình** `.\scripts\Show-MediQueueRabbitMqAdminPassword.ps1` và dùng mật khẩu vừa hiện trong terminal cho `mediqueue_admin`. Không chụp màn hình hoặc đưa mật khẩu vào báo cáo. Script chỉ đọc tệp DPAPI; không thay đổi user. Nếu Windows user/profile đổi, DPAPI CurrentUser có thể không giải mã được: cần đặt lại credential qua quy trình quản trị, không xóa broker data.

Test opt-in đọc test credential DPAPI trong phiên PowerShell hiện tại, đặt tạm `MEDIQUEUE_RABBIT_TEST_APPROVED=1`, `MEDIQUEUE_RABBIT_TEST_USER=mediqueue_test`, `MEDIQUEUE_RABBIT_TEST_PASSWORD` rồi chạy `dotnet test ... --filter FullyQualifiedName~RabbitMqNativeTests`. Không in biến mật khẩu hoặc lưu nó trong source. Các test thường sẽ skip ba bài test này nếu không opt-in.

## Lỗi cài đặt đã xử lý

Gói `.exe` RabbitMQ có thể tự start trên cổng mặc định 5672 của Bài 6, nên đã dùng ZIP và cấu hình 5673/15673 trước khi đăng ký service. Khi EPMD chỉ nghe loopback nhưng node dùng `mediqueue@LAPTOP-AQFGUM9Q`, hostname phân giải ra IP LAN: log báo `no_epmd_port` và AMQP không mở. Đã đổi riêng tên node của service thành `mediqueue@localhost`, giữ lại node data cũ, không reset database; service nay hoàn tất boot. [Tài liệu networking](https://www.rabbitmq.com/docs/networking) giải thích node tra EPMD qua địa chỉ phân giải từ hostname; [Windows configuration](https://www.rabbitmq.com/docs/windows-configuration) yêu cầu đăng ký lại service khi đổi biến được lưu lúc cài.

PowerShell 5.1 cần UTF-8 BOM cho script có chuỗi tiếng Việt; script sửa node đã được lưu đúng encoding. Lần cấu hình user đầu dừng do .NET Framework chưa nạp assembly `System.Security` cho DPAPI; sau khi nạp assembly, vhost, user và quyền đã được tạo. Một bước xác minh script cũ dùng phép `-notmatch` trên mảng nên báo lỗi giả dù các user đã có; đã sửa kiểm tra từng user. Không chạy lại script setup khi user đã tồn tại để tránh tự thay credential.

## Giới hạn nghiệm thu

Dispatcher mặc định **tắt**. Chưa chạy SQL write test, chưa bật Dispatcher trên database `MediQueue`, chưa cấp QueueTicket hoặc triển khai Worker 04.8. Trước khi người dùng tự bật Dispatcher, kiểm tra Outbox pending: các message từ 04.5/04.6 có thể được gửi ngay. Xem [hướng dẫn outbox](rabbitmq-outbox.md). Không purge queue hoặc ACK message nghiệp vụ chỉ để xem nội dung.
