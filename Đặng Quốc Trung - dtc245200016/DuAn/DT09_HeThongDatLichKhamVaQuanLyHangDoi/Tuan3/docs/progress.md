# Nhật ký tiến độ MediQueue

### 2026-12-22 — Khắc phục MSB3021 khi build và chạy Terminal 1

- Nguyên nhân: Appointment API PID `313268` do lượt hỗ trợ trước khởi chạy từ `bin/Debug/net10.0` vẫn giữ `.exe` và DLL, khiến `dotnet run` tự build lại báo `MSB3021`/`MSB3027`. Đã xác minh command line và đường dẫn tiến trình; không dừng Web/Worker/Notification của người dùng.
- Dừng đúng API cũ, build mặc định `MediQueue.Appointment.Api.csproj --no-restore` PASS 0 error/2 NU1900. Chạy đúng lệnh Terminal 1 `dotnet run --project .\src\MediQueue.Appointment.Api --launch-profile https --no-build`: host lắng nghe 7101/5101, `https://localhost:7101/health` trả 200, outbox dispatcher vẫn tắt. Sau smoke test đã gửi Ctrl+C để nhường terminal/cổng cho người dùng.
- README và `docs/queue-worker.md` dùng `dotnet run --no-build` sau bước build; trước lần build tiếp theo cần dừng dịch vụ tương ứng bằng `Ctrl+C`. Không thay đổi source nghiệp vụ, database, Migration hoặc RabbitMQ.

### 2026-12-22 — Prompt 04.13.4: public website và booking continuation

- Baseline `69dfa2a1`, nhánh `duan-tuan3-dtc245200016`; giữ toàn bộ working tree 04.13–04.13.3. Nguyên nhân Guest bị chuyển Login: MVC FindDoctors và hai GET API discovery đều giới hạn Patient; Home cũ chủ yếu CTA đăng nhập.
- Đã mở đúng hai GET discovery anonymous, dùng DTO/EF service hiện có; MVC tra cứu không gửi JWT cho Guest. Trang chủ lấy chuyên khoa/phòng/bác sĩ thật từ API, có empty/error state; public layout có điều hướng và card responsive. Slot dẫn tới GET xác nhận Patient, giữ slot/doctor/date qua ReturnUrl đã lọc; Login/Register không mở redirect ngoài, staff về Dashboard, logout về Home. Preview tải lại từ backend và slot không còn khả dụng có đường chọn lại. Không thêm Guest Role, Migration, database write hay luồng booking mới.
- Test tập trung API/MVC và ReturnUrl đã PASS; SQL discovery cùng Dashboard opt-in trên `MediQueue` chỉ đọc PASS 2/2. Restore PASS với NU1900 từ nguồn advisory; build mặc định FAIL do process đang chạy khóa DLL/exe (`MSB3021/MSB3027`), build `bin/Check` PASS 0 error/8 NU1900. Toàn suite: Unit 72 PASS, Integration 250 PASS/24 SKIP, 0 FAIL. Format verify PASS; tệp `TicketIssuanceProcessor.cs` đang có thay đổi khác trong workspace chỉ được thêm CRLF cuối tệp để đạt format, không thay nội dung nghiệp vụ.
- Smoke runtime từ binary mới qua HTTPS cổng riêng: API `/health`, `/doctors` 200; Web `/health`, `/`, `/find-doctors` 200 khi anonymous. Hai process tạm đã dừng; process chính của người dùng không bị dừng. Đã dọn chín thư mục output `bin/Check` (800 file build/test), giữ source/test. Strict UTF-8: 436 file hợp lệ; 33 Markdown không có link nội bộ hỏng. Browser đăng nhập thật, visual/responsive QA và RabbitMQ→SignalR/booking ghi thật: NOT VERIFIED vì không dùng tài khoản hoặc ghi dữ liệu trên database chính. Cần khởi động lại API/Web chính từ bản mới để thấy thay đổi ở cổng 7101/7102. Không stage/commit/push.

### 2026-12-22 — Prompt 04.13.3: sửa lỗi truy vấn Dashboard trên SQL Server

- Nhánh `duan-tuan3-dtc245200016`, HEAD `69dfa2a1`; giữ nguyên thay đổi chưa commit của 04.13–04.13.2. Bốn tiến trình API/Web/Worker/Notification hiện có không bị dừng. DLL Debug API/Web được build lúc 13:57–13:58, sau thay đổi source 04.13.2 nhưng trước bản sửa này.
- Đối chiếu MVC cho thấy View lỗi chung chỉ xuất hiện khi yêu cầu đầu tiên `GET api/dashboard/me` thất bại hoặc DTO/Role không hợp lệ; các API phụ có xử lý lỗi từng phần. Test chỉ đọc trên SQL Server `MediQueue` đã tái hiện `InvalidOperationException`: biểu thức `Count(e => new ActiveItem(e.IsActive).IsActive)` không dịch được sang SQL. Stack trace chỉ tới `DashboardService.CountAsync` dòng 185 và `BuildAdminAsync` dòng 43. Cả Admin/Receptionist dùng helper đếm này; test cũ dùng fake service/client nên không đi qua SQL Server provider.
- Sửa `DashboardService` chọn trực tiếp cột `IsActive` kiểu `bool`, group/count trên SQL Server; không kéo bảng về memory và không đổi KPI. Thêm regression test SQL chỉ đọc cho Admin/Receptionist, thực thi `GetForUserAsync`, `OperationalSummaryService.GetAsync`, `DoctorsAsync` và `GET /api/dashboard/me` qua TestServer với service/SQL thật. Test trước sửa FAIL đúng exception; sau sửa PASS trên database thật, không ghi dữ liệu. MVC che thông điệp 5xx tiếng Anh/chi tiết server và có test render tiếng Việt.
- Restore PASS (cảnh báo NU1900 do NuGet advisory không truy cập được). Build mặc định FAIL do các process hiện có giữ DLL/exe; build output riêng `bin/Verify` PASS, 0 error/6 NU1900. Unit 72 PASS/0 FAIL/0 SKIP; Integration 241 PASS/0 FAIL/23 SKIP khi SQL opt-in không bật; test SQL Dashboard chạy riêng với kết nối hiện có PASS 1/1. Format verify và `git diff --check` PASS.
- TestServer `GET /api/dashboard/me` với dữ liệu thật trả 200 cho Admin và Receptionist sau sửa; browser với phiên đăng nhập thật vẫn **NOT VERIFIED**. Đã build API vào output Debug mặc định (PASS) và khởi chạy API mới từ binary đó; `https://localhost:7101/health` và Web `https://localhost:7102/health` đều 200, API anonymous `/api/dashboard/me` trả 401, Web anonymous `/dashboard` redirect 302. API được chạy ở Development với outbox dispatcher mặc định tắt; không bật consumer/backlog. Web/Worker/Notification vẫn là các process cũ và không bị dừng. Đã xóa 17 thư mục output chẩn đoán `bin/Diag` và `bin/Verify` (1.500 file sinh bởi build/test), giữ source và test hồi quy. Cần kiểm tra Dashboard bằng phiên Admin/Receptionist trên browser; để nhận bản sửa thông báo tiếng Việt của Web, khởi động lại Web từ source mới khi thuận tiện. Không stage/commit/push.

### 2026-12-22 — Prompt 04.13.2: checkpoint Receptionist/Admin Dashboard

- Nhánh `duan-tuan3-dtc245200016`, HEAD `69dfa2a1`; giữ nguyên toàn bộ thay đổi chưa commit 04.13/04.13.1, chỉ sửa Tuan3. Đã xác nhận route và Role của hai Dashboard đúng; thiếu bộ lọc ngày xuyên suốt, tổng hợp hàng đợi theo bác sĩ và biểu đồ trạng thái Admin.
- Đã mở rộng `operational-summary` nhận ngày tùy chọn cho Dashboard; sidebar vẫn gọi mặc định hôm nay. Read model `doctor-activity` phân trang 12 bác sĩ/ngày, chỉ trả tổng hợp không chứa bệnh nhân. Timeline `checkin` dùng ngày chọn và `closed` gồm Cancelled/NoShow. Receptionist có bốn KPI chính, khu vực cần tiếp nhận, hàng đợi theo bác sĩ và danh sách lịch lọc theo trạng thái. Admin có biểu đồ trạng thái Appointment, bảng theo bác sĩ, tài nguyên toàn hệ thống có liên kết quản lý. Các Dashboard dùng cùng cơ chế badge của 04.13.1.
- Realtime staff nhận invalidation có phân quyền, gộp event gần nhau và tải lại snapshot Dashboard theo đúng URL/ngày đang xem; lỗi giữ dữ liệu cũ. Build output riêng `bin/Verify` PASS, 0 lỗi/6 cảnh báo NU1900. Test dashboard tập trung đang được chạy; một assertion ban đầu kiểm tra tên bệnh nhân trên toàn trang Admin và bắt nhầm tên tài khoản ở header, đã giới hạn kiểm tra vào bảng tổng hợp bác sĩ. Tiếp: chạy lại test, full suite, format, tài liệu và Git review. Không chạy SQL write, Migration hoặc consumer mới; không stage/commit/push.
- Quality gate cuối 04.13.2: restore PASS; build output riêng `bin/Verify` PASS 0 error/6 `NU1900` (NuGet advisory endpoint không truy cập được); Unit 72 PASS/0 FAIL/0 SKIP; Integration 240 PASS/0 FAIL/22 SKIP; dashboard test tập trung 36 PASS. Format verify PASS sau khi sửa whitespace tại read model; `git diff --check` PASS (chỉ cảnh báo Git LF→CRLF ở một số tệp). Kiểm tra 446 tệp UTF-8 không lỗi, 33 Markdown không có link nội bộ hỏng. Build mặc định không thử lại vì bốn process MediQueue đang chạy giữ output; không tự dừng process người dùng. Browser/HTTPS live, responsive 360–1920px, SQL projection trên database thật hoặc SQL test cô lập, check-in liên phiên và RabbitMQ→SignalR→DOM thực tế: NOT VERIFIED. Không có staged file, commit, push, PR, Migration hoặc database write do lượt này tạo.

### 2026-12-22 — Prompt 04.13.1: checkpoint dashboard và badge

- Giữ nguyên working tree 04.13 chưa commit, nhánh `duan-tuan3-dtc245200016`, HEAD `69dfa2a1`; chỉ chỉnh Tuan3. Điều tra xác nhận Patient Dashboard gọi `PageSize: 1`, dùng `FirstOrDefault()` và ViewModel đơn lẻ. Receptionist/Admin có route và View đúng Role nhưng chỉ có số liệu cơ bản, thiếu danh sách cần tiếp nhận và các trạng thái trong ngày.
- Đã thêm timeline `attention` (Patient) và `checkin` (Receptionist) có scope/ phân trang tại API. Patient Dashboard render danh sách tối đa 10 lịch/trang, có vùng cuộn, trang tiếp theo và liên kết Xem tất cả. Receptionist xem danh sách cần tiếp nhận; Admin tách số liệu hôm nay và tài nguyên toàn hệ thống.
- API `api/dashboard/operational-summary` chỉ trả count theo Role, server time và mốc đánh giá lại. Sidebar gọi một summary, giữ count cũ nếu lỗi, đánh giá lại tại mốc hết hạn hoặc đầu ngày, khi focus/visibility và khi SignalR invalidation có phạm vi. Notification Hub cho phép tối đa 10 lịch Patient trên một kết nối, có xác thực từng lịch; staff operations chỉ cho Admin/Receptionist và chỉ phát tín hiệu không chứa dữ liệu bệnh nhân.
- Đã chạy build sang `bin/Verify` PASS (0 error, 6 `NU1900`); build mặc định FAIL do các process MediQueue hiện hữu khóa DLL, không tự dừng dịch vụ. Test dashboard tập trung 33 PASS. Còn phải chạy full suite, format, kiểm tra tài liệu và browser QA. Không ghi database, không bật consumer, không stage/commit/push.
- Quality gate cuối: restore PASS với 6 cảnh báo `NU1900` do NuGet advisory bị chặn; build output riêng `bin/Verify` PASS, 0 error/6 warning; Unit 72 PASS/0 FAIL/0 SKIP; Integration 235 PASS/0 FAIL/22 SKIP; format verify PASS sau khi chuẩn hóa CRLF hai tệp C# mới; `git diff --check` PASS (Git cảnh báo chuyển LF→CRLF ở vài tệp); 444 tệp văn bản kiểm tra UTF-8 không lỗi và 33 Markdown không có liên kết nội bộ hỏng. Build mặc định không PASS do bốn process MediQueue đang chạy khóa DLL (`Appointment.Api`, `Web`, `Queue.Worker`, `Notification.Service`); các process này đã tồn tại, lượt này không khởi động/dừng chúng.
- Kiểm thử Web TestServer cho hai lịch Patient và trang 2 (12 lịch), link chi tiết riêng, summary badge có xác thực, 2 subscription Patient trên một WebSocket, chặn Patient vào staff group và staff event không chứa dữ liệu bệnh nhân: PASS. Chưa có browser automation/tài khoản thử nghiệm cô lập để nghiệm thu giao diện 360–1920px, HTTPS/browser WS thật, hết hạn với fake clock trên SQL test, hoặc đối chiếu event RabbitMQ→DOM/SQL thật: **NOT VERIFIED**. Không coi test render thay thế browser QA. Không sửa database/Migration, RabbitMQ topology hoặc thuật toán cấp số.

### 2026-12-22 — Prompt 04.13: checkpoint khởi động

- Nhánh `duan-tuan3-dtc245200016`, HEAD `69dfa2a1` đã commit 04.12; Tuan3 không có tracked/staged diff, chỉ có untracked cũ ngoài Tuan3. Không có process MediQueue đang chạy. Baseline test: Unit 72 PASS, Integration 225 PASS/22 SKIP.
- Đã đọc Prompt 04.13, AGENTS, README, quy tắc nghiệp vụ, kiến trúc, queue/realtime/worker, kế hoạch, traceability và đối chiếu View/Controller/Test. Vấn đề thực tế: dashboard Doctor chỉ có hồ sơ, Receptionist chỉ có tổng danh mục; queue view bị giới hạn chiều rộng 760px, ô ngày trống dù API mặc định ngày Việt Nam, lộ QueueVersion kỹ thuật; thao tác nhân viên và bảng chờ chưa phân khu rõ. Bắt đầu nhóm shared/Doctor, sau đó Receptionist/Admin, realtime và test. Không đổi schema, RabbitMQ hoặc command nghiệp vụ.
- Checkpoint shared/Doctor/Receptionist/Admin: Dashboard Doctor đọc snapshot queue đúng Doctor/ngày Việt Nam; Receptionist/Admin đọc `AppointmentPage.TotalCount` cho tổng lịch hôm nay cùng Waiting/Serving/Completed, không đếm trang phân trang hoặc tạo KPI giả. Quick action dẫn tới route thật. Queue view hiển thị ngày mặc định trong ô lọc, rộng theo workspace, phân nhóm Waiting/Serving/kết thúc, ẩn QueueVersion khỏi nội dung; Doctor có thẻ lượt đang khám và trạng thái rỗng. Danh sách lịch nhân viên có lọc Doctor từ API và giữ filter qua phân trang. `call-next` khi API không xác minh được kết quả giữ cùng Idempotency-Key qua redirect `retryKey` (không phải JWT/secret); test tập trung đã PASS. Tệp chính: DashboardController/ViewModels/Views, QueuesController/View/ViewModel, AppointmentsController/View/ViewModel, CSS, fake và Web flow tests. Chưa đổi API/DTO nghiệp vụ hoặc database. Tiếp: kiểm tra bảo mật/luồng realtime, tài liệu, quality gate.
- Quality gate 04.13: restore PASS; build PASS, 0 error và 6 cảnh báo `NU1900` vì không truy cập NuGet advisory endpoint; Unit 72 PASS/0 FAIL/0 SKIP; Integration 230 PASS/0 FAIL/22 SKIP; format PASS; `git diff --check` PASS. Strict UTF-8: 483 tệp, 0 lỗi; 31 Markdown, 0 liên kết nội bộ hỏng. Một test mới ban đầu nhầm tên tài khoản Admin giả với tên bệnh nhân, đã đổi assertion sang kiểm tra cột và thẻ bệnh nhân không render cho Admin; suite chạy lại PASS. Test retry key phát hiện TempData không được mang qua TestServer redirect trong kịch bản này; chuyển sang `retryKey` GUID không chứa secret trên URL và test lại PASS. Razor biên dịch qua build; MVC TestServer kiểm tra Role/render/antiforgery. SQL Server Express và Windows Service RabbitMQ đang Running nhưng không có process MediQueue đang chạy; browser HTTPS, WebSocket handshake thực, RabbitMQ→DOM, SQL transaction/concurrency, notification DLQ/binding và visual/responsive thủ công: NOT VERIFIED. Không bật consumer, không ghi database, không stage/commit/push.

