# Tra cứu hàng đợi — Prompt 04.9

`GET /queues/{doctorId}?date=yyyy-MM-dd` yêu cầu JWT của một trong bốn Role. Bỏ `date` sẽ dùng ngày hiện tại tại Việt Nam. Patient có thể truyền `appointmentId` để chọn đúng một lịch của mình; không có tham số `patientId`. Doctor chỉ xem hàng đợi của chính mình. Receptionist và Admin xem các bác sĩ thuộc cơ sở hiện tại. `GET /queues/doctors` chỉ dành cho ba Role nhân viên và trả danh sách bác sĩ đang hoạt động để chọn trên MVC.

API chỉ đọc `Doctor`, `DailyQueue`, `QueueTicket`, `Appointment` và `TimeSlot`. Các lượt đọc nằm trong SQL transaction `Serializable` để snapshot không trộn dữ liệu giữa các trạng thái cập nhật đồng thời. Không tạo hàng đợi khi chưa có dữ liệu. `snapshotAtUtc` là thời điểm hoàn tất đọc, không phải timestamp chỉnh sửa bản ghi. Phòng khám được gắn từng ticket/lịch hẹn vì một bác sĩ có thể làm việc ở nhiều phòng trong ngày. Phản hồi Patient có `myVisits` của chính mình; `tickets` rỗng. Từ 04.10, Doctor/Receptionist nhận tên bệnh nhân trong danh sách ticket để điều phối; Admin không nhận tên hoặc liên hệ bệnh nhân.

Ví dụ rút gọn:

```json
{
  "doctorId": "41879991-b095-414a-a959-c42b7b388a34",
  "doctorName": "Bác sĩ An",
  "departmentName": "Nội khoa",
  "serviceDate": "2026-12-21",
  "lastIssuedNumber": 8,
  "currentServingNumber": 5,
  "waitingCount": 2,
  "servingCount": 1,
  "completedCount": 3,
  "cancelledCount": 1,
  "noShowCount": 1,
  "version": 12,
  "snapshotAtUtc": "2026-12-21T01:00:00Z",
  "myVisits": [{ "appointmentId": "9a6eceb1-5d6e-48df-82bc-221b7324c8ad", "timeSlotId": "c20cfa16-bf5f-4520-b54f-067695f3aa83", "status": "Waiting", "queueNumber": 8, "peopleAhead": 1, "roomName": "Phòng 101", "startAtUtc": "2026-12-21T01:00:00Z" }],
  "tickets": []
}
```

`peopleAhead` đếm ticket `Waiting` của cùng DailyQueue có khung giờ sớm hơn, hoặc cùng khung giờ và số nhỏ hơn. `Serving`, `Completed`, `Cancelled`, `NoShow` không được đếm. Khi lượt của bệnh nhân chưa có vé hoặc không còn `Waiting`, trường này là `null`. Số hiển thị ở MVC tối thiểu ba chữ số (`001`, `1000`); API trả số nguyên. Không có số `000` giả hay thời gian chờ dự đoán.

Web MVC dùng `IQueueApiClient` với JWT chỉ ở phía server. Trang chi tiết lịch khám của Patient lấy đúng `appointmentId` đã được API lịch hẹn xác thực; nút Làm mới thực hiện GET mới. Nhân viên vào `/queue-overview`, chọn bác sĩ và ngày; Doctor/Receptionist thấy tên phục vụ điều phối, Admin chỉ thấy thông tin hàng đợi. PendingNumber, lịch hủy, chưa có Serving, API lỗi và queue rỗng có trạng thái hiển thị riêng. API trả `400` cho ngày sai, `401` chưa đăng nhập/phiên không hợp lệ, `403` ngoài phạm vi, `404` bác sĩ/lượt khám không tìm thấy; lỗi SQL được exception middleware trả ProblemDetails.

Kiểm thử fake TestServer kiểm tra route, bốn Role, ngày sai, không nhận `patientId` tùy ý, response không lộ trường nhạy cảm, cùng trang MVC. Test quy tắc đếm chờ và định dạng số đã chạy. **Chưa xác minh** query với SQL Server thật hoặc tính nhất quán dưới concurrency thật vì không có database test cô lập được phép ghi. Worker/Dispatcher vẫn mặc định tắt; không có automated test nào consume vhost `mediqueue` hoặc ghi database `MediQueue`.

Nghiệm thu thủ công: đăng nhập bằng từng Role, mở ngày đã có lịch, đối chiếu số và trạng thái với QueueTicket/DailyQueue bằng truy vấn chỉ đọc; thử ngày không có queue, lịch PendingNumber, lịch Cancelled và tài khoản Doctor khác. Quan sát rằng làm mới trang không tạo ticket, outbox hoặc thay đổi trạng thái. Prompt 04.9 chưa có check-in, gọi lượt và NoShow; các command đó đã được bổ sung ở 04.10. SignalR và ước tính chờ chưa triển khai.

Prompt 04.10 đã bổ sung các command điều phối và metadata check-in cho response. `checkedInCount` đếm ticket Waiting đã đến; `canCallNext` chỉ true cho Doctor khi có ticket đã check-in, slot đã tới giờ và không có lượt Serving. Ticket của nhân viên có ID, giờ/địa điểm, check-in và cờ thao tác; Patient vẫn không nhận danh sách bệnh nhân khác. Xem [queue-operations.md](queue-operations.md). SignalR và ước tính thời gian chờ vẫn chưa triển khai.
