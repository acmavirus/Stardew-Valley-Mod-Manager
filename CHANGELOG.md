# Changelog

## [1.1.0] - 2026-12-15

### Added
- Tự động phát hiện thư mục game Stardew Valley đa nguồn: SMAPI Log, Windows Registry (Steam/GOG/Uninstall), `libraryfolders.vdf`, `appmanifest_413150.acf` và quét sâu các ổ đĩa cố định; bổ sung hộp thoại chọn bản cài đặt khi phát hiện nhiều thư mục game.
- Tab mới **Khám phá Mod (Nexus Mods)** dùng Nexus Mods GraphQL API v2: xem mod mới đăng, mới cập nhật, tải nhiều, nhiều đề cử; tìm kiếm, phân trang, ảnh bìa thu nhỏ, gắn nhãn **"Đã cài"** tự động đối chiếu `UpdateKeys` và nút mở trang tải nhanh.
- Hỗ trợ cấu hình `NEXUS_API_KEY` an toàn qua tệp `.env` (không đưa vào mã nguồn/Git) hoặc nhập/kiểm tra trực tiếp qua hộp thoại **API Key Nexus...** trong ứng dụng.

### Fixed
- Sửa lỗi `NullReferenceException` trong constructor của `StardewSearchBox` khi gọi `OnResize` trước khi khởi tạo control con.
- Sửa lỗi mất tương phản chữ trên nền tối do `ParchmentPanel.BackColor` kế thừa màu gỗ đậm.

## [1.0.0] - 2026-12-15

### Added
- Khởi tạo solution .NET 8 gồm `StardewModManager.Core`, `StardewModManager.App` (WinForms `net8.0-windows`) và `StardewModManager.Tests` (xUnit).
- Bộ đọc `manifest.json` tương thích SMAPI (hỗ trợ comment, trailing comma, BOM, version object).
- Tự động dò thư mục `Stardew Valley\Mods` (Steam, `libraryfolders.vdf`, GOG, Xbox) và lưu cấu hình người dùng.
- Quét mod đệ quy hỗ trợ mod pack, nhận diện trạng thái bật/tắt dấu `.` và kiểm tra thiếu/tắt phụ thuộc (`Dependencies`, `ContentPackFor`).
- Cài đặt mod từ tệp `.zip` bằng nút bấm hoặc kéo-thả trực tiếp vào cửa sổ, có bảo vệ chống Zip Slip và xác nhận ghi đè.
- Gỡ cài đặt mod an toàn bằng cách đưa vào Thùng rác Windows (Recycle Bin).
- Giao diện WinForms tùy biến phong cách Stardew Valley (khung gỗ, nền giấy da cổ điển, Tiếng Việt) với đầy đủ trạng thái Loading, Empty, Error và Success.
- Bộ 14 unit tests kiểm chứng parser, scanner, toggle, filter/sort và zip installer.
