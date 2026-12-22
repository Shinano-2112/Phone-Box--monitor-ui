# PhoneBox Razer Control Suite v2.1.3

Biến điện thoại Android (đã tối ưu cho **Samsung Galaxy A21s — One UI 4.1**, hỗ trợ tự xoay dọc/ngang) thành **màn hình phụ theo dõi phần cứng & điều khiển media đa trình duyệt** phong cách **Razer Chroma**, đóng gói gọn như một phần mềm Windows hoàn chỉnh (không cần Node.js hay thư viện ngoài).

## Tính năng nổi bật

- **Giao diện Razer Chroma HUD** (tự xoay dọc/ngang):
  - Thời tiết tự động theo vị trí thực (GPS/Network Android) thay cho vị trí mặc định.
  - Hiển thị **CPU / DGPU / IGPU / Mạng** với nhãn model nổi bật (`i7-13620H`, `RTX 4050 Laptop`, `UHD`), nhiệt độ (`°C`) và công suất thực tới 1 chữ số thập phân (`Cores/Package W`, `DGPU W`, `IGPU W`).
  - Bộ nhớ **RAM & VRAM kèm %**, đồng hồ hoạt động `UP HH:MM:SS` chạy theo giây thực, chạm dòng VRAM nhảy nhanh sang trang System.
  - **Ổ đĩa tương tác (`C:/D:/E:/F:`):** tự đổi màu cảnh báo (`≥75%` vàng cam, `≥90%` đỏ), chạm mở Windows Explorer, nhấn giữ mở bảng chi tiết dung lượng trống + Storage Sense.
- **Native Hub hợp nhất siêu nhẹ (`PhoneBoxHub.exe`):**
  - Hợp nhất Media Hub + Windows Lock Watcher trong **1 tiến trình C# native duy nhất** (đã loại bỏ hoàn toàn Node.js: giảm **~66 MB Private RAM**, từ `96.3 MB` xuống **`30.1 MB`**!).
  - **Khóa máy `Win + L` & Tự tắt màn hình hệ thống:** tự chuyển sang màn hình đồng hồ đen Razer xanh lá + ngày tháng + thời tiết (`26° · Trời quang`) khi khóa máy, Sleep **hoặc** khi Windows tắt toàn bộ màn hình (`GUID_CONSOLE_DISPLAY_STATE` — an toàn cho setup nhiều màn hình, không chuyển nhầm khi tắt riêng 1 màn phụ). Mở khóa / bật lại màn hình bật full dashboard ngay.
  - **Zero-churn idle:** không spam ghi SSD khi không có tab media hoặc khi khóa máy; **0 timer / 0 reflow** trên các tab trình duyệt không có video/nhạc.
- **PC Agent `v0.12.0` + Khóa cập nhật tự động:**
  - Nâng riêng `PhoneBoxAgent.exe` trên PC lên **`v0.12.0`** (~80 MB Private RAM, hỗ trợ cơ chế đọc quota Antigravity mới và tối ưu stream nhẹ CPU hơn).
  - Đã tắt tự động cập nhật (`updates.auto = false`, ghim tag `v0.11.8#`) trong `config.template.json` / `config.json` để không bao giờ hiện thông báo cập nhật rác hay tải/ghi đè APK Razer tùy biến trên điện thoại.
- **Tối ưu LibreHardwareMonitor (`libre/LibreHardwareMonitor.config`):**
  - Cắt từ **18 cụm phần cứng → chỉ còn 3 cụm cần thiết** (`CPU`, `RTX 4050`, `Intel UHD`): tắt quét SMART SSD, 8 card mạng, RAM SPD, Mainboard, Pin... giúp giảm RAM từ `119.2 MB` xuống **`90.3 MB` Private RAM** và tránh quét SSD liên tục.
- **Lọc tự động phiên overlay rác của Windows:**
  - Tự bỏ qua `Microsoft.XboxGamingOverlay` (Xbox Game Bar), `SnippingTool`, `LockApp`, `NVIDIA Overlay` và các phiên rỗng đang tạm dừng không tiêu đề.
- **Multi-Browser Media Hub Extension v2.1.0** (`extension/`):
  - Dùng chung 1 thư mục cho **Edge, Chrome, Cốc Cốc, Brave, Opera, Vivaldi**.
  - Bảng chọn **NGUỒN PHÁT** liệt kê mọi tab & cửa sổ đang mở media + gộp app Windows (Spotify, VLC...), nút **`↗`** nhảy đúng cửa sổ tab, vuốt ngang đổi nguồn nhanh.
  - Nút âm lượng **2 nấc rõ nghĩa**: **`TAB XX`** (xanh lá — chỉnh riêng tab) ↔ **`EDGE XX` / `APP XX`** (cyan — chỉnh riêng trình duyệt trong Windows Volume Mixer).
  - Đọc/ghi trực tiếp qua `movie_player.getVolume()` / `setVolume()` → sửa triệt để lỗi tỉ lệ `1:2` do YouTube Loudness Normalization trên video nhạc/remix.