### 2026-12-21 — Prompt 04.12: checkpoint khởi động

- Nhánh `duan-tuan3-dtc245200016`, HEAD `ed674392` (04.11 đã commit); Tuan3 sạch, chỉ có untracked cũ ngoài Tuan3 và không có staged file. Không có process MediQueue đang chạy. Người dùng đã xác nhận số tự xuất hiện qua SignalR sau khoảng hai giây; các trạng thái realtime khác cần nghiệm thu.
- Đã đọc quy tắc Actor, nghiệp vụ, API/queue và giao diện Patient hiện tại. Dashboard Patient hiện chỉ có hồ sơ/tài khoản, chưa có lịch gần nhất; discovery/slots/confirm/list/details đã có route và dữ liệu API thật. Bắt đầu nhóm 1: dùng dữ liệu Appointment Query cho dashboard, hoàn thiện discovery và slot UI; nhóm 2: xác nhận/danh sách/hủy; nhóm 3: PendingNumber, trạng thái và realtime. Giữ nguyên proxy `Map` hỗ trợ CONNECT, không thay schema hoặc broker.
- Chưa sửa mã nguồn ở checkpoint này. Kiểm thử/browsing thực tế sẽ ghi theo PASS/FAIL/SKIP/NOT VERIFIED sau từng nhóm.
- Checkpoint nhóm 1: Dashboard Patient đọc Appointment Query theo scope JWT của chính Patient, lấy `TotalCount` từ API cho lịch sắp tới/Waiting/Completed và lịch gần nhất; Backend sắp `upcoming` tăng theo giờ slot để phần tử đầu thực sự gần nhất. Không đếm từ trang phân trang. Discovery/Slots giữ bộ lọc khi quay lại và phân biệt slot đầy với slot không thể đặt. Chưa đụng schema/realtime. Chuyển nhóm 2: xác nhận đặt lịch, danh sách và hủy.
- Checkpoint nhóm 2: xác nhận đặt lịch chống submit lặp trên cùng form, báo trạng thái đang gửi và giữ IdempotencyKey/antiforgery; danh sách Patient có card mobile, giữ bộ lọc khi chuyển nhóm; modal hủy hiển thị đúng bác sĩ/ngày/giờ/số và hậu quả. Không đổi command Backend. Chuyển nhóm 3: thẻ PendingNumber, queue stats, realtime DOM/toast; kiểm thử hồi quy trước khi kết luận.
- Checkpoint nhóm 3: trang chi tiết có loading thật cho PendingNumber, chỉ số hàng đợi lấy từ Queue Query, nhãn kết nối, nội dung riêng cho Waiting/check-in/Serving/Completed/Cancelled/NoShow. Client SignalR chỉ đổi lời trợ giúp sau 12 giây, cập nhật DOM từ snapshot thật và chỉ toast một lần khi nhận số trong phiên. Contract slot/preview thêm vị trí phòng tùy chọn, giữ tương thích ngược; filter tìm bác sĩ được giữ khi đổi ngày/phân trang slot. Đã cập nhật README, kế hoạch, roadmap, traceability và tài liệu Patient/realtime. Chuyển quality gate: restore/build/test/format/diff, kiểm tra tài liệu; browser/SQL end-to-end chưa xác minh.
- Quality gate 04.12: restore PASS; build PASS (0 error, 6 `NU1900` vì NuGet advisory endpoint không truy cập được, Audit giữ nguyên); Unit 72 PASS; Integration 225 PASS, 22 SKIP do các test môi trường/SQL opt-in; format PASS; `git diff --check` PASS. Strict UTF-8: 482 tệp, 0 lỗi; 30 Markdown, 0 liên kết nội bộ hỏng. Razor được biên dịch khi build và MVC flow TestServer PASS. Browser visual/JS/WebSocket handshake thực, SQL-backed end-to-end và RabbitMQ→DOM cho mọi trạng thái: NOT VERIFIED; cần checklist thủ công trong [patient-experience.md](patient-experience.md). Không chạy consumer, ghi DB, stage, commit hoặc push.

### 2026-12-21 — Prompt 04.11.3: điều tra realtime cho Patient

- Người dùng cung cấp bằng chứng F12: `wss://localhost:7102/realtime/hubs/queues` trả HTTP **405** tại `queue-realtime.js` khi browser tự reconnect. Web đang dùng `MapGet` cho route proxy, nên Web từ chối HTTP/2 WebSocket `CONNECT` trước khi chạy handler; Notification Service chưa nhận handshake. Theo hướng dẫn ASP.NET Core WebSockets của Microsoft, HTTP/2 dùng CONNECT và route WebSocket không được chỉ ràng buộc GET. Đã đổi đúng một route Web sang `Map(...)` không khóa HTTP method; handler vẫn bắt buộc HTTPS, `IsWebSocketRequest`, Origin khớp, cookie/phiên hợp lệ và Authorization header chỉ gắn server-side tới Notification. Ghi log chỉ Method/Protocol khi handler được chọn, không ghi cookie/JWT.
- Regression TestServer: anonymous HTTP/2 CONNECT bị authorization redirect; CONNECT có cookie nhưng thiếu WebSocket feature vào handler và nhận 403, **không còn 405**. HTTP/1.1 GET không phải WebSocket vẫn 403; JS asset trả 200. Test này xác minh endpoint selection và guard, chưa thay thế browser handshake 101 thật. Web process đang chạy từ bản cũ; chỉ restart `MediQueue.Web` sau build để áp dụng route mới, rồi xem F12 có CONNECT/HTTP/2 và WebSocket thành công. Không dừng process người dùng trong phiên công cụ.
- Người dùng xác nhận bốn process đang chạy và trang tại `https://localhost:7102`, Role Patient; Appointment kiểm thử `D111E399-3284-4CC4-BE65-F57DDB81A5BB`. SQL chỉ đọc: Appointment `Waiting`, QueueTicket số `006`, QueueChanged Outbox `418DD715-260B-405B-BADD-683ACAAE4173` đã publish lúc `2026-12-21T06:09:59Z`, `QueueVersion=7`, không lỗi retry. API `/health/dependencies` báo SQL/RabbitMQ Connected và Dispatcher Enabled; Notification `/health` báo consumer Connected. Điều này xác nhận phần cấp số và publish Outbox, chưa xác nhận delivery tới browser.
- Web process khởi động sau thời điểm sửa View/JS/DLL, nên không có bằng chứng chạy bản build cũ. Source `Details.cshtml` render `data-realtime-kind="appointment"`, `data-realtime-status`, AppointmentId và `queue-realtime.js` cho Patient ngay cả khi PendingNumber; focused TestServer test đã PASS. Script được Web phục vụ HTTP 200. `\x1e` trong JavaScript là escape một backslash hợp lệ theo byte source; không sửa nhầm delimiter. Không có browser automation trong phiên công cụ (plugin báo thiếu Node runtime). Cần xem View Source/Network WS của phiên người dùng để phân biệt không tải script, handshake bị từ chối, subscription lỗi hay snapshot không cập nhật. Không sửa logic theo giả thuyết.
- Kiểm tra HTTPS bằng quyền phiên người dùng: certificate development hợp lệ và Web/Notification HTTPS health đều 200; lỗi SSPI/certificate trong sandbox chỉ là giới hạn phiên công cụ. Lệnh `dotnet dev-certs https --check --trust` bị automatic approval review từ chối vì có thể thay đổi trust store; không thử đường vòng và không thay đổi chứng chỉ. Chưa xác minh HTTP 101/WebSocket của phiên Patient, Notification ACK, queue count/DLQ hoặc browser DOM sau event. Regression test mới chỉ xác minh render PendingNumber; chưa có test end-to-end browser.
- Sau khi người dùng cung cấp F12 405, restore PASS; build sang `bin/Verification` để tránh khóa Web.exe đang chạy PASS, 0 error/6 warning `NU1900`; unit 72 PASS, integration 223 PASS/22 SKIP; format và `git diff --check` PASS. Route proxy đã sửa; browser handshake và tự cập nhật sau restart Web vẫn NOT VERIFIED.

### 2026-12-21 — Prompt 04.11.2: điều tra PendingNumber runtime

- Nhánh `duan-tuan3-dtc245200016`, HEAD `3626efab`; giữ nguyên toàn bộ mã 04.11/04.11.1 chưa commit. Runtime lúc kiểm tra có `MediQueue.Appointment.Api`, `MediQueue.Web`, `MediQueue.Notification.Service`, **không có process `MediQueue.Queue.Worker`**. API `/health/dependencies` trả HTTP 200 với SQL/RabbitMQ `Connected`, Dispatcher `Enabled`; Notification `/health` trả `consumer=Connected`. Broker native `MediQueueRabbitMQ` đang Running trên cổng 5673. File cấu hình Worker vẫn để `QueueWorker:WorkerEnabled=false` theo chủ ý an toàn, nên phải chạy Worker trong Terminal riêng với biến enable.
- SQL chỉ đọc thấy đúng một **ứng viên** `PendingNumber`: Appointment `ECD3457C-31CE-4C6B-86DB-C4027E379FC7`, tạo `2026-12-21T05:25:38Z`; slot ngày Việt Nam 21/12, Doctor `AB722597-3F9D-447B-B25F-1F5C96537B18`. Outbox `TicketIssuanceRequested` `23730FB1-D187-4BED-9B44-F5D358998291` có JSON hợp lệ, ID/Doctor/ngày khớp, `PublishedAtUtc=2026-12-21T05:25:39Z`, `RetryCount=0`, không có lỗi gần nhất; chưa có Inbox hoặc QueueTicket cho lịch này. DailyQueue hiện có `LastIssuedNumber=2`; **không** suy ra số sẽ cấp cho ứng viên. Cần người dùng xác nhận AppointmentId trước khi coi đây là chính lịch họ báo.
- Điểm kẹt quan sát được là **sau Outbox publish và trước Worker xử lý**; thiếu Worker process là nguyên nhân runtime trực tiếp đối với ứng viên này. Không phát hiện thay đổi code 04.11 vào `MediQueue.Queue.Worker`/`Infrastructure.Messaging`; không sửa nghiệp vụ, không bật consumer, không replay hay ghi SQL. Management API không cấp quyền cho `mediqueue_app`, nên Ready/Unacked/binding/DLQ thực tế **NOT VERIFIED**. Chưa thể tuyên bố khắc phục hoặc nghiệm thu SignalR khi Worker chưa được người dùng chủ động bật và AppointmentId chưa xác nhận.
- Bước tiếp theo: người dùng xác nhận mã lịch, kiểm tra queue cấp số và DLQ trong RabbitMQ Management; sau đó chủ động chạy Worker với `QueueWorker__WorkerEnabled=true` ở Terminal riêng (xem [realtime-notifications.md](realtime-notifications.md)). Đối chiếu SQL/API: một ticket, trạng thái Waiting, Inbox Issued, QueueChanged Outbox, rồi Notification/Patient auto refresh. Nếu message không còn ở queue hoặc vào DLQ, dừng và xin phép trước khi replay idempotent. Không chạy automated write test trên `MediQueue`.
- Kiểm tra: restore **PASS** (6 cảnh báo `NU1900` do advisory endpoint không truy cập được). Build lệnh chuẩn **FAIL do Web.exe đang chạy khóa output**, không phải lỗi biên dịch; build sang `bin/Verification` **PASS**, 0 error/6 cảnh báo. Unit **72 PASS**, integration **223 PASS/22 SKIP**, format verify và `git diff --check` **PASS**. Không thêm test giả để mô phỏng một process không được khởi chạy; các test hiện có không thay thế nghiệm thu runtime bốn process. Chưa bật Worker, chưa ghi database/broker và chưa xác minh kết quả cuối cùng.

### 2026-12-21 — Prompt 04.11.1: cấu hình và kiểm tra an toàn

- Baseline vẫn `3626efab` trên `duan-tuan3-dtc245200016`; toàn bộ thay đổi 04.11 chưa commit được giữ nguyên. Windows Service native Running; `127.0.0.1:5673/15673` mở, cổng Bài 6 `5672/15672` cũng mở; Docker CLI không đọc được Docker API trong phiên này, không tác động container.
- Notification User Secrets riêng đã được cấp `Notification:Password` từ credential app hiện có và so khớp trong bộ nhớ, không in secret/ghi Git. API và Web URL trỏ HTTPS/WSS đúng 7101/7103. Không tạo JWT signing key mới. `dotnet dev-certs https --check` báo không có certificate hợp lệ, nên HTTPS runtime/browser còn NOT VERIFIED.
- Management API từ `mediqueue_app` trả `not_authorised` (không có management tag). DPAPI admin/test không giải mã được trong sandbox. Lượt thử DPAPI bằng quyền nâng cao bị automatic approval review từ chối với lý do truy xuất credential admin/test từ secret store ngoài nguồn dự kiến; không thử đường vòng. Topology, binding và message count thực tế NOT VERIFIED; credential/opt-in `mediqueue-test` không có trong environment. Không provision vhost nghiệp vụ, không bật Consumer/Dispatcher/Worker.
- Bổ sung regression test Web proxy: anonymous bị redirect, request không phải WebSocket bị 403, static realtime JS trả 200. DLQ riêng đã được mô tả chính xác trong [realtime-notifications.md](realtime-notifications.md); chờ người dùng kiểm tra/duyệt trước khi thay đổi topology nghiệp vụ.
- Restore/build PASS, 0 error/6 `NU1900` do NuGet advisory endpoint không truy cập được; unit **72 PASS**, integration **223 PASS/22 SKIP**, format và `git diff --check` PASS. TestServer không chứng minh WebSocket proxy qua HTTPS thật hoặc RabbitMQ→SignalR→browser. Không cài Node/certificate và không hạ TLS.

### 2026-12-21 — Prompt 04.11: Notification Service và SignalR

- Nhánh `duan-tuan3-dtc245200016`; baseline `3626efab` đã commit 04.10. Tuan3 sạch trước khi sửa; untracked cũ ngoài Tuan3 không đụng tới.
- Notification Service hiện chỉ có `/health`. Topology hiện có hai queue `mediqueue.notification.queue-changed.v1` và `mediqueue.notification.appointment-cancelled.v1`, exchange `mediqueue.events` topic. Event contracts version 1 đã có DoctorId/ServiceDate/AppointmentId; không đổi schema hoặc Migration.
- Web MVC proxy đúng WebSocket route SignalR cùng origin, gắn JWT từ session phía server. Notification Service xác minh JWT và quyền tài nguyên bằng Appointment API, không cần truy cập database trực tiếp. Client đọc lại snapshot qua MVC/API sau tín hiệu. Consumer mặc định tắt; không bật vhost nghiệp vụ.
- Đã triển khai parser version 1 tương thích producer cũ, consumer hai queue manual ACK/prefetch/reconnect/retry/DLQ, Hub subscription có kiểm tra Role/resource và revalidate trước khi phát, proxy WSS, client WebSocket SignalR JSON protocol với reconnect/version/snapshot. Không đổi schema, Migration hoặc DB; chỉ thêm package RabbitMQ.Client 7.2.2 đã có cache. Xem [realtime-notifications.md](realtime-notifications.md).
- Restore/build PASS, 0 error; sáu warning `NU1900` vì advisory endpoint không truy cập được. Unit **72 PASS**, integration **222 PASS/22 SKIP**, gồm parser và Hub TestServer. `dotnet format --verify-no-changes` PASS. Smoke host Notification khi `ConsumerEnabled=false`: `/health` 200 với `consumer=Disabled`, anonymous Hub negotiate 401; process đã dừng.
- **NOT VERIFIED:** consumer thật trên `mediqueue-test`, RabbitMQ→SignalR→Web HTTPS/browser end-to-end, JS trên browser thực tế và SQL-backed nghiệp vụ; phiên này không có opt-in/credential test vhost trong environment và không có test nào consume vhost `mediqueue`. Notification DLQ mới cần được người dùng review/provision riêng trên broker nghiệp vụ trước khi bật consumer; không tự khai báo/xóa/purge queue. Node không có trong môi trường nên không chạy `node --check`; không cài thêm công cụ.

### 2026-12-20 — Prompt 04.10: check-in và điều phối hàng đợi

