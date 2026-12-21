# Trải nghiệm Patient — Prompt 04.12

Patient dùng một phiên đăng nhập MVC. Web giữ JWT ở phía server; các trang chỉ nhận dữ liệu từ Appointment/Queue Query API đã kiểm tra quyền. Không có dữ liệu lịch mẫu hoặc chỉ số tính từ một trang phân trang.

## Luồng sử dụng

1. Dashboard hiển thị số lịch sắp tới, đang chờ và đã hoàn thành từ `TotalCount` của API, cùng lịch sắp tới gần nhất. API không khả dụng thì báo lỗi; không thay số liệu bằng 0 giả.
2. Tìm bác sĩ theo tên, chuyên khoa, phòng, ngày và tình trạng còn lịch. Chọn bác sĩ để xem slot; bộ lọc được giữ khi đổi ngày, phân trang và quay lại. Vị trí phòng chỉ hiện nếu có dữ liệu trong Room.
3. Trang xác nhận hiển thị bệnh nhân, bác sĩ, chuyên khoa, phòng, ngày/giờ và số chỗ còn. Form có antiforgery và cùng `IdempotencyKey` khi thử lại yêu cầu chưa rõ kết quả. Nút khóa khi đang gửi; Backend vẫn kiểm tra lại sức chứa và xung đột.
4. Danh sách lịch có bộ lọc và thẻ gọn cho điện thoại. Chi tiết cho biết trạng thái, số, giờ/phòng, check-in và các chỉ số hàng đợi từ Queue Query. Hủy lịch chỉ hiện khi API cho phép; modal nêu đúng lịch và hậu quả.

## Cấp số và thời gian thực

Lịch `PendingNumber` hiển thị thẻ chờ cấp số theo trạng thái thật, không tạo số tại browser. Sau 12 giây có thể đổi lời hướng dẫn; bộ hẹn giờ này không đổi trạng thái nghiệp vụ. Nếu số đã được cấp trước lúc render, trang hiện số ngay.

Trang chi tiết luôn tải `queue-realtime.js` cho Patient và đăng ký theo AppointmentId ngay cả khi chưa có QueueTicket. `QueueChanged` là tín hiệu đọc lại snapshot, không phải nguồn dữ liệu số. Client bỏ response cũ theo version/phạm vi, đồng bộ lại sau reconnect, chỉ phát toast cấp số một lần khi thấy chuyển thật từ PendingNumber sang Waiting trong phiên theo dõi. Trạng thái kết nối phản ánh SignalR. Không polling hoặc phát command nghiệp vụ từ handler. Proxy `/realtime/hubs/queues` tiếp tục hỗ trợ WebSocket HTTP/1.1 GET và HTTP/2 CONNECT với xác thực, Origin và quyền tài nguyên.

`Waiting` chưa check-in hướng dẫn làm thủ tục tiếp nhận; đã check-in thì chờ gọi lượt. `Serving`, `Completed`, `Cancelled`, `NoShow` hiển thị nội dung riêng và không còn trình bày người chờ trước như lượt Waiting. PeopleAhead/WaitingCount lấy từ Queue Query, không tính bằng phép trừ số thứ tự.

## Nghiệm thu thủ công

Tại Tuan3, kiểm tra backlog/secret của từng dịch vụ trước khi bật consumer. Mở bốn PowerShell độc lập theo lệnh trong [realtime-notifications.md](realtime-notifications.md#cấu-hình-và-chạy-bốn-terminal). Không dùng automated write test trên database `MediQueue` hoặc vhost nghiệp vụ.

- Patient đăng nhập, tìm bác sĩ, chọn slot còn chỗ, đặt lịch. Quan sát nút đang gửi; nếu lịch PendingNumber, quan sát loading rồi số thật tự xuất hiện không cần F5.
- Dùng phiên Receptionist và Doctor riêng để check-in, gọi và hoàn thành lượt đủ điều kiện. Patient phải tự thấy trạng thái và chỉ số mới; không có dữ liệu bệnh nhân khác.
- Mất kết nối Notification Service trong môi trường demo: trang báo mất kết nối, giữ dữ liệu cuối; khởi động lại rồi kiểm tra snapshot mới và không có toast trùng.
- Hủy lịch đủ điều kiện; xác nhận modal và trạng thái Cancelled, không còn vùng chờ lượt. Thử lịch đã check-in/quá hạn để thấy từ chối đúng.
- Kiểm tra DevTools ở 390px, 768px và desktop: form, thẻ lịch, modal, nút, focus, reduced motion; xem Console/Network để xác nhận WebSocket handshake và không có lỗi JavaScript. HTTP status riêng lẻ chưa chứng minh đã subscribe và cập nhật DOM.

Build/TestServer có thể xác minh render, quyền và route; browser HTTPS, RabbitMQ→SignalR→DOM, SQL transaction/concurrency và bố cục bằng mắt chỉ được đánh dấu PASS sau khi chạy nghiệm thu tương ứng.