- **Control Center GUI (`PhoneBoxRazer.exe`):**
  - Đèn trạng thái trực tiếp (`Agent`, `Media Hub`, `LHM`, `A21s USB`), bật/tắt dịch vụ, tự khởi động cùng Windows, bật/tắt Night Mode, `Test khóa 4s`, sao lưu/khôi phục config, cài APK qua ADB, copy đường dẫn Extension, mở hướng dẫn `.docx`, sửa chữa & gỡ cài đặt.

## Cấu trúc thư mục

```text
PhoneBoxRazer/
├── PhoneBoxRazer.exe                 # Bảng điều khiển trung tâm (WinForms Razer dark UI)
├── install.cmd                       # Cài đặt / tự tải binary gốc nếu mới clone / tạo shortcuts
├── uninstall.cmd                     # Gỡ cài đặt sạch toàn bộ hệ thống
├── LICENSE                           # Giấy phép MIT (ghi công PhoneBox gốc)
├── src/
│   ├── agent/                        # (gitignore) PhoneBoxAgent.exe — tự tải bằng download-deps.ps1
│   ├── hub/PhoneBoxHub.cs|.exe       # Native HTTP Media Hub + Windows SessionLock Watcher
│   └── manager/                      # PhoneBoxRazer.cs, app.ico, setup-suite.ps1, download-deps.ps1, build-docx.py
├── libre/                            # LibreHardwareMonitor.config (EXE/DLL gitignore, tự tải qua install.cmd)
├── extension/                        # Extension đa trình duyệt v2.1.0 (Manifest V3)
├── apk/
│   ├── PhoneBoxRazer-A21s.apk        # File APK Razer Chroma đã build sẵn
│   └── custom-patch/                 # 7 file nguồn tùy biến Kotlin/JS/CSS
├── config/config.template.json       # Mẫu cấu hình Razer Chroma (đã lọc token/serial riêng)
└── docs/Huong_Dan_PhoneBox_Razer.docx
```

## Cài đặt nhanh trên máy mới

1. Clone hoặc tải repo này về `C:\Tool\PhoneBoxRazer` (hoặc bất kỳ thư mục nào).
2. Chạy **`install.cmd`**: script tự động tải `PhoneBoxAgent.exe` & `LibreHardwareMonitor` (cổng `8085`), khởi tạo `config.json` từ `config/config.template.json`, tạo Start Menu / Startup shortcuts và đăng ký Installed Apps.
3. Mở **`PhoneBoxRazer.exe`**:
   - Bấm **`Cài / Cập nhật APK lên A21s`** (cắm cáp USB bật USB Debugging).
   - Bấm **`Mở & Copy đường dẫn Extension`** → mở `edge://extensions` (hoặc Chrome/Cốc Cốc/Brave) → bật **Developer mode** → **Load unpacked** → dán đường dẫn thư mục `extension/`.
   - Mở **Start Menu → PhoneBox Razer → LibreHardwareMonitor** (chấp nhận UAC) để đọc nhiệt độ & điện năng `W` của CPU/iGPU. *(Mẹo: trong LHM vào **Options → Run On Windows Startup** để lần sau bật máy tự chạy luôn!)*

## Gỡ cài đặt

- Qua **Windows Settings → Apps → Installed apps → PhoneBox Razer Control Suite → Uninstall**, hoặc nút đỏ **`Gỡ cài đặt`** trong `PhoneBoxRazer.exe`, hoặc chạy `uninstall.cmd`.

## Bảo mật

Repo này **không** chứa token LAN/Webhook, serial thiết bị USB (`config.backup.json` được gitignore) hay binary gốc 190 MB (`PhoneBoxAgent.exe`).

## Ghi công, Giấy phép & Miễn trừ (Credits, License & Disclaimer)

- **PhoneBox gốc:** [ersinkoc/phonebox](https://github.com/ersinkoc/phonebox) — Copyright (c) 2026 Ersin KOÇ (**MIT License**), nền tảng cho `PhoneBoxAgent` và app Android tùy biến trong `apk/`.
- **LibreHardwareMonitor:** [LibreHardwareMonitor/LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) (**MPL-2.0**) — không đóng gói binary trong repo này, chỉ tự tải bản phát hành chính thức qua `src/manager/download-deps.ps1`.
- **Giấy phép dự án:** phát hành theo **MIT License** (xem chi tiết tại [LICENSE](LICENSE)).
- **Miễn trừ nhãn hiệu (Trademark Disclaimer):** *Razer* và *Razer Chroma* là nhãn hiệu đã đăng ký của Razer Inc. Đây là dự án cá nhân phi thương mại chỉ lấy cảm hứng từ phong cách phối màu xanh neon, không sử dụng logo chính thức của Razer và không liên kết hay được bảo trợ bởi Razer Inc.