- Baseline `36411a00`, đúng nhánh `duan-tuan3-dtc245200016`, Tuan3 sạch trước khi sửa; untracked cũ ngoài Tuan3 không đụng tới. Đã đọc Prompt 04.10, docs và schema; không cần Migration cho các trường trạng thái/check-in hiện có.
- Người dùng chốt **chỉ gọi lượt bệnh nhân đã check-in**. Check-in cho Receptionist trong đúng ngày khám; NoShow thủ công theo BR-QUE-15: ticket Waiting kế tiếp, slot đã đến giờ, chưa check-in và Doctor không đang phục vụ lượt khác. Không có khoảng phạt tùy ý.
- Đã thêm contract và service command cho check-in, call-next, complete, NoShow; cập nhật Appointment/QueueTicket/DailyQueue, Audit, QueueTransition và QueueChanged Outbox trong SQL transaction `Serializable`. Call-next yêu cầu Idempotency-Key và dùng bảng IdempotencyRequests hiện có. Không tạo Migration hoặc sửa schema.
- Đã mở rộng Queue Query DTO, API controller, typed MVC client và trang chi tiết/hàng đợi cho bốn Role. Receptionist tiếp nhận; Doctor gọi/hoàn thành/NoShow; Patient theo dõi; Admin xem thống kê. MVC POST có antiforgery, PRG và không tự retry command. Xem [queue-operations.md](queue-operations.md).
- Restore/build **PASS** (0 error, 5 `NU1900` do NuGet advisory endpoint không truy cập được); unit **72 PASS/0 FAIL**, integration **210 PASS/22 SKIP/0 FAIL** trên TestServer và fake. `dotnet format --verify-no-changes` **PASS**. Kiểm tra SQL transaction/concurrency, broker end-to-end và HTTPS/browser với tài khoản thật **NOT VERIFIED** vì không có database test cô lập được phép ghi/chứng chỉ HTTPS hợp lệ. Không chạy automated SQL write trên `MediQueue`, không bật Worker/Dispatcher.
- Smoke host API trực tiếp bằng `dotnet run --no-launch-profile` **FAIL do thiếu cấu hình** `ConnectionStrings:MediQueue` trong phiên công cụ; lỗi xảy ra tại đăng ký Infrastructure trước khi host phục vụ request, không phải từ command 04.10. Không tạo connection string giả hoặc sửa secret. Route/API/MVC đã smoke bằng TestServer; HTTP/HTTPS host thật **NOT VERIFIED**.
- Bước nghiệm thu hạ tầng khi có môi trường cô lập được phép ghi: kiểm tra song song hai lệnh call-next, replay cùng Idempotency-Key, check-in lặp, complete lặp, NoShow theo thứ tự và rollback khi lưu Outbox lỗi. Không tự chuyển sang Prompt kế tiếp; không stage, commit hoặc push.

### 2026-12-20 — Prompt 04.9: Queue Query API và MVC

- Baseline `d5909d27` trên nhánh `duan-tuan3-dtc245200016`; Tuan3 sạch trước khi triển khai, untracked cũ ngoài Tuan3 giữ nguyên. Không bật Worker/Dispatcher, không ghi SQL hoặc consume vhost `mediqueue`.
- Đã thêm `GET /queues/{doctorId}` với ngày Việt Nam mặc định, `appointmentId` tùy chọn cho Patient và `GET /queues/doctors` cho nhân viên. Service đọc Doctor, DailyQueue, QueueTicket, Appointment và TimeSlot trong SQL transaction `Serializable`, AsNoTracking, DTO projection. Không tạo DailyQueue/ticket hay message trong GET. Patient chỉ nhận `myVisits` của mình; Doctor chỉ xem queue của mình; staff xem ticket không có thông tin cá nhân bệnh nhân.
- MVC trang chi tiết lịch khám có theo dõi số thật qua typed API client và nút làm mới; trang `/queue-overview` cho Doctor/Receptionist/Admin có bộ lọc bác sĩ/ngày, số đang phục vụ, thống kê và bảng ticket. PendingNumber, Cancelled, queue rỗng và lỗi API có trạng thái hiển thị. Xem [queue-query.md](queue-query.md).
- Restore PASS; build PASS 0 error/5 `NU1900` (NuGet advisory endpoint không truy cập được); unit **70 PASS/0 FAIL**, integration **203 PASS/22 SKIPPED/0 FAIL**. 17 test mới cho quy tắc, route/Role, typed client và MVC PASS. `dotnet format --verify-no-changes` PASS sau khi chuẩn hóa CRLF trong C# mới. SQL thật, concurrency thật và browser HTTPS vẫn **NOT VERIFIED**; test fake không chứng minh SQL transaction.
- Bước còn lại trước nghiệm thu hạ tầng: dùng database test cô lập được phép ghi để xác minh nhiều trạng thái và snapshot đồng thời; nếu chỉ dùng `MediQueue` chính thức, chỉ nghiệm thu read-only bằng tài khoản hợp lệ. Không stage, commit, push hoặc sang Prompt 04.10.

### 2026-12-20 — Prompt 04.8: Queue Worker và cấp số bất đồng bộ

- Baseline `96c5659c` đã commit Prompt 04.7; Tuan3 sạch trước khi sửa, chỉ có untracked cũ ngoài Tuan3. Broker nghiệp vụ trước test: queue cấp số Ready=2, hủy lịch Ready=1; **không consume hoặc purge**. Vhost test có bốn queue đều Ready/Unacked=0.
- Schema hiện tại đủ unique constraint cho DailyQueue `(DoctorId, ServiceDate)`, QueueTicket theo Appointment và `(DoctorId, ServiceDate, QueueNumber)`, Inbox PK `(MessageId, ConsumerName)` cùng `rowversion`; chưa cần Migration. Không truy vấn ghi SQL thật.
- Đã thêm parser/validation, processor SQL `Serializable` ghi QueueTicket, Appointment Waiting, DailyQueue, Inbox, Audit và QueueChanged Outbox cùng transaction. Worker dùng async consumer, prefetch 1, manual ACK sau commit, retry chậm với scope mới, DLQ explicit publish-confirm trước ACK đối với lỗi vĩnh viễn. WorkerEnabled mặc định false; credential Worker ở User Secrets riêng.
- Build bước đầu PASS 0 error; unit mới 3 PASS, parser 5 PASS. Real transport trên `mediqueue-test` với fake SQL handler 4 PASS: consume/ACK, malformed→DLQ, transient retry có backoff, shutdown làm redelivery. Các test này **chưa** chứng minh transaction SQL thật.
- Restore PASS; build toàn Solution PASS 0 error/5 `NU1900` do NuGet advisory endpoint bị chặn. Test mặc định: unit **70 PASS**, integration **186 PASS/22 SKIPPED**, 0 FAIL. Format verification cho các file C# đã sửa và `git diff --check` PASS. Bảy bài RabbitMQ native là opt-in; bốn bài Worker đã PASS trước bước chỉnh parser cuối, còn lần chạy lại sau chỉnh parser là SKIP vì không nạp test credential vào phiên shell hiện tại.
- Smoke host Worker với `WorkerEnabled=false` khởi động tới trạng thái `Application started`, không subscribe broker hay ghi SQL. Phiên sandbox vẫn báo lỗi giải mã Data Protection key ring cũ bằng DPAPI và EventLog không có quyền; không xóa key hoặc hạ cấu hình bảo mật. Vì vậy runtime smoke đánh giá **PARTIAL**, không coi là xác minh key ring hay host sản xuất.
- SQL end-to-end, race giữa hai Worker, hủy lịch song song và việc cấp số thật vẫn **NOT VERIFIED** vì không có database test cô lập được phép ghi. Không bật Worker trên vhost `mediqueue`; cần đối chiếu backlog Ready/Unacked của broker trước khi chủ động nghiệm thu. Không stage, commit, push hay chuyển sang Prompt 04.9.

### 2026-12-20 — Prompt 04.7.1: RabbitMQ native Windows và kiểm thử broker thật

- Đúng nhánh `duan-tuan3-dtc245200016`, HEAD `55f9bc3`; các thay đổi 04.7 chưa commit được giữ nguyên. Không chỉnh Bai1–Bai6/Tuan1/Tuan2 hoặc Docker Bài 6.
- Tiền kiểm Windows: Windows 11 64-bit, PowerShell 5.1, không có Erlang/RabbitMQ native; container `edusubmit-rabbitmq` chạy trên 5672/15672, cổng MediQueue dự kiến trống. Đã cài Erlang/OTP 28.5 và RabbitMQ 4.4.2 từ nguồn chính thức, xác minh SHA-256. Dùng ZIP để cấu hình trước khi tạo service, tránh chiếm cổng Bài 6. Chi tiết tại [rabbitmq-native-windows.md](rabbitmq-native-windows.md).
- Service `MediQueueRabbitMQ` đang Running với node `mediqueue@localhost`; AMQP 127.0.0.1:5673, Management 127.0.0.1:15673, EPMD/distribution chỉ trên loopback. Đã xử lý lỗi `no_epmd_port` do hostname Windows phân giải IP LAN trong khi EPMD nghe loopback. Dữ liệu node cũ được giữ nguyên. Docker Bài 6 không bị thao tác.
- Plugin Management, vhost `mediqueue`/`mediqueue-test`, user `mediqueue_admin`/`mediqueue_app`/`mediqueue_test` và quyền cô lập đã xác minh. Mật khẩu được tạo ngẫu nhiên và lưu DPAPI ngoài Git; mật khẩu app cũng ở .NET User Secrets. `appsettings.Development.json` trỏ native broker, Dispatcher vẫn tắt.
- Real broker integration tests **3 PASS/0 FAIL**: topology, publish ba message tổng hợp có confirm và properties đúng, mandatory return, từ chối sai mật khẩu/sai vhost và lỗi cổng không hoạt động. Không ACK message ở vhost nghiệp vụ, không ghi SQL. Build sau test PASS 0 error/5 NU1900.
- Restore PASS; build PASS 0 error/5 cảnh báo `NU1900` do NuGet advisory endpoint không truy cập được; unit **67 PASS**, integration mặc định **181 PASS/18 SKIPPED/0 FAIL**, ba real broker test opt-in **3 PASS**. Format verification và `git diff --check` PASS. Bốn queue test durable đều có Ready/Unacked bằng 0 sau test; vhost `mediqueue` chưa có topology vì Dispatcher vẫn tắt.
- HTTP liveness API/Web đều trả 200 khi chạy trực tiếp DLL từ output riêng. Trang Login/Find Doctors qua HTTP trả 500 do chính sách antiforgery SecurePolicy=Always, vì không có HTTPS development certificate hợp lệ (`dotnet dev-certs https --check` FAIL). Chưa trust cert mới và không hạ chính sách bảo mật; HTTPS UI smoke **NOT VERIFIED**. EventLog/DPAPI không gây lỗi tại bước liveness này.
- SQL outbox end-to-end, broker restart/recovery, UI HTTPS và Dispatcher trên `MediQueue` thật vẫn **NOT VERIFIED** vì thiếu database test cô lập được phép ghi và chứng chỉ HTTPS hợp lệ. Không bật Dispatcher, không chạy Migration hoặc Prompt 04.8. Bước tiếp theo của người dùng: kiểm tra backlog SQL chỉ đọc, trust dev cert theo quy trình máy cá nhân nếu muốn smoke HTTPS, rồi chủ động nghiệm thu Dispatcher theo [hướng dẫn](rabbitmq-outbox.md).

### 2026-12-20 — Prompt 04.7: RabbitMQ và outbox dispatcher

- Baseline: nhánh `duan-tuan3-dtc245200016`, HEAD `55f9bc3` (04.6 đã commit), tracked/staged clean trước khi sửa. Untracked ngoài Tuan3 giữ nguyên.
- Đã bổ sung RabbitMQ.Client 7.2.2, topology durable, command cấp số, event đổi hàng đợi/hủy lịch, DLX/DLQ cấp số, publisher confirm/mandatory/persistent, validation payload, retry backoff và SQL session application lock phối hợp nhiều dispatcher. `OutboxDispatcher` mặc định tắt, không gửi dữ liệu thật khi khởi động API. `GET /health/dependencies` có trạng thái SQL/broker/dispatcher. Xem [rabbitmq-outbox.md](rabbitmq-outbox.md).
- Unit/integration dùng fake publisher để kiểm tra thành công, nack/return/timeout, định dạng sai, retry, cancellation và lỗi lưu SQL sau confirm. **Chưa** có Queue Worker, consumer, SignalR; broker thật và SQL outbox end-to-end **NOT VERIFIED**.
- Môi trường: cổng RabbitMQ localhost hiện thuộc `com.docker.backend`; không xác minh dịch vụ RabbitMQ/Erlang native. Không dùng Docker, không cài phần mềm hệ thống, không tạo vhost/user, không bật dispatcher và không thay database/schema.
- Còn lại trước nghiệm thu broker thật: người vận hành cung cấp RabbitMQ native, vhost/user riêng và môi trường test cô lập; kiểm tra topology, publisher confirm, mandatory return, ngắt/phục hồi và backlog. Không chạy trên database MediQueue thật. 04.8 chưa bắt đầu.
- Restore PASS; build PASS (0 error, 5 `NU1900` do NuGet advisory endpoint không truy cập được); unit 67 PASS/0 FAIL; integration 181 PASS/0 FAIL/15 SKIPPED; format verification PASS; `git diff --check`, UTF-8 và liên kết nội bộ PASS. Test fake không thay thế broker/SQL end-to-end.
- Smoke bằng DLL: host khởi động với dispatcher tắt và cấu hình thử giả. HTTP `/health` **FAIL trong sandbox** vì ASP.NET Core logging tới Windows EventLog không có quyền, tạo exception sau cảnh báo HTTPS redirection; Data Protection key cũ cũng không giải mã được bằng DPAPI trong phiên này. Không sửa chính sách HTTPS, EventLog hay key ring. HTTPS/browser/SQL thật **NOT VERIFIED**.

### 2026-12-20 — Prompt 04.5.1: sửa đường gửi form đặt lịch

- Nguyên nhân đã tái hiện bằng MVC integration test: `asp-action="Confirm"` chọn route GET có `slotId` từ URL hiện hành và render `action="/my-appointments/confirm/{slotId}"`; route này chỉ nhận GET. POST vào đó trả `405 Method Not Allowed`, chưa gọi typed API client. Test 04.5 cũ POST thủ công vào `/my-appointments/confirm` nên không phát hiện.
- Sửa form dùng tên route POST `ConfirmAppointmentBooking`; test đọc chính `action` render từ HTML rồi gửi form tới URL đó. Test cũng xác nhận route cũ trả `405`. Antiforgery, JWT phía server, PRG, transaction, idempotency và outbox được giữ nguyên.
- Không tự gửi lại booking vào database thật. Các kiểm tra SQL read-only từ môi trường công cụ không kết nối được (`sqlcmd` báo lỗi encryption và bốn test SQL read-only thất bại ở `CanConnectAsync`); trạng thái Appointment của lần nhấn nút thật và HTTP status trình duyệt vẫn **NOT VERIFIED**. Với URL sai đã tái hiện, request không tới booking service; vẫn cần log/network hoặc truy vấn DB từ phiên môi trường của sinh viên để xác nhận lần thực tế.
- Tiến trình Web/API đang chạy từ trước lúc sửa nên cần sinh viên dừng và chạy lại hai terminal để tải bản mới. Không dừng tiến trình của sinh viên, không thay đổi schema hoặc dữ liệu.
- Restore PASS (cảnh báo `NU1900` do nguồn NuGet advisory không truy cập được); build bằng output riêng để tránh DLL đang bị tiến trình Web/API khóa PASS (`0` error, `5` warning); unit `61` PASS, integration `162` PASS/`10` SKIPPED; format verification PASS. Sáu test ghi SQL cô lập vẫn SKIPPED. Bốn test SQL read-only được thử riêng với cấu hình hiện có đều FAIL ở bước kết nối, không chứng minh schema hoặc trạng thái lịch hẹn thật.

### 2026-12-20 — Prompt 04.5: checkpoint A–F

- Baseline `8611ad47`, nhánh `duan-tuan3-dtc245200016`, tracked/staged clean trước khi sửa; untracked cũ ngoài Tuan3 được giữ nguyên.
- Rà schema: TimeSlot có `BookedCount`, `Capacity`, `rowversion` và check constraint; IdempotencyRequest PK `(UserId, IdempotencyKey)`; OutboxMessage/AuditLog đã có. Không đổi model/migration/database.
- Đã thêm Domain overlap/schedule rules, Contracts booking/event; `AppointmentBookingService` dùng transaction `Serializable`, kiểm tra lại Patient/slot/overlap, giữ chỗ, ghi Appointment `PendingNumber`, IdempotencyRequest, OutboxMessage chưa publish và AuditLog trong cùng transaction. `POST /appointments`, `GET /appointments/{id}` và preview phụ trợ đã có quyền Patient; Web gọi qua typed client và có form xác nhận/PRG.
- Unit test quy tắc mới PASS; API và MVC integration test với service giả đã có. Các test giả **không chứng minh SQL Server persistence/concurrency**.
- Phần còn lại của 04.5: rà soát lỗi runtime và trường hợp cạnh tranh, chạy restore/build/toàn suite/format, kiểm tra docs/diff; SQL Server test cô lập, HTTPS/browser visual QA chỉ có thể báo NOT VERIFIED nếu không có môi trường được phép. 04.6 chưa bắt đầu.

