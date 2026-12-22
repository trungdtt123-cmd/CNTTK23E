# Không gian Doctor, Receptionist và Admin — Prompt 04.13

## Prompt 04.13.2: Dashboard theo ngày

Receptionist/Admin chọn một **ngày khám Việt Nam** trên Dashboard; mặc định là hôm nay. Web truyền cùng ngày tới `operational-summary`, `doctor-activity`, danh sách cần tiếp nhận và danh sách lịch trong ngày. Sidebar badge tiếp tục dùng ngày hiện tại và không đổi theo bộ lọc Dashboard. GET chỉ đọc, nhiều truy vấn có thể nhìn thấy dữ liệu ở các thời điểm hơi khác nhau; màn hình không được coi là snapshot SQL nguyên tử.

Receptionist ưu tiên bốn KPI: tổng Appointment mọi trạng thái, Waiting có ticket Waiting chưa check-in (cần tiếp nhận), Waiting đã check-in (tập con Waiting), Completed. Dòng nhỏ cho PendingNumber, Waiting, Serving, Cancelled, NoShow. Danh sách cần tiếp nhận lấy `timeline=checkin` có scope Role và ngày chọn, 10 dòng đầu; ngày khác hôm nay chỉ có link xem chi tiết, backend vẫn chặn check-in sai ngày. Tìm nhanh chuyển tới trang lịch hẹn với mã lịch hoặc tên Patient; QueueNumber không được tìm như mã toàn hệ thống. Danh sách lịch ngày có bộ lọc `all/checkin/Waiting/Serving/Completed/closed`, 8 dòng/trang; `closed` là Cancelled hoặc NoShow. Link chi tiết sử dụng AppointmentId thật. Thao tác check-in tái sử dụng trang chi tiết và command POST có antiforgery, không tạo command từ Dashboard.

Tổng hợp bác sĩ phân trang 12 người có Appointment trong ngày: Receptionist thấy QueueTicket Waiting/đã check-in/Completed, số Serving và phòng của **lượt đang phục vụ** nếu có. Không coi phòng đó là phòng cố định của Doctor. Admin thấy tổng Appointment, Waiting, Serving, Completed và NoShow theo bác sĩ, không có tên/số điện thoại Patient. Biểu đồ trạng thái Admin dùng sáu trạng thái Appointment loại trừ nhau, tỷ lệ từ tổng cùng ngày; tổng bằng 0 hiển thị empty state, tổng lệch hiển thị cảnh báo. Không có biểu đồ 7 ngày vì read model này chưa được xác minh trên SQL test cô lập. Tài nguyên toàn hệ thống lấy từ Dashboard API cũ, gắn nhãn riêng và liên kết tới route quản lý hiện có.

Khi Notification Service gửi invalidation đã kiểm tra quyền, Web gộp event trong 300ms, tải lại snapshot Dashboard theo URL/ngày đang xem, kiểm tra Role/ngày trước khi thay nội dung. Lỗi giữ dữ liệu cũ và hiển thị trạng thái. Khi quay lại tab hoặc reconnect cũng tải lại; không polling. Browser và SQL query runtime cần nghiệm thu riêng.

## Bổ sung Prompt 04.13.1: công việc trong ngày

Receptionist Dashboard hiển thị tổng/Waiting/Serving/Completed và NeedsCheckIn/CheckedInWaiting/Cancelled/NoShow theo **ngày Việt Nam hiện tại**, cùng danh sách cần tiếp nhận phân trang. NeedsCheckIn chỉ gồm Waiting đã có QueueTicket Waiting, chưa check-in, đúng ngày; danh sách xếp theo giờ slot rồi AppointmentId. Nút dẫn tới chi tiết để tiếp nhận sau khi backend kiểm tra điều kiện, không tự check-in. Badge Lịch hẹn dùng NeedsCheckIn; badge hàng đợi là ticket Waiting đã check-in trong ngày. Lịch quá giờ chưa check-in vẫn nằm trong danh sách tác nghiệp nếu backend còn cho tiếp nhận.

Admin Dashboard tách số liệu Appointment **hôm nay** (bao gồm PendingNumber, Waiting, Serving, Completed, Cancelled, NoShow) khỏi tài nguyên **toàn hệ thống** (tài khoản, bác sĩ, bệnh nhân, chuyên khoa, phòng). Badge Lịch hẹn là PendingNumber + Waiting + Serving hôm nay; badge hàng đợi là QueueTicket Waiting + Serving hôm nay. Không có tên bệnh nhân trong summary/badge Admin. Doctor badge Lịch hẹn chỉ tính ba trạng thái đang hoạt động thuộc bác sĩ/ngày; badge hàng đợi chỉ tính ticket Waiting đã check-in và slot đã đến giờ. Badge không thay quyền `call-next` của backend.

