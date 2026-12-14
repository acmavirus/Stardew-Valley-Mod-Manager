# Stardew Valley Mod Manager

Ứng dụng desktop Windows (**C# / .NET 8 WinForms**) giúp quản lý mod Stardew Valley (SMAPI) trực quan, giao diện đậm chất Stardew Valley (khung gỗ ấm áp, nền giấy da cổ điển) bằng **Tiếng Việt**.

## Tính năng chính

- **Tự động phát hiện thư mục `Mods`**: Tự động dò các đường dẫn phổ biến của Steam (kể cả `libraryfolders.vdf`), GOG, Xbox Game Pass hoặc cho phép người dùng chọn thủ công và ghi nhớ cấu hình tại `%AppData%\StardewValleyModManager\settings.json`.
- **Quét & đọc `manifest.json` chuẩn SMAPI**:
  - Hỗ trợ tệp JSON có comment (`//`, `/* */`), trailing comma, UTF-8 BOM, và định dạng `Version` dạng chuỗi hoặc object cũ.
  - Quét cả mod đơn lẻ lẫn mod pack nhiều thư mục con.
  - Tự động phát hiện thiếu hoặc đang tắt mod phụ thuộc (`ContentPackFor` và `Dependencies`) cũng như lỗi `manifest.json`.
- **Bật / Tắt mod nhanh theo chuẩn SMAPI**:
  - Tích chọn trực tiếp trên danh sách (hoặc phím `Space` / nút trong khung chi tiết) để thêm/xóa dấu chấm (`.`) ở đầu tên thư mục mod.
  - Bảo vệ tránh xung đột tên và thông báo rõ nếu game đang khóa tệp.
- **Cài đặt mod từ `.zip` (Kéo-thả hoặc chọn tệp)**:
  - Kéo thả một hoặc nhiều tệp `.zip` trực tiếp vào cửa sổ ứng dụng hoặc nhấn `+ Cài Mod (.zip)`.
  - Tự động xử lý cả zip có `manifest.json` ở root, zip bọc trong thư mục `Mods/`, hoặc zip chứa nhiều thư mục mod.
  - Hỏi xác nhận ghi đè khi mod đã tồn tại và kiểm tra chống lỗ hổng đường dẫn (Zip Slip).
- **Tìm kiếm, lọc & sắp xếp**:
  - Tìm kiếm tức thì theo tên mod, tác giả, `UniqueID`, mô tả hoặc tên thư mục.
  - Bộ lọc trạng thái: `Tất cả`, `Đang bật`, `Đang tắt`, `Cảnh báo`.
  - Sắp xếp theo tên (A → Z, Z → A), tác giả hoặc trạng thái.
- **Gỡ cài đặt an toàn**: Chuyển thư mục mod vào Thùng rác Windows (Recycle Bin) để có thể khôi phục khi cần.

## Yêu cầu hệ thống

- Windows 10 / 11
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (hoặc .NET 8 Windows Desktop Runtime để chạy bản đã build)

## Cách build và chạy

Mở PowerShell tại thư mục gốc dự án:

```powershell
# Chạy ứng dụng
dotnet run --project src/StardewModManager.App

# Build bản Release
dotnet build -c Release

# Chạy toàn bộ unit test
dotnet test
```

## Cấu trúc dự án

```text
├── StardewModManager.slnx
├── src/
│   ├── StardewModManager.Core/   # Models & Services (đọc manifest, quét mod, bật/tắt, cài zip)
│   └── StardewModManager.App/    # Ứng dụng WinForms (.NET 8) giao diện Stardew Valley
└── tests/
    └── StardewModManager.Tests/  # Unit tests (xUnit)
```