### 2026-12-20 — Prompt 04.5: checkpoint G–I và bàn giao

- Hoàn tất route API `POST /appointments`, GET chi tiết/preview Patient-only; MVC xác nhận, POST antiforgery, typed client, PRG và retry cùng `Idempotency-Key` khi kết quả chưa rõ. Bổ sung `ProblemDetails.type` ổn định cho lỗi booking. Không nhận PatientId/status/capacity từ client; không lưu lý do khám vì schema chưa hỗ trợ.
- Unit test: `61` PASS. Integration test: `160` PASS, `10` SKIPPED (4 SQL read-only cũ + 6 SQL booking opt in); `0` FAIL. API/MVC integration dùng fake service/client để kiểm tra route, Role, response, antiforgery và retry; không chứng minh persistence SQL thật. Sáu SQL booking test có guard database `MediQueueBookingTests` và cờ phê duyệt; không tạo database hoặc tự chạy test ghi.
- `dotnet restore` PASS với 5 cảnh báo `NU1900` do nguồn NuGet advisory không truy cập được; `dotnet build --no-restore` PASS 0 error/5 warning; `dotnet format --verify-no-changes` PASS; `dotnet ef migrations has-pending-model-changes` PASS, không đổi model. `git diff --check`, UTF-8 strict và liên kết Markdown nội bộ PASS.
- SQL Server booking/concurrency/rollback, dữ liệu thực tế `MediQueue`, HTTPS với tài khoản thật và browser visual QA: **NOT VERIFIED**. Không apply Migration, không ghi database, không stage/commit/push. 04.6 chưa bắt đầu.
- Khi sinh viên cho phép database test cô lập đã được tạo và áp dụng migration, đặt biến môi trường `MEDIQUEUE_BOOKING_SQL_TEST_CONNECTION` trỏ đúng database `MediQueueBookingTests` và `MEDIQUEUE_BOOKING_SQL_TEST_APPROVED=1` để chạy riêng `SqlBookingConcurrencyTests`; bộ test tự seed/cleanup dữ liệu giả của chính nó. Không đặt hai biến này với `MediQueue` phát triển chính thức.

## 2026-12-19 — Prompt 04.4: Patient discovery

- Milestone A/B: rà Doctor, Department, Room, DoctorSchedule, TimeSlot và quyền hiện có. Chọn chính sách yêu cầu JWT Patient vì chưa có quyết định mở discovery cho anonymous. DTO chỉ chứa dữ liệu phục vụ chọn bác sĩ/slot.
- Milestone C: triển khai service read-only dùng `AsNoTracking`, filter/pagination phía SQL và hai route chính xác `GET /doctors`, `GET /doctors/{id}/slots`. Bác sĩ cần hồ sơ/tài khoản/chuyên khoa hoạt động. Slot còn chỗ dựa trên `BookedCount`, `Capacity`, trạng thái và giờ Việt Nam.
- Milestone D/E: typed API client gọi đúng route, MVC Patient, card bác sĩ, bộ lọc, danh sách slot và empty state. Sidebar/dashboard Patient có mục Tìm bác sĩ. Preview TimeSlot rỗng hiển thị thông báo; nút xác nhận bị khóa khi không có slot mới.
- Milestone F: unit test chính sách khả dụng, API integration test route/role/DTO và MVC flow test. Test fake không chứng minh truy vấn SQL Server thật; SQL read-only **NOT VERIFIED**.
- Milestone G: restore/build PASS; unit 55/55 PASS; integration 151 PASS, 4 SKIPPED (SQL read-only); format verification, `git diff --check` PASS. EF pending model changes: không có thay đổi. UTF-8/liên kết tài liệu sẽ kiểm tra cuối. SQL Server thật, HTTPS với tài khoản thật và browser visual QA **NOT VERIFIED**. Không tạo Migration, không ghi database, không stage/commit/push.

## 2026-12-19 — Prompt 04.3: TimeSlot

- Milestone A: kiểm tra `TimeSlot` hiện có với `Capacity`, `BookedCount`, `IsActive`, `RowVersion`, FK và check constraints. Schema đủ dùng; không tạo/apply Migration.
- Milestone B: thêm quy đổi giờ Việt Nam sang UTC, thuật toán sinh slot đủ thời lượng, bỏ phần lẻ, bỏ slot quá giờ; Domain quản lý sức chứa và trạng thái.
- Milestone C/D: API service có preview read-only, generation kiểm tra lại trong transaction `Serializable`, bỏ qua slot giống hệt, trả 409 cho conflict, ghi AuditLog cùng transaction; quản lý capacity bằng rowversion và mở/đóng có kiểm tra nghiệp vụ. Phân quyền Admin/Doctor/Receptionist tại API.
- Milestone E: typed API client, MVC Controller, danh sách, preview/generation, chi tiết, sức chứa, sidebar theo vai trò, POST antiforgery.
- Milestone F: unit test thuật toán và Domain, API/MVC integration test dùng fake để kiểm tra route, role, validation và render. SQL Server persistence/concurrency **NOT VERIFIED** vì không có database test cô lập được phép ghi; fake service không chứng minh transaction.
- Milestone G: restore/build PASS; unit 48/48 PASS; integration 144 PASS, 4 SKIPPED theo cấu hình SQL read-only; format verification PASS; pending EF model changes PASS (không có thay đổi). Chưa chạy HTTPS với tài khoản thật hoặc browser visual QA. Không ghi `MediQueue`, không stage/commit/push.

## 2026-12-19 — Prompt 04.2: DoctorSchedule

- Milestone A/B: xác nhận model lịch định kỳ `DayOfWeek` và `TimeOnly`, không có ngày cụ thể/rowversion; giữ nguyên schema và migration. Bổ sung Domain update/activate/deactivate, DTO, validation và quy tắc nửa mở.
- Milestone C: thêm service/API với phân quyền Admin/Doctor/Receptionist, kiểm tra phụ thuộc và lịch chồng lấn trong transaction `Serializable`; AuditLog cùng transaction; từ chối sửa/vô hiệu hóa lịch có TimeSlot. Không ghi dữ liệu vào MediQueue để kiểm thử.
- Milestone D/E: thêm typed API client, MVC Controller, form/list/detail, lọc, phân trang, menu đúng Role, POST antiforgery và modal xác nhận.
- Milestone F: unit test Domain, API integration test dùng fake service cho route/authorization/validation và MVC flow test cho ba vai trò, redirect, antiforgery, không lộ JWT. Chưa kiểm chứng transaction và hai request đồng thời trên SQL Server thật; **NOT VERIFIED**. Test API giả lập không chứng minh persistence.
- Milestone G: restore/build PASS; unit 40/40 PASS; integration 137 PASS, 4 SKIPPED (read-only SQL); `dotnet format --verify-no-changes` và `git diff --check` PASS. Browser visual QA và HTTPS với tài khoản thật **NOT VERIFIED**. Không có Migration mới, không stage/commit/push.

## 1. Trạng thái tổng quan

| Thuộc tính | Giá trị |
|---|---|
| Nhánh | `duan-tuan2-dtc245200016` |
| Thư mục nộp | `DT09_HeThongDatLichKhamVaQuanLyHangDoi/Tuan2` |
| Tuần | Tuần 2 — Final Quality Gate |
| Nguồn kế thừa | Commit Tuần 1 `dcee864` — 177 tracked file |
| Pull Request | Chưa tạo; dự kiến `DuAn-Tuan2 - dtc245200016 - Đặng Quốc Trung` |
| Hạn nộp | Chưa được cung cấp |
| Trạng thái mã nguồn | Prompt 03.7 đã commit tại `2e589ca`; Final Quality Gate đang được kiểm tra |
| Trạng thái database | Duy nhất `MediQueue`; đủ hai migration đã apply, Prompt 03.5.1 chỉ xác minh read-only và không ghi dữ liệu |
| Trạng thái Git | Baseline `Tuan2` sạch trước Prompt 03.5; không sửa tracked file ngoài `Tuan2` |

## 2. Nhật ký thực tế

### 2026-11-21 — Sidebar navigation stability & font layout shift

- Xác định trạng thái thu gọn trước đây chỉ được đọc từ `localStorage` ở cuối trang, khiến sidebar có thể render ở 260px rồi mới chuyển 80px sau mỗi điều hướng MVC. Layout nay đặt class bootstrap trên `html` trước khi tải CSS; `dashboard.js` tiếp quản mà không đổi computed layout.
- Active link không còn đổi font từ 500 sang 600. Màu nền, màu chữ, indicator, hover/focus/click feedback và mobile slide vẫn giữ nguyên.
- Dashboard preload đúng ba font dùng ngay ở first viewport: Regular 400, Medium 500 và Bold 700. Main workspace không còn chạy `page-enter` dịch dọc mỗi lần chuyển trang; scrollbar giữ gutter ổn định.
- Bổ sung test cho prepaint bootstrap, font/static asset và đúng một active sidebar item trên chín tuyến Admin/Doctor/Receptionist/Patient.
- Quality gate Release: build 0 error; Unit 34/34, Integration 122 pass + 4 SQL opt-in skip; format và `git diff --check` đạt. Build Debug ban đầu bị khóa bởi một process `MediQueue.Web.exe` đang chạy nên không tự dừng process của người dùng.
- `BROWSER VISUAL QA – NOT VERIFIED`: chưa đo CLS/Computed Font/Network trong browser thật. Không thay đổi database, Migration, package, routing, authentication hay authorization.

### 2026-11-21 — Final Quality Gate Tuần 2

| Milestone | Trạng thái | Kết quả hiện tại | Bước tiếp theo |
|---|---|---|---|
| A — Git & nguồn Đề tài 09 | COMPLETED | Đúng branch/HEAD `2e589ca`, Tuan2 sạch ở baseline; nguồn lớp chỉ xác nhận tên đề tài, sinh viên, đường dẫn và quy định 9 tuần | Duy trì truy vết trung thực |
| B — Architecture & Database Audit | COMPLETED | Chín project, reference một chiều, Web không dùng DbContext; schema/migration không thay đổi | Quality gate cuối |
| C — Functional Regression | COMPLETED | Restore/build đạt; Unit 34/34, Integration hiện tại 122 pass + 4 SQL opt-in skip | Hoàn tất |
| D — Security & SQL Verification | COMPLETED | Authorization/cookie/JWT/antiforgery được audit; 4 SQL read-only fail ở kết nối do mã hóa client, không có lệnh ghi | Ghi NOT VERIFIED |
| E — Product-ready UI/UX Audit | COMPLETED | Bốn dashboard và module quản trị đã rà soát; bỏ nội dung “giai đoạn tiếp theo”, chuẩn hóa trạng thái | Browser QA nếu môi trường cho phép |
| F — Targeted Fixes & Automated Tests | COMPLETED | Đã thêm regression assertion cho microcopy dashboard; full solution test đạt | Hoàn tất |
| G — Repository & Documentation Cleanup | COMPLETED | README được tinh gọn; thêm traceability và acceptance report; roadmap/requirements phân biệt nguồn chính thức và baseline nội bộ | Kiểm tra link/UTF-8 |
| H — Final Acceptance & Study Notes | COMPLETED | Acceptance report/checklist hoàn tất; ghi chú ôn tập được bàn giao ngoài repository | Sinh viên nghiệm thu browser |

**Checkpoint A–D:**

- Nguồn chính thức: `upstream/main:README.md` tại commit `d7ada987025fa087d6290ddbc7e31903260edae7`. Không có đặc tả chi tiết tám nhóm chức năng hay sáu API; đánh dấu `OFFICIAL TOPIC 09 REQUIREMENTS – NOT VERIFIED`.
- Restore locked-mode và build thành công; cảnh báo `NU1900` vì môi trường không truy cập được nguồn advisory NuGet.
- SQL read-only đã thử với đúng `LAPTOP-AQFGUM9Q\SQLEXPRESS/MediQueue`: 4/4 test dừng ở kết nối do máy không hỗ trợ chế độ mã hóa server yêu cầu. Không thay TLS, không Migration, không ghi dữ liệu.

**Checkpoint E–G:**

- Microcopy Dashboard không còn nói về prompt/mốc phát triển; tên trạng thái UI dùng “Đang hoạt động”, “Ngừng hoạt động”, “Kích hoạt lại”.
- Không phát hiện `href="#"` hoặc `javascript:` trong Razor Views. Không thêm package, framework hay asset nặng.
- Tài liệu mới chỉ gồm `topic09-requirements-traceability.md` và `week02-acceptance-report.md`, đúng hai đầu ra cần cho truy vết/nghiệm thu.

**Checkpoint H — final gate:**

- Full solution hiện tại: 34 Unit + 122 Integration pass, 0 fail; 4 SQL opt-in skip khi không truyền connection string. Lần chạy SQL riêng 4/4 fail do lỗi mã hóa môi trường và được báo cáo tách biệt, không che bằng skip.
- `dotnet format --verify-no-changes`, `git diff --check`, UTF-8 và liên kết Markdown nội bộ đều đạt. Không có `bin/obj` hoặc cấu hình local được track; scan không phát hiện signing key/connection string thật trong source.
- NuGet vulnerability audit **NOT VERIFIED** do sandbox chặn kết nối `api.nuget.org:443` (`NU1900`). Kestrel HTTPS và browser visual QA **NOT VERIFIED** do thiếu development certificate; không làm yếu bảo mật để chạy.
- Không tạo/apply Migration, không ghi database, không stage/commit/push/PR và không sửa ngoài `Tuan2`.

### 2026-11-21 — Prompt 03.7: Doctor & Patient Management

| Milestone | Trạng thái | Kết quả hiện tại | Bước tiếp theo |
|---|---|---|---|
| A — Discovery & Data Model Review | COMPLETED | Baseline `9c515e7`; entity/schema snapshot đáp ứng, không cần migration | Doctor backend |
| B — Doctor Backend | COMPLETED | Contract/service/API Admin + self, transaction, audit, idempotent unique link và rowversion | Hoàn tất |
| C — Patient Backend | COMPLETED | Admin list/detail/update + self, registration giữ nguyên, ngày Việt Nam và rowversion | Hoàn tất |
| D — MVC Integration | COMPLETED | Typed client, MVC controllers, session JWT server-side, antiforgery và typed ViewModel | Hoàn tất |
| E — Doctor Management UI | COMPLETED | Index/Create/Edit/Details/Self, filter/paging/responsive/empty state | Hoàn tất |
| F — Patient Management UI | COMPLETED | Index/Edit/Details; dùng lại Account/Profile cho Patient self | Hoàn tất |
| G — Dashboard, Profile & Security | COMPLETED | Sidebar/breadcrumb/quick action theo role; API authorization và token-leak tests | Hoàn tất |
| H — SQL, Regression & Documentation | COMPLETED | Build 0/0; 144 test pass, 4 SQL opt-in skip; tài liệu đồng bộ | Sinh viên review thủ công |

**Checkpoint Milestone A:**

- Git đúng nhánh `duan-tuan2-dtc245200016`; HEAD/local/origin `9c515e7` (`feat(tuan2): implement department and room management`); không có tracked/staged change. Untracked cũ ngoài Tuan2 `Bai3/`, `Tuan1/` được giữ nguyên.
- Baseline chạy lại: restore up-to-date, build 0 warning/0 error; Unit 30 pass, Integration 98 pass/3 SQL opt-in skip.
- `Doctor`: `Id`, unique `UserId`, `DepartmentId` FK restrict, `DisplayName nvarchar(200)`, `IsActive`, `rowversion`; quan hệ 1–1 với `ApplicationUser`, n–1 với Department.
- `Patient`: `Id`, unique `UserId`, `FullName nvarchar(200)`, `DateOfBirth date NULL`, `PhoneNumber varchar(32) NULL`, `IsActive`, `rowversion`; quan hệ 1–1 với `ApplicationUser` restrict.
- Registration hiện tạo Identity Patient + Patient profile trong cùng transaction; account profile ưu tiên `Patient.FullName`, `Doctor.DisplayName`, `StaffFullName`, rồi email alias.
- Chốt `Migration: NOT REQUIRED`: unique UserId, FK, rowversion và các cột cần thiết đã có trong migration snapshot. Không thêm Doctor–Room vì phòng được phân qua schedule/time slot ở giai đoạn sau.
- SQL metadata read-only lần này **NOT VERIFIED** do ODBC/SqlClient không thiết lập được kênh mã hóa (`Encryption not supported on the client`); không thay đổi TLS/SQL certificate và không có lệnh ghi dữ liệu.