Ba vai trò nhân viên dùng chung MVC layout, phiên Cookie và JWT phía server. Trang chỉ dùng dữ liệu từ API đã xác thực; không lấy QueueNumber làm phép tính số người đang chờ.

## Doctor

Dashboard lấy snapshot `GET /queues/{doctorId}` và `AppointmentPage.TotalCount` theo ngày Việt Nam và DoctorId của hồ sơ đã xác thực. Tổng lịch gồm cả lịch chưa cấp số; các chỉ số queue `WaitingCount`, `CheckedInCount`, `ServingCount`, `CompletedCount`, `NoShowCount` có phạm vi **bác sĩ của mình, trong ngày**. Đã tiếp nhận và đang chờ là tập con của đang chờ, không cộng hai chỉ số. Lượt Serving hiện tên/phòng/giờ hẹn trong phạm vi Doctor. Nếu API không khả dụng, trang báo lỗi thay vì hiển thị số 0 giả.

Trang hàng đợi hiển thị lượt đang khám, danh sách chờ và lượt đã kết thúc. Chỉ nút được backend đánh dấu đủ điều kiện mới thao tác được. `call-next` chỉ gọi lượt đã check-in, đúng ngày, slot đã đến giờ và khi chưa có Serving; backend quyết định lượt theo giờ slot rồi QueueNumber. Nếu phản hồi không rõ kết quả, trang giữ cùng Idempotency-Key trong form thử lại và yêu cầu kiểm tra snapshot; không tự gọi tiếp. `complete` và `no-show` có modal xác nhận, POST antiforgery và backend kiểm tra quyền/trạng thái. NoShow không phải hủy lịch, không hoàn trả capacity hoặc tái sử dụng số.

## Receptionist

Dashboard hiển thị tổng lịch hẹn, Waiting, Serving và Completed trong ngày bằng `AppointmentPage.TotalCount` từ các query chỉ trả một phần tử; Waiting gồm cả bệnh nhân chưa đến, không được coi là số đã tiếp nhận. Trang có đường dẫn tới danh sách lịch và hàng đợi. Danh sách lọc theo khoảng ngày, trạng thái, từ khóa và bác sĩ thực từ `GET /queues/doctors`; phân trang giữ bộ lọc. Trang chi tiết lịch chỉ hiển thị nút tiếp nhận khi Queue Query trả `CanCheckIn`. Check-in lặp được backend xử lý idempotent; PendingNumber không được check-in hoặc cấp số tại browser. Lễ tân có thể hủy lịch theo quy tắc hiện tại, không gọi/hoàn thành/NoShow.

API đặt lịch hiện chỉ cho Patient; vì vậy 04.13 không dựng nút đặt lịch hộ không hoạt động. Nếu cần Receptionist đặt lịch hộ, phải thiết kế và kiểm thử contract/backend riêng ở giai đoạn sau.

## Admin

Dashboard giữ thống kê danh mục toàn thời gian và tách riêng tổng lịch hẹn, Waiting, Serving, Completed theo ngày Việt Nam từ API. Không gọi số liệu toàn thời gian là “hôm nay”. Trang hàng đợi chỉ xem thống kê và ticket không có tên bệnh nhân; không render nút chuyên môn. Các màn hình quản trị tài nguyên hiện có tiếp tục dùng filter, phân trang, validation và quy tắc vô hiệu hóa.

## Realtime và vận hành

Trang hàng đợi nhân viên giữ `data-realtime-kind="queue"` theo DoctorId/ngày đã chọn. SignalR chỉ báo thay đổi, client đọc lại snapshot có phân quyền, so QueueVersion, bỏ response cũ, đồng bộ sau reconnect và giữ dữ liệu gần nhất khi mất kết nối. Không subscribe toàn hệ thống hoặc phát PII trong event. Proxy `/realtime/hubs/queues` vẫn dùng `Map` để hỗ trợ WebSocket GET và HTTP/2 CONNECT; HTTPS, Origin, phiên và quyền group không đổi.

Kiểm thử tự động dùng TestServer/fake API cho render, Role, antiforgery, ngày mặc định và retry key; không chứng minh SQL transaction hay WebSocket/browser thực. Trước nghiệm thu bốn process, kiểm tra backlog RabbitMQ và cờ Dispatcher/Worker/Consumer; không bật consumer nghiệp vụ bằng automated test. Sau đó kiểm tra bằng browser riêng cho từng Role: Doctor gọi/complete/NoShow đúng điều kiện, Receptionist check-in/hủy, Admin chỉ xem; quan sát cập nhật không cần F5, reconnect, màn hình 390/768px và desktop. Xem [realtime-notifications.md](realtime-notifications.md#cấu-hình-và-chạy-bốn-terminal) để chạy bốn Terminal. Browser/SQL/broker end-to-end vẫn **NOT VERIFIED** nếu chưa thực hiện trên môi trường demo được phép.