**Checkpoint Milestone B–C:**

- Thêm contract, query whitelist, DTO không chứa trường Identity nhạy cảm, `DoctorManagementService`, `PatientManagementService` và hai API controller theo nghiệp vụ.
- Doctor create chỉ nhận tài khoản role Doctor active chưa liên kết và Department active; transaction `Serializable`, unique index và audit bảo vệ liên kết một-một. Update Doctor/Patient dùng rowversion và trả `409` khi xung đột.
- Patient registration cũ không thay đổi. Admin chỉ sửa dữ liệu hành chính tối thiểu; ngày sinh tương lai bị từ chối theo múi giờ Việt Nam. `/me` suy ra owner từ claim `sub`.

**Checkpoint Milestone D–G:**

- Thêm `IProfilesApiClient`, MVC controller Admin/Doctor, ViewModel typed và 8 View Doctor/Patient. JWT tiếp tục ở session store phía server; command MVC có antiforgery và không tự retry.
- Sidebar, breadcrumb và quick action được nối theo role. Admin quản lý Doctor/Patient; Doctor chỉ mở hồ sơ chuyên môn của mình; Receptionist không có quyền; Patient tiếp tục dùng trang hồ sơ hiện hành.
- UI dùng design token sẵn có, bảng responsive, focus, empty state và reduced motion; không thêm package/thư viện.
- Thêm 4 unit test và 12 integration test cho invariant, contract, typed client, API role/self/no-delete/no-sensitive-data và MVC role/token leak/static asset.

**Checkpoint Milestone H — final gate:**

- Restore up-to-date; build `MediQueue.slnx` đạt 0 warning/0 error.
- Unit 34/34 pass; Integration 110 pass, 4 SQL opt-in skip; tổng cộng 144 pass, 0 fail, 4 skip.
- `dotnet format --verify-no-changes`, `git diff --check`, NuGet vulnerability audit và scan secret đạt; 306 tệp source/docs UTF-8 hợp lệ, 0 `bin/obj` được track, 0 file staged.
- Không tạo/apply Migration, không seed/chạy command ghi trên `MediQueue`, không thêm package, không Docker, không stage/commit/push/PR.
- SQL metadata/service query thật vẫn **NOT VERIFIED** do lỗi mã hóa client đã ghi ở Milestone A. TestServer đã smoke render MVC/API và authorization; nghiệm thu browser HTTPS/visual với tài khoản thật còn dành cho sinh viên vì không sử dụng credential/database chính thức.
- Tài liệu chi tiết: `docs/doctor-patient-management.md`. Không tự chuyển Prompt 03.8.

### 2026-11-21 — Prompt 03.6: Department & Room Management

| Milestone | Trạng thái | Kết quả hiện tại | Bước tiếp theo |
|---|---|---|---|
| A — Entity, schema, quan hệ, nghiệp vụ | COMPLETED | Baseline `e831bd5` sạch trong Tuan2; SQL read-only xác nhận schema hiện có đủ, không cần migration | Department backend |
| B — Department API/service/DTO/test | COMPLETED | Admin-only list/detail/create/update/activate/deactivate; audit và dependency guard | Hoàn tất |
| C — Room API/service/DTO/test | COMPLETED | Admin-only list/detail/create/update/activate/deactivate; audit và dependency guard | Hoàn tất |
| D — MVC controller/client/ViewModel | COMPLETED | Typed client, session JWT server-side, MVC authorization và antiforgery | Hoàn tất |
| E — Department UI | COMPLETED | Index/Create/Edit/Details, filter, pagination, empty/error/confirm state | Hoàn tất |
| F — Room UI | COMPLETED | Index/Create/Edit/Details, filter, pagination, empty/error/confirm state | Hoàn tất |
| G — Authorization/integration/responsive/security | COMPLETED | Unit/API/MVC coverage; responsive, focus, reduced motion; không lộ token | Hoàn tất |
| H — SQL/regression/docs/final review | COMPLETED | Restore/build/format đạt; 128 test pass, 3 opt-in SQL skip; tài liệu và diff đã review | Sinh viên review thủ công |

**Checkpoint Milestone A:**

- Git đúng nhánh `duan-tuan2-dtc245200016`; HEAD/local/origin `e831bd5`; không có thay đổi trong Tuan2 trước Prompt 03.6. Untracked cũ `Bai3/` và `Tuan1/` được giữ nguyên.
- `Department`: `Id`, `Code varchar(32)` unique, `Name nvarchar(200)`, `IsActive`; quan hệ 1-n với Doctor, delete restrict.
- `Room`: `Id`, `Code varchar(32)` unique, `Name nvarchar(200)`, `Location nvarchar(300) NULL`, `IsActive`; quan hệ 1-n với DoctorSchedule và TimeSlot, delete restrict. Không có quan hệ Department–Room.
- Database `MediQueue` ONLINE, đủ hai migration đã apply; Department/Room/Doctor/DoctorSchedule/TimeSlot hiện đều 0 bản ghi. Chỉ truy vấn metadata/count read-only, không ghi dữ liệu.
- Chốt không tạo migration: schema đã có Code/Name/Location/IsActive, unique Code và các FK cần thiết. Deactivate Department sẽ chặn khi có Doctor active; deactivate Room sẽ chặn khi có DoctorSchedule hoặc TimeSlot active; không cascade/chuyển dữ liệu liên quan.
- File đã sửa: `docs/progress.md`. Kiểm thử code chưa chạy ở Milestone A; bước tiếp theo là Department Contracts/Service/API và test.

**Checkpoint Milestone B–C:**

- Bổ sung contract có DataAnnotations, whitelist sort/page size, DTO list/detail/summary cho Department và Room.
- Service dùng `AsNoTracking` cho query; command dùng transaction `Serializable`, kiểm tra duplicate/dependency và ghi AuditLog cùng transaction.
- API Controller yêu cầu role Admin, trả ProblemDetails, không cache và không cung cấp DELETE.

**Checkpoint Milestone D–F:**

- `ICatalogApiClient` giữ JWT hoàn toàn phía server; MVC Controller Admin-only, command POST + antiforgery, không retry command.
- Hai module có đủ Index/Create/Edit/Details, sidebar/breadcrumb/quick action, empty/error/confirm/loading state và nội dung tiếng Việt.
- CSS dùng design token hiện hành, responsive table-to-card, focus-visible và reduced-motion; không thêm package hoặc thư viện frontend.

**Checkpoint Milestone G:**

- Thêm unit test entity/contract, API integration test xác thực/phân quyền/validation/command và MVC flow test cho Admin/Patient/anonymous/static asset/token leak.
- Phát hiện và sửa DataAnnotations target trên positional record gây HTTP 500 khi model validation; regression API catalog sau sửa đạt 4/4.

**Checkpoint Milestone H — final gate:**

- `dotnet restore`: tất cả project up-to-date; `dotnet build --no-restore`: 0 warning, 0 error.
- `dotnet test --no-build`: Unit 30/30 pass; Integration 98 pass, 3 test SQL opt-in skip; tổng cộng 128 pass, 0 fail, 3 skip.
- `dotnet format --verify-no-changes`: pass. `git diff --check`: không có whitespace error (chỉ cảnh báo Git chuyển LF/CRLF cho bốn Razor file đã theo cấu hình repository).
- Smoke/authorization/UI render được bao phủ bằng TestServer; Admin mở được cả hai danh mục và static CSS, Patient bị từ chối, anonymous bị chuyển đăng nhập, JWT không xuất hiện trong HTML.
- Test catalog opt-in với SQL Server thật đã được gọi riêng ở chế độ chỉ đọc nhưng SqlClient của môi trường sandbox không thiết lập được kênh mã hóa (`server requires encryption but this machine does not support it`); không phải lỗi dịch LINQ và không có câu lệnh ghi nào được gửi. Khảo sát schema/count bằng `sqlcmd` ở Milestone A đã thành công.
- Thử khởi động Kestrel HTTPS thật không thành công do máy hiện không có development certificate hợp lệ và sandbox không đọc được DPAPI key ring/Event Log. Không tự tạo/trust certificate hoặc sửa cấu hình bảo mật; cần nghiệm thu HTTPS/visual bằng môi trường người dùng đã cấu hình certificate.
- Không tạo/apply migration, không chạy command test trên `MediQueue`, không thêm package, không có DELETE, không stage/commit/push/PR.

### 2026-11-19 — Prompt 03.5.1: sửa lỗi runtime User Management

| Hạng mục | Trạng thái | Kết quả hiện tại | Bước tiếp theo |
|---|---|---|---|
| Git/database precheck | COMPLETED | Đúng nhánh `duan-tuan2-dtc245200016`, HEAD `4536737`; database ONLINE, đủ 2 migration, `StaffFullName nvarchar(150) NULL`, 2 user/4 Role | Hoàn tất |
| Điều tra lỗi gốc | COMPLETED | EF Core không dịch được `OrderBy` sau projection vào positional record `UserRow`; tái hiện bằng query SQL Server thật | Hoàn tất |
| Điều tra Error View | COMPLETED | `UsersController` gọi `View("Error")` nhưng không có view phù hợp; lỗi thứ cấp che lỗi API | Hoàn tất |
| Runtime/error handling fix | COMPLETED | Projection member-init; typed client phân biệt 502/503; shared error state giữ đúng HTTP status và không lộ chi tiết nội bộ | Hoàn tất |
| Regression/final gate | COMPLETED | Full test 113 pass/0 fail/2 SQL skip; opt-in SQL read-only 2 pass; restore/build/format/diff/smoke đạt | Sinh viên nghiệm thu HTTPS/Admin thật |

- Lỗi gốc đã được tái hiện bằng integration test opt-in trên đúng `MediQueue`, không ghi dữ liệu: LINQ expression `OrderByDescending(new UserRow(...).CreatedAtUtc)` không thể translate.
- Lỗi `The view 'Error' was not found` là lỗi thứ cấp trong MVC và che mất ProblemDetails/lỗi API ban đầu.
- SQL read-only xác nhận `20261117142359_InitialCreate` và `20261119135325_AddStaffFullNameToApplicationUser` đã apply; cột mới nullable, max length 150 ký tự; 2 account, 4 Role, 2 user-role; list/aggregate SQL thuần hoạt động.
- `UserManagementService` đã chuyển cả list/details projection sang member-init class. Test opt-in chạy thật list/search/filter/sort/pagination/aggregate/details và fallback tên khi `StaffFullName` null; không ghi database.
- `UsersController` dùng `Views/Shared/UserManagementError.cshtml` với model riêng; 401 kết thúc session, 403 chuyển access denied, 400/404/409/500/502/503 giữ đúng ngữ nghĩa. Lỗi 5xx không hiển thị detail nội bộ.
- Bổ sung regression test cho Admin GET `/Users`, Admin-only, success, API 500, 400/404/409, unavailable, timeout, response không hợp lệ, Error View, token leak và SQL Server thật. Baseline cũ không phát hiện lỗi vì API test thay `IUserManagementService`, Web test thay `IUsersApiClient`, nên không thực thi LINQ provider SQL Server.
- Restore up-to-date; build 0 warning/0 error; unit 26 pass; integration mặc định 87 pass/2 skip; SQL opt-in 2/2 pass; format verification và `git diff --check` đạt.
- Kiểm tra strict UTF-8 đạt 252/252 tệp văn bản; kiểm tra liên kết nội bộ Markdown không phát hiện liên kết hỏng.
- HTTP smoke cô lập đạt: API health 200, `/api/users` anonymous 401, Web health 200, `/Users` anonymous 302, CSS/JS 200. Process do lượt kiểm tra tạo đã dừng.
- Rà soát giữ nguyên antiforgery trên mọi command, cookie Secure/HttpOnly/SameSite và Data Protection. Development dùng ephemeral provider nên cookie/form token cũ sau khi restart không còn giải mã được; production persist key và bảo vệ DPAPI. Không tắt CSRF, không xóa key và không bypass TLS.
- HTTPS và luồng Admin thật trên trình duyệt **NOT VERIFIED**: máy hiện không có development certificate hợp lệ và không yêu cầu mật khẩu Admin. Các command ghi Create/Edit/Activate/Deactivate/Unlock trên database thật cũng **NOT VERIFIED** theo chủ đích an toàn.

### 2026-11-19 — Prompt 03.5: Quản lý người dùng và tài khoản nhân sự

| Milestone | Trạng thái | Kết quả hiện tại | Bước tiếp theo |
|---|---|---|---|
| A — Phân tích dữ liệu và thiết kế | COMPLETED | Xác nhận baseline `4536737`; khảo sát SQL read-only; chốt `StaffFullName` nullable và nguồn tên hiển thị theo profile ưu tiên | Sinh migration cộng dồn review-only |
| B — Schema và migration | COMPLETED | Model/configuration, migration cộng dồn, snapshot và SQL idempotent đã review; không apply | Sinh viên review/apply khi sẵn sàng |
| C — Backend service và API | COMPLETED | DTO, 7 endpoint Admin-only, query phân trang, command, audit, revocation và concurrency | Automated/API gate |
| D — MVC client và controller | COMPLETED | Typed client, controller Admin-only, POST antiforgery và error mapping | UI và regression test |
| E — Premium UI/UX | COMPLETED | Danh sách/form/chi tiết/modal/badge/responsive/reduced motion | Visual QA thủ công |
| F — Dashboard/sidebar/profile | COMPLETED | Sidebar/quick action Admin và nguồn tên staff/profile đồng bộ | Regression test |
| G — Automated test | COMPLETED | 26 unit + 76 integration pass; 1 database test skip | Final gate |
| H — Tài liệu và final gate | COMPLETED | Restore/build/test/format/audit/smoke/UTF-8/link/Git review đạt; giới hạn được ghi rõ | Sinh viên review, chưa commit/apply migration |

**Milestone A — COMPLETED:**

- Nhánh đúng `duan-tuan2-dtc245200016`; HEAD/local/origin cùng ở commit `4536737` (`feat(tuan2): implement premium layout and role-based dashboards`). `Tuan2` sạch, không staged; untracked cũ ngoài phạm vi tại `Bai3` và `Tuan1` được giữ nguyên.
- SQL Server được truy vấn read-only sau khi xác nhận đúng `LAPTOP-AQFGUM9Q\\SQLEXPRESS` / `MediQueue`: database ONLINE, chỉ có migration `20261117142359_InitialCreate`; 2 tài khoản gồm 1 Admin và 1 Patient, Doctor/Receptionist bằng 0; Patient profile bằng 1, Doctor/Department/Room bằng 0.
- `AspNetUsers` hiện chưa có trường tên nhân sự. Chốt thêm `StaffFullName` nullable, tối đa 150 ký tự; migration chỉ được sinh để review, không apply và không sửa `InitialCreate`.
- Nguồn tên hiển thị: Patient dùng `Patient.FullName`; Doctor có hồ sơ dùng `Doctor.DisplayName`; Doctor chưa có hồ sơ, Receptionist và Admin dùng `ApplicationUser.StaffFullName`; email alias chỉ là fallback trình bày và không được lưu như tên.
- Module chỉ cho Admin truy cập; tạo mới giới hạn Doctor/Receptionist; không cho xóa, đổi Role/email hoặc tạo Patient/Admin; phân biệt `IsActive` với Identity lockout.
- Không có SQL ghi, seed, reset Admin, database mới, package mới hoặc thay đổi ngoài `Tuan2`.

**Milestone B–F — COMPLETED:**

- Thêm `ApplicationUser.StaffFullName` nullable 150 ký tự; migration `20261119135325_AddStaffFullNameToApplicationUser`, designer, snapshot và SQL idempotent đã sinh. `InitialCreate` không bị sửa; EF xác nhận model không còn pending change.
- Khảo sát read-only sau khi sinh migration xác nhận database thật vẫn chưa có cột mới, Migration history vẫn chỉ có `InitialCreate` và UserCount vẫn bằng 2.
- API `UsersController` có đủ list/detail/create/update/deactivate/activate/unlock, tất cả Admin-only, `ProblemDetails`, no-store và không có DELETE. Service dùng projection, aggregate, stable sort, phân trang, transaction, Identity concurrency, `AuditLogs` và xoay `SecurityStamp`.
- Bảo vệ Admin/self, chỉ tạo Doctor/Receptionist, không đổi email/Role/mật khẩu và không tạo profile Doctor giả. `IsActive` tách biệt lockout; command lặp hợp lệ là idempotent.
- MVC dùng `UsersApiClient` và session JWT phía server; controller Admin-only, command POST + antiforgery. UI gồm stats, filter, table/card responsive, create/edit/details, badge, empty state, modal xác nhận và reduced motion.
- Sidebar/quick action chỉ hiện cho Admin. Hồ sơ Admin/Receptionist và Doctor chưa có profile dùng `StaffFullName`; Patient/Doctor có profile vẫn ưu tiên nguồn nghiệp vụ.

**Milestone G–H — COMPLETED:**

- Restore đạt; full solution build `0` warning, `0` error; `dotnet format --verify-no-changes` đạt.
- Test đạt 26 unit + 76 integration = 102 pass, 1 database read test skip opt-in, 0 fail. Test dùng service/client double, không ghi `MediQueue`.
- NuGet advisory online: 9/9 project không có package vulnerable theo nguồn hiện tại. Không cài package mới.
- HTTP smoke cô lập: API/Web health 200; `/api/users` anonymous 401; `/Users` anonymous 302 về shared login; CSS/JS module 200. Process do lượt kiểm tra tạo đã dừng.
- UTF-8 strict kiểm tra 257 file: 0 lỗi; 20 Markdown: 0 liên kết nội bộ hỏng; `git diff --check` không có whitespace error. Browser storage mới không được thêm; `localStorage` kế thừa chỉ lưu trạng thái sidebar.
- HTTPS **NOT VERIFIED** vì `dotnet dev-certs https --check --trust` báo không có certificate hợp lệ. Visual QA browser **NOT VERIFIED** vì native computer-use pipe không khả dụng; responsive/accessibility đã được code review và integration render test.
- SQL end-to-end **NOT VERIFIED** theo chủ đích vì migration chưa apply. Hướng dẫn review/apply/xác minh chính xác nằm tại `docs/user-management.md`; không tự chuyển Prompt 03.6.

### 2026-11-19 — Prompt 03.4: Premium Shared Layout và Role-based Dashboard

| Milestone | Trạng thái | Kết quả hiện tại | Bước tiếp theo |
|---|---|---|---|
| A — Dữ liệu và Dashboard API | COMPLETED | DTO theo Role, `DashboardService` EF Core read-only, `GET /api/dashboard/me`, `no-store`; build API cô lập đạt 0 warning/0 error | Tích hợp typed client và MVC |
| B — Shared Layout, Sidebar, Header | COMPLETED | Workspace dùng chung, sidebar responsive, header, breadcrumb, account dropdown; Web build 0 warning/0 error | Kiểm thử tương tác trình duyệt |
| C — Admin Dashboard | COMPLETED | Hiển thị aggregate thật, active/inactive, phân bố bốn Role và quick actions hợp lệ | Bổ sung automated test |
| D — Doctor Dashboard | COMPLETED | Chỉ hiện hồ sơ bác sĩ hiện tại; có empty state khi chưa liên kết | Bổ sung automated test |
| E — Receptionist Dashboard | COMPLETED | Chỉ số danh mục đúng phạm vi lễ tân, không có dữ liệu giả | Bổ sung automated test |
| F — Patient Dashboard | COMPLETED | Chỉ hiện hồ sơ bệnh nhân hiện tại; có empty state khi chưa liên kết | Bổ sung automated test |
| G — Responsive, UI/UX, Security | COMPLETED | Collapse/drawer/focus trap/Escape/reduced motion, role accent, no-store và ownership đã review/test | Visual QA trình duyệt tại Milestone H |
| H — Test, tài liệu, final review | COMPLETED | Build 0/0; 23 unit + 71 integration pass, 1 database test skip; format/audit/docs/Git review đạt | Sinh viên review; không tự chuyển Prompt 03.5 |

**Milestone A — COMPLETED:**

- Baseline sạch trên commit `c9dacb6` (`feat(tuan2): implement MVC authentication and polish UI/UX`).
- SQL Server được khảo sát read-only: `MediQueue` ONLINE; 2/2 tài khoản active, gồm 1 Admin và 1 Patient; 1 Patient profile; Doctor/Department/Room đều 0. Không xuất PII và không ghi dữ liệu.
- Tạo hợp đồng Dashboard trong Contracts; response chỉ điền payload của Role hiện tại, không trả password hash, security stamp, JWT hoặc entity persistence.
- API lấy `sub` và `role` từ JWT đã xác minh, không nhận UserId/Role từ query; Role không hợp lệ bị từ chối.
- `DashboardService` dùng `AsNoTracking`, projection, `CountAsync` qua aggregate và truy vấn tuần tự trên một scoped DbContext; không N+1, không `Task.WhenAll`, không ghi database.
- Admin có total/active/inactive và phân bố bốn Role; Doctor/Patient chỉ đọc profile gắn với `UserId`; Receptionist chỉ nhận aggregate danh mục cần thiết.
- File đang xử lý tiếp theo: `DashboardApiClient`, MVC `DashboardController`, `_DashboardLayout` và shared partials.
- Không có lỗi tồn tại ở Milestone A. Build API cô lập đạt `0` warning, `0` error.

**Milestone B — COMPLETED:**

- Tạo `_DashboardLayout`, sidebar, header, breadcrumb và các partial statistic/quick action/state dùng chung; không tạo liên kết tới controller hoặc chức năng chưa tồn tại.
- Sidebar desktop hỗ trợ expanded/collapsed; chỉ lưu khóa giao diện `mediqueue.ui.sidebar-collapsed`, tuyệt đối không lưu JWT hoặc dữ liệu xác thực trong browser storage.
- Mobile drawer có overlay, đóng bằng Escape, focus trap và trả focus về nút mở; header/account dropdown có role label tiếng Việt, logout POST kèm antiforgery.
- `Profile` và `ChangePassword` chuyển sang workspace mới nhưng giữ nguyên controller, ViewModel, validation và luồng xác thực hiện có.
- Web build cô lập sau Milestone B đạt `0` warning, `0` error.

**Milestone C–F — COMPLETED:**

- Admin Dashboard dùng toàn bộ aggregate từ API: tài khoản, bác sĩ, bệnh nhân, chuyên khoa, phòng khám và phân bố Role; không có magic number hoặc biểu đồ giả.
- Doctor/Patient Dashboard chỉ hiển thị profile gắn với tài khoản hiện tại và có empty state rõ ràng nếu profile chưa tồn tại.
- Receptionist Dashboard chỉ hiển thị các aggregate danh mục phù hợp quyền hạn; không truy cập dữ liệu cá nhân ngoài phạm vi.
- Cả bốn Role dùng welcome banner, thông tin tài khoản và quick actions chung; module lịch hẹn/hàng đợi chưa triển khai được mô tả trung thực, không tạo menu giả.
- File đang xử lý tiếp theo: automated test Dashboard API/MVC/client, security/responsive review và tài liệu.

**Milestone G — COMPLETED:**

- Layout đáp ứng desktop/tablet/mobile; sidebar desktop có hai trạng thái, mobile drawer có overlay/Escape/focus trap/body lock và không gây cuộn ngang theo thiết kế CSS.
- Toàn bộ animation dùng motion token và được rút về gần 0 khi `prefers-reduced-motion: reduce`; control có focus-visible và kích thước tương tác phù hợp.
- API `[Authorize]`, chỉ chấp nhận bốn Role, lấy `sub`/`role` từ principal đã xác minh, giới hạn Doctor/Patient theo ownership và trả `no-store`; MVC yêu cầu đúng bốn Role và đối chiếu Role response.
- JWT chỉ nằm trong token store phía server và Bearer header theo từng request. Browser storage chỉ dùng khóa UI `mediqueue.ui.sidebar-collapsed`; không có token trong View/JavaScript/URL.
- Không tạo menu/link/controller placeholder; các module chưa triển khai chỉ có thông báo trung thực, không dùng số liệu giả.

**Milestone H — CHECKPOINT TRƯỚC FINAL GATE:**

- Bổ sung unit test Role presentation: `23/23` pass.
- Bổ sung API integration test bằng authentication/service test double cô lập và MVC/typed client integration test: `66` pass, `1` database read test skip opt-in, `0` fail.
- Regression Account flow tiếp tục pass; Dashboard test bao phủ bốn Role, 401/403/unavailable, chống query ghi đè identity, no-store và không lộ trường nhạy cảm/JWT.
- Đã tạo `docs/dashboard.md` và đồng bộ README, AGENTS, architecture, API, authentication, actors, business rules, use cases, UI design system, setup, roadmap và week plan.
- Lần chạy integration mặc định đầu tiên bị file lock bởi process API có sẵn của người dùng; không dừng process đó. Chạy lại trong artifacts tạm cô lập đạt đầy đủ kết quả trên và đã xóa artifacts tạm.
- Bước tiếp theo: restore/build/full test/format/NuGet audit, HTTPS/smoke/visual QA, link/UTF-8/Git diff review.

**Milestone H — COMPLETED (final gate):**

- `dotnet restore MediQueue.slnx` thành công; full solution build trong artifacts cô lập đạt `0` warning, `0` error. Việc cô lập tránh can thiệp process API có sẵn đang khóa output mặc định.
- Unit test `23/23` pass; integration test `71` pass, `1` database read test skip opt-in, `0` fail. Tổng tự động: `94` pass, `1` skip, `0` fail.
- `dotnet format --verify-no-changes --no-restore` đạt; UTF-8 strict `0` lỗi; liên kết Markdown nội bộ `0` hỏng; `git diff --check` không phát hiện whitespace error.
- NuGet advisory online xác nhận cả 9 project không có package vulnerable theo nguồn hiện tại; không cài package/công cụ mới.
- HTTP smoke cô lập: API/Web health và Home `200`, Dashboard API anonymous `401`, Dashboard/Profile/ChangePassword anonymous `302` về Login; Dashboard CSS/JS/SVG/font `200`. Login/Register không chạy qua HTTP vì antiforgery cookie bắt buộc Secure — đúng thiết kế bảo mật.
- HTTPS **NOT VERIFIED** trong môi trường Codex: `dotnet dev-certs https --check --trust` báo `No valid certificate found`; không tạo/xóa/trust certificate và không bypass TLS. Cần kiểm tra lại `https://localhost:7101/7102` trong phiên Windows của sinh viên.
- Visual QA browser **NOT VERIFIED**: native computer-use pipe không khả dụng. Automated render test xác minh bốn View/layout/menu/assets; code review xác minh breakpoint, focus, Escape và reduced motion. Checklist thủ công có tại `docs/dashboard.md`.
- Không có Migration/schema/package change; database chỉ được truy vấn read-only. Không stage/commit/push/PR và không chuyển Prompt 03.5.

### 2026-11-19 — Prompt 03.3.1: MVC Authentication, Authorization và premium UI/UX

**Đã hoàn thành:**

- Khôi phục đúng baseline `cf0791c`; trước khi làm không có tracked/staged/untracked change trong `Tuan2`. Untracked cũ ở `Bai3`/`Tuan1` được giữ nguyên.
- Triển khai typed `AccountApiClient` qua `IHttpClientFactory`, HTTPS base URL, timeout/cancellation, Bearer theo từng request và ánh xạ `ProblemDetails`/`ValidationProblemDetails`; không retry command, không bypass certificate.
- Triển khai `IAuthenticationSessionStore` in-memory singleton với session handle ngẫu nhiên 256 bit, ràng buộc `UserId`, absolute expiry và delete; browser không nhận JWT.
- Cấu hình cookie `.MediQueue.Auth` HttpOnly/Secure/SameSite=Lax, tối đa 30 phút, không sliding; Data Protection và antiforgery cookie Secure/Strict.
- Triển khai MVC `AccountController`: login/register Patient/profile/change password/access denied và logout POST-only; return URL local, xóa password trước khi render lỗi, xử lý 401/403/API unavailable.
- Kiểm tra phiên riêng tư qua `GET /api/account/me`; đổi mật khẩu và logout xóa session/cookie local, logout vẫn an toàn khi API tạm lỗi.
- Xây dựng giao diện healthcare responsive cho Home/Login/Register/Profile/ChangePassword/AccessDenied/Error; có validation/loading/toast/password toggle/checklist, focus, hover/active, page entrance và reduced motion.
- Dùng Be Vietnam Pro 400/500/600/700 lưu local từ Google Fonts chính thức, kèm SIL OFL 1.1; logo/icon/minh họa SVG tự xây dựng, không dùng asset bệnh nhân thật hoặc template thương mại.
- Không tạo dashboard/sidebar/CRUD placeholder; không thêm package; giữ nguyên 9 project và Web không tham chiếu Infrastructure.
- Bổ sung test session isolation/expiry, ViewModel, typed client/error mapping, cookie flags/no JWT, antiforgery, login success/failure, return URL, profile, password và logout.
- Build solution đạt `0` warning/`0` error. Automated test hiện đạt 18 unit + 49 integration, 1 database read test skip opt-in, `0` fail.

**Kết quả gate hiện tại:**

- Restore thành công; build đạt `0` warning/`0` error; test đạt 18 unit + 49 integration, 1 database read test skip opt-in, `0` fail; format verification đạt.
- NuGet audit trực tuyến không phát hiện package vulnerable trong cả 9 project.
- HTTP smoke đạt: API health 200, Account API không token 401; Web home/health/error/access-denied và toàn bộ CSS/JS/4 font/SVG kiểm tra đều 200; anonymous profile trả 302 về shared login. Các process do lượt kiểm tra tạo đã dừng.
- UTF-8 strict đạt, 0 liên kết Markdown nội bộ hỏng; Web chỉ tham chiếu Contracts; không có Migration diff hoặc chuỗi JWT/browser storage trong Views/static asset.
- HTTPS thực tế **NOT VERIFIED**: `dotnet dev-certs https --check --trust` trả `No valid certificate found`; không tự tạo/trust/clean certificate theo ràng buộc.
- Visual QA bằng browser automation **NOT RUN** vì native computer-use pipe không tồn tại. Responsive/accessibility đã được kiểm tra bằng code review, CSS breakpoint, integration render/static asset và reduced-motion rule; chưa có bằng chứng screenshot trình duyệt thật.
- Sandbox ghi nhận key ring DPAPI mặc định cũ không giải mã được; không xóa key cũ. Web Development dùng ephemeral Data Protection, non-Development dùng key ring riêng + DPAPI; cần chạy lại HTTPS account flow trong phiên Windows của sinh viên sau khi certificate hợp lệ.

**Không thực hiện:** không SQL/Migration/database write; không reset Admin; không Docker; không sửa `Tuan1`/`Bai3`; không stage/commit/push/PR; không chuyển Prompt 03.4.

### 2026-11-19 — Prompt 03.2: Identity, JWT và Account Management backend

- Tiền kiểm đúng nhánh `duan-tuan2-dtc245200016`; commit nền tảng `24d4e42` có subject `chore(tuan2): initialize week two foundation`.
- Khảo sát SQL read-only: `MediQueue` ONLINE, 22 user table, đúng `InitialCreate`; ban đầu Users/Roles/UserRoles đều 0.
- Triển khai password policy, lockout, unique email, Patient registration transaction, login chung, logout, me, profile và change-password.
- JWT HS256 30 phút, issuer/audience chính thức, key tối thiểu 256 bit, clock skew tối đa 30 giây; mỗi request kiểm tra active/lock/Role/fingerprint SecurityStamp.
- Thêm rate limit cho register/login, `ProblemDetails`, `no-store` cho login và cơ chế bootstrap Role/Admin tường minh không hard-code password.
- Không thay đổi entity shape, DbContext, Fluent API, `InitialCreate` hay snapshot; không tạo Migration/database mới.
- Bootstrap tạo đúng 4 Role `Admin`, `Doctor`, `Patient`, `Receptionist`; lần chạy thứ hai không thay đổi. Sau bootstrap: Users 0, Roles 4, UserRoles 0; không tự tạo Admin.
- Build đạt `0` warning/`0` error. Test an toàn đạt 18 unit + 31 integration; 1 database read test skip theo cơ chế opt-in.
- `dotnet format --verify-no-changes` đạt; NuGet audit không phát hiện package vulnerable trong 9 project; EF xác nhận không có pending model changes.
- Smoke test HTTP: API health/OpenAPI 200 (7 path, có Account API), `/api/account/me` không token 401, register sai validation 400; Web home/health/error/CSS/JS 200; Notification health 200; Queue Worker duy trì running. Toàn bộ process thử nghiệm đã dừng; không ghi user test. HTTPS chưa smoke vì `dotnet dev-certs https --check` báo chưa có certificate hợp lệ.
- Write lifecycle test trên SQL thật không chạy vì chưa có database test cô lập; không tạo user test trong `MediQueue`.
- Không tự tạo Admin; chỉ cung cấp lệnh nhập mật khẩu ẩn cho người dùng chủ động thực hiện.

### 2026-11-19 — Prompt 03.1.1: khởi tạo nền tảng Tuần 2

- Xác nhận nhánh `duan-tuan2-dtc245200016`, tracked diff/staged diff ban đầu rỗng và commit nguồn chính xác `dcee864`.
- Ghi nhận 1.344 untracked file cũ ngoài `Tuan2`, tất cả thuộc `bin/obj` trong `Bai3` và `Tuan1`; không xóa, sửa hoặc di chuyển chúng.
- Dùng `git archive` để kế thừa đúng 177 tracked file của `Tuan1`; không sao chép build output, secret hoặc cấu hình local.
- Giữ nguyên 9 project, Domain, DbContext, Fluent API, `InitialCreate`, snapshot và SQL review script; tách `UserSecretsId` API/Worker cho Tuần 2.
- Rà soát kiến trúc, Domain, EF, MVC/API boundary, DI, configuration và test database read-only.
- Chuẩn hóa thiết kế API JWT + MVC Cookie + JWT token store phía server; bổ sung phân quyền, database isolation, UI/UX, test/risk/acceptance plan trong `week02-plan.md`.
- Không triển khai Login/Register/JWT/CRUD/RabbitMQ/SignalR nghiệp vụ; không tạo Migration/database/seed và không ghi vào `MediQueue`.
- Restore thành công; build đạt `0` warning, `0` error sau khi làm mới NuGet audit. Kiểm tra advisory xác nhận cả 9 project không có package bị báo vulnerable theo nguồn hiện tại.
- Unit test đạt `15/15`; integration test đạt `18`, skip `1` test SQL read-only vì chủ động không cung cấp connection string (`0` fail). Tổng: `33` pass, `1` skip.
- `dotnet ef migrations has-pending-model-changes` xác nhận model khớp snapshot; không tạo Migration và không kết nối database để ghi.
- Smoke test HTTP đạt 200 cho API health, MVC home/health/error/CSS/JavaScript và Notification health; Queue Worker duy trì running. Bốn process do lượt kiểm tra tạo đã được dừng.
- `dotnet format --verify-no-changes --no-restore` trả exit code `0`; workspace loader chỉ từng báo cảnh báo audit mạng trước khi NuGet restore được làm mới.
- Metadata SQL read-only: `MediQueue` ONLINE, 22 user table/21 model table, đúng một `InitialCreate`, không FK/check invalid; không database mới nào được tạo.
- Git cuối: vẫn ở `duan-tuan2-dtc245200016`, HEAD `d7ada98`, không tracked/staged diff; `Tuan2` có 178 file dự kiến nộp và không có `bin/obj` trong status. 1.344 untracked file cũ ngoài `Tuan2` giữ nguyên danh sách/hash ban đầu.

### 2026-11-17 — Phân tích và thiết kế nền tảng

**Đã thực hiện:**

- Xác nhận working directory dự án thuộc `DuAn`, nhánh `duan-dtc245200016` và working tree ban đầu sạch.
- Tổng hợp phạm vi, Actor, yêu cầu chức năng/phi chức năng và ma trận truy vết đề tài 09.
- Đặc tả Use Case, quy tắc nghiệp vụ, state machine và các tình huống cạnh tranh.
- Thiết kế kiến trúc phân tán với Appointment API, Queue Worker, RabbitMQ, Notification Service và SignalR.
- Thiết kế transactional outbox/inbox, idempotency, retry/DLQ và queue version.
- Thiết kế logic database/ERD, transaction boundaries và constraint dự kiến.
- Thiết kế sáu API tối thiểu cùng các API queue/auth/admin cần thiết.
- Lập roadmap 9 tuần và hướng dẫn làm việc cho các lượt Codex tiếp theo.

**Không thực hiện:**

- Không tạo solution/project hoặc mã nguồn ứng dụng.
- Không cài package, không chạy SQL/Migration và không thay đổi database `MediQueue`.
- Không cài/chỉnh RabbitMQ/Erlang.
- Không commit, push hoặc tạo Pull Request.

**Trạng thái review:** Người dùng đã review Prompt 01 và cung cấp quyết định thiết kế chính thức; bộ tài liệu đang chờ review chuẩn hóa lần cuối trước commit đầu tiên.

### 2026-11-17 — Chuẩn hóa theo quyết định thiết kế chính thức

- Rà soát toàn bộ 11 tệp tài liệu và loại bỏ mô hình trạng thái cũ `Called/Booked/Confirmed/InProgress/Skipped`.
- Thống nhất Appointment: `PendingNumber`, `Waiting`, `Serving`, `Completed`, `Cancelled`, `NoShow`.
- Chốt QueueNumber theo Doctor/ngày, bắt đầu 1, định dạng hiển thị tối thiểu ba chữ số và không tái sử dụng.
- Chốt Worker cấp QueueTicket ngay sau đặt lịch; check-in chỉ là metadata tiếp nhận.
- Chốt `call-next` chuyển thẳng `Waiting → Serving`; chỉ Doctor phụ trách được gọi/complete/no-show.
- Chốt hạn hủy trước `Slot.StartAt`, queue yêu cầu đăng nhập, một cơ sở y tế và mỗi Doctor thuộc một chuyên khoa (nay chuẩn hóa tên entity là `Department`).
- Chốt JWT Access Token có thời hạn, không Refresh Token ở v1; SignalR xác thực và kiểm tra group.
- Cập nhật ERD, API, Use Case, Actor, authorization, business rules, state diagram, architecture và roadmap tương ứng.
- Không tạo mã nguồn, không chạy SQL/Migration và không thay đổi database.

### 2026-11-17 — Chuẩn hóa cấu trúc nộp Tuần 1

- Xác nhận đúng nhánh `duan-dtc245200016` và working tree sạch trước khi di chuyển.
- Tạo `DT09_HeThongDatLichKhamVaQuanLyHangDoi/Tuan1` theo README repository lớp.
- Di chuyển nguyên vẹn `README.md`, `AGENTS.md` và 9 tài liệu trong `docs` vào `Tuan1`; không phát hiện tệp đích trùng.
- Cập nhật quy định 9 tuần: mỗi tuần một thư mục, một Pull Request và có thể có nhiều commit thực tế.
- Ghi nhận tiêu đề PR Tuần 1 và hạn nộp 23h59 ngày 17/11/2026.
- Không commit, push hoặc tạo Pull Request.

### 2026-11-17 — Rà soát chất lượng hồ sơ Tuần 1

- Xác nhận cấu trúc `Tuan1` đã đúng nên không di chuyển hoặc tạo bản sao lần nữa.
- Rà soát đủ bài toán, lý do xây dựng, mục tiêu, phạm vi, 4 Actor, phân quyền, requirement, Use Case và business rule.
- Xác nhận có Architecture, ERD, Activity, Sequence, State Diagram cùng thiết kế RabbitMQ/SignalR.
- Bổ sung README với bài toán thực tế, mục tiêu, Actor, kết quả Tuần 1 và kế hoạch Tuần 2; không tạo tiến độ hoặc kết quả kiểm thử giả.
- Bổ sung nguyên tắc tuần sau kế thừa tuần trước, bảo toàn tuần đã nộp và tiếp tục dùng đúng PR nếu giảng viên yêu cầu sửa.
- Không tạo mã nguồn, solution, package, SQL/Migration, commit, push hoặc Pull Request.

### 2026-11-17 — Prompt 02.1: khởi tạo solution và nền tảng kiến trúc

- Xác nhận working directory, nhánh `duan-dtc245200016`, remote và working tree ban đầu sạch; máy có .NET SDK `10.0.102` và runtime .NET `10.0.2`.
- Tạo `MediQueue.slnx`, 7 project trong `src`, 2 project xUnit trong `tests`; tất cả target `net10.0` và có ProjectReference đúng hướng, không vòng phụ thuộc.
- Thêm cấu hình `global.json`, `Directory.Build.props`, `.editorconfig`, `.gitignore`; bật Nullable, ImplicitUsings và deterministic build.
- Cài package ổn định cho EF Core SQL Server/Design, Identity EF Core, JWT Bearer và ASP.NET Core integration testing; rà soát không còn package có advisory lỗ hổng theo NuGet source hiện tại.
- Loại bỏ WeatherForecast/code/test mẫu. Thêm enum trạng thái Appointment/Queue, bốn Role, health contract, health endpoint và ba kiểm thử nền tảng có ý nghĩa.
- Chỉ triển khai `HealthController`; các controller/API nghiệp vụ chưa được tạo để tránh giả trạng thái hoàn thành.
- Khảo sát metadata SQL Server read-only: kết nối Windows Authentication thành công; SQL Server `16.0.1000.6` Express; database hiện không có user table và không có `__EFMigrationsHistory`.
- `dotnet restore` thành công; build thành công `0` warning, `0` error; test đạt `3/3` (2 unit, 1 integration).
- Smoke test đạt: API `/health` 200 tại 5101; Web `/health` và `/` 200 tại 5102; Notification `/health` 200 tại 5103; Worker host khởi động đúng thông báo chưa có consumer nghiệp vụ. Các tiến trình smoke test đã dừng.
- `dotnet dev-certs https --check` báo chưa có development certificate hợp lệ; chưa tạo/trust chứng chỉ và chưa smoke test HTTPS. Launch profile/port HTTPS đã được cấu hình để hoàn thiện sau khi người dùng chủ động chuẩn bị certificate.
- Không tạo hoặc áp dụng Migration, không thực thi SQL ghi, không sửa database, không cài/chỉnh RabbitMQ, không commit/push/tạo Pull Request.

### 2026-11-17 — Prompt 02.2: EF Core Code First và Migration review

- Xác nhận nhánh đúng, working tree ban đầu sạch và Prompt 02.1 đã được lưu tại commit `c694cab`.
- Chốt Controller backend theo nghiệp vụ; loại bỏ phương án controller riêng cho Patient/Doctor/Receptionist/Admin. Frontend vẫn chia khu vực theo bốn Role.
- Chốt một thực thể `Department` cho chuyên khoa, không tạo đồng thời `Specialty`; dùng khóa `Guid` nhất quán.
- Tạo Domain entity: Patient, Doctor, Department, Room, DoctorSchedule, TimeSlot, Appointment, DailyQueue, QueueTicket, QueueTransition; thêm invariant capacity, thời gian, state transition, counter và ngày nghiệp vụ Việt Nam.
- Tạo `ApplicationUser : IdentityUser<Guid>`; không tạo bảng tài khoản riêng, không seed user/password/Role.
- Tạo `MediQueueDbContext`, design-time factory, DI cho API/Worker và các `IEntityTypeConfiguration` riêng.
- Tạo các entity persistence OutboxMessage, InboxMessage, IdempotencyRequest, AuditLog; chuẩn bị retry, deduplication, idempotency và audit.
- Ánh xạ PK/FK, required/max length, enum string, 12 check constraint, unique/filtered index, delete behavior và rowversion.
- Bổ sung unit test invariant và test EF metadata; vòng kiểm tra cuối đạt 24/24 test (15 unit, 9 integration/model), build `0` warning và `0` error.
- Sinh Migration `InitialCreate`, Designer, ModelSnapshot và script idempotent `docs/sql/InitialCreate.sql`; `has-pending-model-changes` xác nhận snapshot khớp model.
- Kiểm tra metadata SQL Server sau cùng xác nhận `UserTableCount = 0`, `HasMigrationHistory = 0`.
- Không chạy `database update`, không thực thi script, không dùng EnsureCreated/EnsureDeleted/Migrate và không thay đổi database `MediQueue`.

### 2026-11-18 — Prompt 02.2.1: refactor ASP.NET Core MVC

- Xác nhận baseline Prompt 02.2 tại commit `7273871`, local/origin đồng bộ và working tree ban đầu sạch.
- Chuyển `MediQueue.Web` từ `AddRazorPages`/`MapRazorPages` sang `AddControllersWithViews` và conventional MVC route.
- Chuyển trang chủ, trang lỗi, Layout, validation partial, ViewImports/ViewStart và scoped CSS từ `Pages` sang `Views`; loại bỏ PageModel và thư mục `Pages` cũ sau khi MVC test đạt.
- Tạo `HomeController` mỏng và `ErrorViewModel`; navigation dùng `asp-controller`/`asp-action`.
- Giữ `HealthController` API; không tạo controller/endpoint nghiệp vụ rỗng hoặc giả.
- Bổ sung integration test cho MVC page, error view, health endpoint và Bootstrap/CSS/JavaScript static assets.
- Bảo toàn chín project, ProjectReference kiến trúc và toàn bộ Domain/Identity/DbContext/Fluent API/Migration; Web vẫn không tham chiếu Infrastructure.
- Kiểm tra EF model không có pending change; database read-only vẫn `UserTableCount = 0`, `HasMigrationHistory = 0`.
- Restore thành công; build `0` warning/`0` error; 32/32 test đạt (15 unit, 17 integration); format verification đạt.
- Smoke test HTTP đạt cho MVC `/`, `/health`, `/Home/Error`, Bootstrap asset; API/Notification `/health` đều 200 và Worker khởi động đúng. Toàn bộ process thử nghiệm đã dừng.
- Không cài package/công cụ, không tạo Migration, không chạy SQL ghi/database update và không thay đổi database.

### 2026-11-18 — Prompt 02.3/02.3.1: áp dụng và xác minh InitialCreate

- Tiền kiểm đúng nhánh/HEAD, working tree sạch; SQL Server `LAPTOP-AQFGUM9Q\SQLEXPRESS`, database `MediQueue` ONLINE, compatibility level 160.
- Lần áp dụng đầu dừng với SQL Server error 10611: cột `QueueTickets.Status` là `varchar(32)` nhưng filtered index dùng literal `N'Serving'`; transaction rollback, chỉ để lại `__EFMigrationsHistory` rỗng.
- Theo phê duyệt Prompt 02.3.1, sửa tối thiểu filter thành `[Status] = 'Serving'`, đồng bộ Fluent API, InitialCreate, Designer, ModelSnapshot và sinh lại SQL script bằng EF CLI.
- Bổ sung test metadata và SQL generation; bổ sung integration test read-only truy vấn 14 DbSet trên SQL Server thật, không ghi dữ liệu.
- Áp dụng thành công `20261117142359_InitialCreate`; Migration History có đúng một dòng, không còn pending Migration/model change.
- Xác minh 21 bảng mô hình + 1 bảng lịch sử, 22 PK, 27 FK, 36 index ngoài PK, 11 unique index, 4 filtered index, 12 check constraint, 1 default và 6 rowversion; không có FK/check bị disabled hoặc untrusted.
- `UX_QueueTickets_Doctor_Serving` unique/enabled, filter `([Status]='Serving')` trên `Status varchar(32)`; không thay đổi quy tắc một Doctor tối đa một ticket Serving.
- Tạo `docs/sql/VerifyDatabase.sql` read-only có guard database và `docs/database-validation.md`; không seed user/Role/dữ liệu mẫu.
- Restore/build thành công, `0` warning/`0` error; 34/34 test đạt (15 unit, 19 integration).
- Smoke test HTTP đạt: API `/health`, Web `/`, `/health`, `/Home/Error`, Notification `/health` đều 200; Queue Worker duy trì chạy. Bốn process đã dừng.
- Không cài package/công cụ, không dùng Docker, không commit/push/tạo Pull Request và không chuyển sang Prompt 02.4.

## 3. Mức độ đáp ứng yêu cầu đề tài

| Hạng mục | Trạng thái hiện tại |
|---|---|
| Doctor/phòng khám và slot còn chỗ | Có Domain/EF model, constraint/index; API chưa triển khai |
| Đặt/hủy Appointment | Có entity/invariant/mapping; transaction/service/API chưa triển khai |
| Cấp số qua RabbitMQ | Có DailyQueue/QueueTicket/Outbox/Inbox schema; publisher/consumer chưa triển khai |
| Worker sinh số/cập nhật queue | Có counter invariant và constraint; Worker nghiệp vụ chưa triển khai |
| Doctor cập nhật lượt phục vụ | Có state machine và filtered index; command API chưa triển khai |
| QueueChanged qua RabbitMQ | Có Outbox persistence; event/publisher chưa triển khai |
| Notification Service + SignalR | Mới ở mức thiết kế; chưa có consumer/Hub |
| Tra cứu Appointment/queue | Có model/index; query API và authorization chưa triển khai |

Chỉ nền tảng Domain/persistence/Migration đã triển khai và schema SQL Server đã được xác minh. Không khẳng định các luồng API nghiệp vụ, booking transaction, RabbitMQ hoặc SignalR đã hoạt động.

## 4. Quyết định thiết kế chính thức

1. QueueNumber riêng theo Doctor/ngày, bắt đầu 1, hiển thị `001...`, không tái sử dụng.
2. QueueTicket được Worker cấp qua RabbitMQ ngay sau đặt lịch, không đợi check-in.
3. V1 không có `Called`; gọi lượt chuyển trực tiếp `Waiting → Serving`.
4. Receptionist hỗ trợ lịch/check-in/theo dõi; chỉ Doctor phụ trách gọi, hoàn thành và NoShow.
5. Hủy trước `Slot.StartAt` nếu chưa phục vụ; NoShow là kết thúc và v1 không gọi lại.
6. Queue yêu cầu đăng nhập; không công khai dữ liệu Patient khác.
7. Một cơ sở y tế; mỗi Doctor thuộc đúng một Department (chuyên khoa).
8. API dùng Identity + JWT Access Token có thời hạn; MVC dùng Cookie và token store phía server; v1 không Refresh Token; SignalR kiểm tra quyền group.
9. SQL Server `LAPTOP-AQFGUM9Q\SQLEXPRESS`; duy nhất database `MediQueue` được dùng xuyên suốt 9 tuần, không tạo database theo tuần.
10. Giữ transactional outbox/inbox, idempotency, concurrency control; SQL là source of truth và event có `QueueVersion`.
11. Timestamp lưu UTC; mọi quyết định nghiệp vụ dùng `Asia/Ho_Chi_Minh`.

## 5. Quyết định Prompt 03.2 đã chốt

- Duy nhất database `MediQueue` trong 9 tuần; không database theo tuần.
- JWT HS256, issuer `MediQueue.Appointment.Api`, audience `MediQueue.Web`, 30 phút, key ngẫu nhiên tối thiểu 256 bit và không Refresh Token.
- Bootstrap Role/Admin tường minh; password Admin chỉ nhập ẩn từ terminal.
- Thu hồi bền vững bằng `SecurityStamp`; mỗi request đều kiểm tra active, lock và Role hiện tại.

Các tham số nghiệp vụ dài hạn như capacity mặc định, độ dài slot, retry/DLQ và retention vẫn được chốt ở prompt triển khai tương ứng.

## 6. Bước tiếp theo đề xuất

1. Sinh viên review toàn bộ `Tuan2`, đặc biệt [week02-plan.md](week02-plan.md), bằng chứng test và trạng thái Git.
2. Sinh viên tự stage/commit/push khi chấp nhận kết quả; commit đề xuất `feat(tuan2): implement MVC authentication and authorization`.
3. Mọi Migration/database change tiếp theo vẫn cần phê duyệt riêng.

Không tự động chuyển sang prompt tiếp theo.

## 7. Tiến độ Tuần 3

### 2026-12-19 — Prompt 04.1, checkpoint A–B: tiền kiểm và kế thừa nền tảng

- Xác nhận đúng nhánh `duan-tuan3-dtc245200016`; HEAD ban đầu `20d0b8f7`, không có tracked diff hoặc staged diff. Các thư mục untracked cũ ngoài `Tuan3` được giữ nguyên.
- Xác minh nhánh nguồn `origin/duan-tuan2-dtc245200016` tại commit đầy đủ `3669b699ad152819f9d4d285cdc51666f265a54a` (commit rút gọn `3669b69`).
- `upstream/main` hiện không còn subtree Tuần 2 để đối chiếu do lịch sử lớp đã dọn dữ liệu sinh viên; chọn snapshot đã commit trên fork làm nguồn kế thừa theo Prompt 04.1.
- Tạo snapshot bằng `git archive` dạng ZIP và chỉ lấy tracked files thuộc `Tuan2`; không merge/cherry-pick, không sao chép `bin`, `obj`, cache, secret hoặc cấu hình local.
- Kế thừa đúng `361` tệp vào `Tuan3`. Đối chiếu SHA-256 xác nhận `361/361` tệp khớp, không có tệp thiếu, thừa hoặc sai nội dung trước khi cập nhật tài liệu Tuần 3.
- Không sửa `Tuan1`, `Tuan2`, bài thực hành, README lớp hoặc thư mục sinh viên khác; không stage, commit, push hay tạo Pull Request.

**Checkpoint tiếp theo:** C — rà soát kiến trúc chín project, EF Core/schema ở chế độ read-only và môi trường công cụ.

### 2026-12-19 — Prompt 04.1, checkpoint C: kiến trúc, EF Core và môi trường

- Xác nhận solution giữ đủ `7` project nguồn và `2` project kiểm thử, tất cả target `net10.0`; `Domain`/`Contracts` độc lập, Web chỉ tham chiếu Contracts và không truy cập `DbContext`/SQL Server.
- Rà soát luồng Identity/JWT/Cookie: API dùng Identity + JWT; MVC dùng cookie HttpOnly/Secure/SameSite và token store phía server; các command MVC có antiforgery. `localStorage` chỉ lưu khóa trạng thái thu gọn sidebar.
- Xác nhận đủ các entity/configuration phục vụ Tuần 3, hai Migration `20261117142359_InitialCreate` và `20261119135325_AddStaffFullNameToApplicationUser`, cùng ModelSnapshot.
- `dotnet ef migrations has-pending-model-changes` đạt: model hiện tại khớp snapshot; không sinh Migration mới. Filter duy nhất cho lượt đang phục vụ vẫn là `[Status] = 'Serving'`.
- SQL Express `MSSQL$SQLEXPRESS` đang chạy. Kết nối bảo mật đến `MediQueue` không thành công nên trạng thái schema thực tế/Migration History hiện là **NOT VERIFIED**; không bật `TrustServerCertificate`, không chạy SQL ghi và không thay đổi database.
- Môi trường: .NET SDK `10.0.102`, runtime `10.0.2`, EF CLI `10.0.11`; chưa có HTTPS development certificate hợp lệ; không phát hiện RabbitMQ, Erlang hoặc dịch vụ RabbitMQ.
- Package giữ nguyên snapshot Tuần 2. Khi đọc package, NuGet báo `NU1900` do không truy cập được `https://api.nuget.org/v3/index.json`; không tắt NuGet Audit và không nâng/cài package.

**Checkpoint tiếp theo:** D — đối chiếu tám yêu cầu, sáu API tối thiểu và lập kế hoạch `04.1`–`04.14`.

### 2026-12-19 — Prompt 04.1, checkpoint D: truy vết và kế hoạch Tuần 3

- Đối chiếu trực tiếp tám yêu cầu và sáu REST API được cung cấp trong Prompt 04.1. Đặc tả gốc chi tiết của giảng viên không có trong snapshot/workspace hiện tại nên được ghi rõ là chưa đọc lại trực tiếp.
- Xác nhận cả tám yêu cầu mới ở mức thiết kế/nền tảng; chưa yêu cầu nào được triển khai và kiểm thử end-to-end. Sáu route tối thiểu đều có thiết kế trong tài liệu nhưng chưa có implementation đúng contract.
- Không dùng `GET /api/doctors` quản trị/hồ sơ của Tuần 2 để báo cáo thay thế `GET /doctors` phục vụ tra cứu Patient.
- Tạo `docs/week03-plan.md` với các lát cắt 04.1–04.14, dependency, gate kiểm thử, giới hạn database/messaging/Git và điều kiện nghiệm thu.
- Cập nhật có chọn lọc README, AGENTS, roadmap và traceability cho nhánh/thư mục Tuần 3, commit nguồn `3669b69`, baseline Prompt 04.1 và PR dự kiến Tuần 3.

**Checkpoint tiếp theo:** E — chạy restore, build, test, format và smoke test trong giới hạn môi trường.

### 2026-12-19 — Prompt 04.1, checkpoint E: quality gate và smoke test

- `dotnet restore MediQueue.slnx`: thành công; `5` cảnh báo `NU1900` do không truy cập được nguồn NuGet vulnerability advisory, không phải lỗi dependency của mã nguồn.
- `dotnet build MediQueue.slnx --no-restore`: thành công, `0` error, `5` warning `NU1900`.
- `dotnet test MediQueue.slnx --no-build`: Unit `34/34` passed; Integration `122` passed, `4` SQL opt-in skipped; tổng `156` passed, `0` failed, `4` skipped (`160` test).
- Lần chạy chẩn đoán riêng bốn test SQL read-only với kết nối mã hóa không ghi dữ liệu đều không thể kết nối vì SQL Server yêu cầu encryption nhưng môi trường máy không hỗ trợ; schema và Migration History tiếp tục **NOT VERIFIED**. Không bật `TrustServerCertificate` hoặc sửa TLS.
- `dotnet format MediQueue.slnx --verify-no-changes --no-restore`: exit code `0`; workspace loader có warning phù hợp với cảnh báo restore đã ghi nhận.
- Smoke HTTP: API `/health` 200; Web `/`, `/health`, CSS và JavaScript 200; Notification `/health` 200; Queue Worker khởi động và xác nhận consumer nghiệp vụ chưa triển khai.
- Login/authorization runtime qua HTTP không thể nghiệm thu vì antiforgery/cookie bắt buộc HTTPS; máy không có development certificate hợp lệ. Các luồng auth vẫn được regression bằng integration test, nhưng HTTPS smoke test được ghi **NOT VERIFIED**.
- API/Web phát hiện Data Protection key hiện có không giải mã được trong ngữ cảnh tiến trình kiểm thử và Windows Event Log không cho ghi; health/static vẫn chạy. Không xóa key, không đổi quyền hệ thống và không sửa bảo mật trong 04.1.
- Toàn bộ bốn tiến trình API/Web/Notification/Worker do lượt smoke test tạo đã được dừng; không dừng tiến trình có sẵn khác.

**Checkpoint tiếp theo:** F — kiểm tra tài liệu/liên kết/UTF-8, Git diff, file dự kiến nộp và hoàn tất báo cáo.

### 2026-12-19 — Prompt 04.1, checkpoint F: tài liệu và bàn giao

- Tệp dự kiến nộp trong `Tuan3`: `362` tệp (`361` tệp kế thừa + `docs/week03-plan.md`); không có `bin`, `obj`, cache, log, secret, certificate hoặc cấu hình local trong Git status.
- So với snapshot nguồn: `356` tệp giữ nguyên; chỉnh đúng `5` tệp tài liệu (`README.md`, `AGENTS.md`, `docs/progress.md`, `docs/roadmap.md`, `docs/topic09-requirements-traceability.md`); thêm `docs/week03-plan.md`; không thiếu tệp nguồn.
- Kiểm tra strict UTF-8 không phát hiện lỗi; kiểm tra toàn bộ `25` tệp Markdown không có liên kết nội bộ hỏng.
- Phạm vi thay đổi chỉ thuộc `Tuan3`; `Tuan1`, `Tuan2`, bài thực hành, README lớp và thư mục khác không bị sửa. Không có staged file, commit, push hoặc Pull Request do Prompt 04.1 tạo.
- Prompt 04.1 hoàn tất và dừng tại đây. `04.2` cùng các module nghiệp vụ mới chưa bắt đầu; commit đề xuất sau khi review: `chore(tuan3): initialize week three foundation`.

### 2026-12-19 — Khôi phục mật khẩu Admin bằng CLI local

- Bổ sung `--reset-admin-password --email <email>` vào bootstrap command runner; chỉ chấp nhận môi trường `Development` và terminal tương tác, nhập mật khẩu mới hai lần dưới dạng ẩn.
- Reset path không chạy bootstrap Role/Admin, không tạo tài khoản và không gán quyền. `IdentityBootstrapper` kiểm tra database guard, tìm user bằng email, xác minh Role Admin, dùng password reset token/Identity password policy và xoay `SecurityStamp` trong transaction.
- Không tạo public endpoint, không sửa PasswordHash bằng SQL, không lưu/in mật khẩu, hash hoặc token. Lượt phát triển không tự chạy command reset trên database `MediQueue`.
- Bổ sung regression test cho nhận diện command, Development guard, xác nhận mật khẩu và việc chỉ gọi reset path. `04.2` vẫn chưa bắt đầu.
- Restore đạt với cảnh báo `NU1900` do môi trường mạng. Build Release đạt `0` error/`5` warning; Debug bị khóa bởi Appointment API có sẵn nên không dừng tiến trình đó. Bốn test command mới đạt `4/4`; toàn suite đạt Unit `34`, Integration `126`, SQL opt-in skip `4` — tổng `160` passed, `0` failed, `4` skipped. Format verification đạt.
- Truy vấn SQL read-only để xác minh email/Role thực tế không kết nối được do ODBC báo encryption không được client hỗ trợ; vì vậy tài khoản cụ thể là **NOT VERIFIED** ở lượt này. Command sẽ kiểm tra `FindByEmailAsync` và `IsInRoleAsync(Admin)` trước mọi thay đổi khi sinh viên chủ động chạy.

### 2026-12-19 — Prompt 04.1.1: sửa Data Protection cho reset Admin

- Nguyên nhân runtime: `AddDefaultTokenProviders()` đăng ký `DataProtectorTokenProvider<ApplicationUser>`, nhưng nhánh CLI trong `Program.cs` xây host trước khi có `IDataProtectionProvider`.
- Đăng ký `AddDataProtection()` trước `AddMediQueueInfrastructure()` và trước cả hai đường `builder.Build()`. Không đổi JWT/Cookie/antiforgery/password policy hoặc key ring.
- Bổ sung test resolve Identity token provider bằng DI dự án, chạy tiến trình CLI thật với input redirect để kiểm tra host dựng được mà không chạm database, và tạo/xác thực reset token trên user cô lập rồi kiểm tra token mất hiệu lực sau xoay SecurityStamp.
- Không chạy reset với Admin thật, không sửa database hay Migration. Kết quả quality gate ghi tại báo cáo lượt thực hiện; SQL thật và reset thật vẫn cần sinh viên tự kiểm tra.

### 2026-12-20 — Prompt 04.6: quản lý và hủy lịch khám

- Baseline: nhánh `duan-tuan3-dtc245200016`, HEAD `468fa9bc`; chỉ sửa Tuan3. Giữ nguyên schema/Migration, database `MediQueue`, các module Identity/booking và 9 project.
- Đã thêm `GET /appointments` có scope và phân trang, mở rộng `GET /appointments/{id}` cho bốn Role, thêm `DELETE /appointments/{id}` hủy logic. Patient hủy lịch của mình; Receptionist hỗ trợ hủy theo quy tắc Actor đã thống nhất; Doctor/Admin chỉ đọc.
- Hủy chỉ với `PendingNumber`/`Waiting` trước giờ slot, chưa check-in. Transaction `Serializable` cập nhật Appointment, `BookedCount`, QueueTicket/QueueTransition nếu có, AuditLog và Outbox; hủy lặp không ghi thêm hoặc hoàn trả lần hai. Không đổi Capacity, DailyQueue counter hoặc số đã cấp. Worker 04.8 phải đọc lại Appointment và bỏ qua yêu cầu cấp số của lịch đã hủy.
- MVC có danh sách, bộ lọc, phân trang, nhóm sắp tới/lịch sử cho Patient, chi tiết và modal xác nhận hủy; POST có antiforgery, server-side typed client gọi DELETE, xử lý 204 rỗng và Post-Redirect-Get. Sidebar có mục lịch khám cho bốn Role.
- Unit test Domain và API/MVC route test giả lập đã thêm. SQL concurrency harness cho hủy đồng thời, hủy/đặt đồng thời, rollback, thay đổi capacity và ticket Waiting được thêm nhưng **SKIPPED/NOT VERIFIED** vì chỉ được chạy trên database test cô lập đã được cho phép; không ghi database thật.
- Build đầu tiên lỗi fake client thiếu phương thức mới, đã sửa. Một test MVC đầu tiên fail vì script chứa chuỗi selector dù form đã ẩn, đã sửa view và test lại. Kết quả full suite cuối: Unit 67 pass; Integration 165 pass, 15 skip, 0 fail. Restore/build/format đều PASS; build có 5 warning `NU1900` do không truy cập NuGet advisory. EF pending model changes PASS. Strict UTF-8 và liên kết Markdown: 322 tệp kiểm tra, 0 lỗi. `git diff --check` không có lỗi whitespace.
- Smoke host API thật trên cổng riêng: `/health` 200, anonymous `/appointments` 401. Web host thật: `/health` và CSS 200, anonymous `/my-appointments` 302 đến login. GET login qua HTTP không thể render vì antiforgery cookie yêu cầu HTTPS; HTTPS/browser chưa xác minh. Host phát log DPAPI không giải mã được key ring hiện có và Event Log không cho ghi trong môi trường chạy thử; không xóa key, thay chứng chỉ/quyền hoặc nới chính sách bảo mật. Không dùng tài khoản thật hay thực hiện đặt/hủy thật.
- Checkpoint còn thiếu xác minh: SQL Server test cô lập cần sinh viên phê duyệt database test đã migrate; browser/HTTPS cần certificate hợp lệ. Không triển khai RabbitMQ/Worker/SignalR ở 04.6. Không stage/commit/push/PR.
