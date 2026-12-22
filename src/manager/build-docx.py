import zipfile
import xml.etree.ElementTree as ET
from xml.sax.saxutils import escape
from pathlib import Path
from datetime import datetime, timezone

OUT_PATH = Path(__file__).resolve().parents[2] / "docs" / "Huong_Dan_PhoneBox_Razer.docx"
OUT_PATH.parent.mkdir(parents=True, exist_ok=True)


def w_p(text="", bold=False, italic=False, size=20, color="1E2921", font="Segoe UI",
        space_before=0, space_after=80, align="left", shade=None, border_bottom=None,
        border_left=None, indent_left=0):
    ppr = []
    if align != "left":
        ppr.append(f'<w:jc w:val="{align}"/>')
    ppr.append(f'<w:spacing w:before="{space_before}" w:after="{space_after}" w:line="276" w:lineRule="auto"/>')
    if indent_left:
        ppr.append(f'<w:ind w:left="{indent_left}"/>')
    if shade:
        ppr.append(f'<w:shd w:val="clear" w:color="auto" w:fill="{shade}"/>')
    bdr = []
    if border_bottom:
        bcolor, bsz = border_bottom
        bdr.append(f'<w:bottom w:val="single" w:sz="{bsz}" w:space="4" w:color="{bcolor}"/>')
    if border_left:
        bcolor, bsz = border_left
        bdr.append(f'<w:left w:val="single" w:sz="{bsz}" w:space="10" w:color="{bcolor}"/>')
    if bdr:
        ppr.append('<w:pBdr>' + ''.join(bdr) + '</w:pBdr>')

    rpr = [
        f'<w:rFonts w:ascii="{font}" w:hAnsi="{font}" w:cs="{font}"/>',
        f'<w:color w:val="{color}"/>',
        f'<w:sz w:val="{size}"/>',
        f'<w:szCs w:val="{size}"/>',
    ]
    if bold:
        rpr.append('<w:b/>')
    if italic:
        rpr.append('<w:i/>')

    return (
        f'<w:p><w:pPr>{"".join(ppr)}</w:pPr>'
        f'<w:r><w:rPr>{"".join(rpr)}</w:rPr>'
        f'<w:t xml:space="preserve">{escape(text)}</w:t></w:r></w:p>'
    )


def h1(text):
    return w_p(
        text, bold=True, size=28, color="0F511A",
        space_before=260, space_after=120,
        border_bottom=("44D62C", 12)
    )


def h2(text):
    return w_p(
        text, bold=True, size=22, color="142619",
        space_before=160, space_after=60
    )


def bullet(lead, body):
    return (
        '<w:p><w:pPr><w:spacing w:before="20" w:after="55" w:line="264" w:lineRule="auto"/>'
        '<w:ind w:left="360" w:hanging="180"/></w:pPr>'
        '<w:r><w:rPr><w:rFonts w:ascii="Segoe UI" w:hAnsi="Segoe UI" w:cs="Segoe UI"/>'
        '<w:color w:val="289619"/><w:sz w:val="20"/><w:szCs w:val="20"/><w:b/></w:rPr>'
        '<w:t xml:space="preserve">•  </w:t></w:r>'
        f'<w:r><w:rPr><w:rFonts w:ascii="Segoe UI" w:hAnsi="Segoe UI" w:cs="Segoe UI"/>'
        f'<w:color w:val="142619"/><w:sz w:val="20"/><w:szCs w:val="20"/><w:b/></w:rPr>'
        f'<w:t xml:space="preserve">{escape(lead)}</w:t></w:r>'
        f'<w:r><w:rPr><w:rFonts w:ascii="Segoe UI" w:hAnsi="Segoe UI" w:cs="Segoe UI"/>'
        f'<w:color w:val="222D25"/><w:sz w:val="20"/><w:szCs w:val="20"/></w:rPr>'
        f'<w:t xml:space="preserve">{escape(body)}</w:t></w:r></w:p>'
    )


def callout(lines, border_color="44D62C", bg="EEF6EF", text_color="102414"):
    out = []
    for i, line in enumerate(lines):
        sb = 80 if i == 0 else 10
        sa = 80 if i == len(lines) - 1 else 10
        out.append(w_p(
            line, bold=False, size=18, color=text_color, font="Consolas",
            space_before=sb, space_after=sa, shade=bg,
            border_left=(border_color, 18), indent_left=160
        ))
    return ''.join(out)


def table(headers, rows, col_widths):
    total_w = sum(col_widths)
    grid = ''.join(f'<w:gridCol w:w="{w}"/>' for w in col_widths)
    tbl = [
        '<w:tbl>',
        '<w:tblPr>',
        f'<w:tblW w:w="{total_w}" w:type="dxa"/>',
        '<w:tblBorders>',
        '<w:top w:val="single" w:sz="6" w:space="0" w:color="1D3A24"/>',
        '<w:left w:val="single" w:sz="4" w:space="0" w:color="C6DAC9"/>',
        '<w:bottom w:val="single" w:sz="8" w:space="0" w:color="1D3A24"/>',
        '<w:right w:val="single" w:sz="4" w:space="0" w:color="C6DAC9"/>',
        '<w:insideH w:val="single" w:sz="4" w:space="0" w:color="D5E4D7"/>',
        '<w:insideV w:val="single" w:sz="4" w:space="0" w:color="D5E4D7"/>',
        '</w:tblBorders>',
        '<w:tblCellMar><w:top w:w="70" w:type="dxa"/><w:left w:w="110" w:type="dxa"/>'
        '<w:bottom w:w="70" w:type="dxa"/><w:right w:w="110" w:type="dxa"/></w:tblCellMar>',
        '</w:tblPr>',
        f'<w:tblGrid>{grid}</w:tblGrid>',
    ]

    # Header row
    tbl.append('<w:tr><w:trPr><w:tblHeader/></w:trPr>')
    for idx, htxt in enumerate(headers):
        tbl.append(
            f'<w:tc><w:tcPr><w:tcW w:w="{col_widths[idx]}" w:type="dxa"/>'
            '<w:shd w:val="clear" w:color="auto" w:fill="142619"/></w:tcPr>'
            f'{w_p(htxt, bold=True, size=18, color="8EFF76", space_before=0, space_after=0)}'
            '</w:tc>'
        )
    tbl.append('</w:tr>')

    # Data rows
    for r_i, row in enumerate(rows):
        fill = "FFFFFF" if r_i % 2 == 0 else "F4F9F5"
        tbl.append('<w:tr>')
        for c_i, cell in enumerate(row):
            is_bold = (c_i == 0)
            col_hex = "0F3D18" if c_i == 0 else "222D25"
            tbl.append(
                f'<w:tc><w:tcPr><w:tcW w:w="{col_widths[c_i]}" w:type="dxa"/>'
                f'<w:shd w:val="clear" w:color="auto" w:fill="{fill}"/></w:tcPr>'
                f'{w_p(cell, bold=is_bold, size=18, color=col_hex, space_before=0, space_after=0)}'
                '</w:tc>'
            )
        tbl.append('</w:tr>')

    tbl.append('</w:tbl>')
    return ''.join(tbl) + w_p("", space_before=0, space_after=60)


def build_body():
    now_str = datetime.now().strftime("%d/%m/%Y")
    parts = []

    # Cover Banner
    parts.append(
        '<w:tbl><w:tblPr><w:tblW w:w="9638" w:type="dxa"/>'
        '<w:tblBorders><w:top w:val="single" w:sz="24" w:space="0" w:color="44D62C"/>'
        '<w:bottom w:val="single" w:sz="18" w:space="0" w:color="00E5FF"/>'
        '<w:left w:val="none"/><w:right w:val="none"/></w:tblBorders>'
        '<w:tblCellMar><w:top w:w="220" w:type="dxa"/><w:left w:w="260" w:type="dxa"/>'
        '<w:bottom w:w="220" w:type="dxa"/><w:right w:w="260" w:type="dxa"/></w:tblCellMar>'
        '</w:tblPr><w:tblGrid><w:gridCol w:w="9638"/></w:tblGrid>'
        '<w:tr><w:tc><w:tcPr><w:tcW w:w="9638" w:type="dxa"/>'
        '<w:shd w:val="clear" w:color="auto" w:fill="0B180E"/></w:tcPr>'
        + w_p("PHONEBOX RAZER CONTROL SUITE", bold=True, size=40, color="8EFF76",
              font="Consolas", space_before=0, space_after=60)
        + w_p("Hướng dẫn Cài đặt, Sử dụng, Tinh chỉnh & Gỡ cài đặt Chi tiết",
              bold=False, size=24, color="DDF7DE", space_before=0, space_after=80)
        + w_p(f"Phiên bản: 2.1.3   ·   Thiết bị: Samsung Galaxy A21s (One UI 4.1) + Windows Laptop   ·   Cập nhật: {now_str}",
              bold=False, size=18, color="7EF4FF", font="Consolas", space_before=0, space_after=0)
        + '</w:tc></w:tr></w:tbl>'
    )
    parts.append(w_p("", space_after=80))

    # Chapter 1
    parts.append(h1("1. Tổng quan & Kiến trúc hệ thống"))
    parts.append(w_p(
        "PhoneBox Razer Control Suite biến chiếc Samsung Galaxy A21s thành màn hình phụ hiển thị thông số phần cứng "
        "và bảng điều khiển media đa trình duyệt phong cách Razer Chroma (tự xoay dọc/ngang). Toàn bộ mã thực thi, "
        "cảm biến, extension trình duyệt, APK tùy biến và tài liệu đã được gom gọn về một thư mục phần mềm duy nhất "
        "trên Windows, vận hành giống một ứng dụng Windows tiêu chuẩn."
    ))
    parts.append(table(
        ["Thành phần", "Vai trò chính", "Cổng / Kết nối", "Tài nguyên"],
        [
            ["PhoneBoxRazer.exe", "Bảng điều khiển trung tâm (Control Center GUI) bật/tắt dịch vụ, tinh chỉnh, cài APK, sửa lỗi, gỡ cài đặt.", "Giao diện Desktop", "0 MB khi đóng"],
            ["PhoneBoxAgent.exe (v0.12.0)", "Thu thập CPU, RAM, DGPU, IGPU, mạng, ổ đĩa, quota Antigravity mới và đồng bộ qua USB ADB reverse (đã khóa auto-update để bảo vệ APK Razer).", "127.0.0.1:8765 (USB)", "~80 MB RAM, <1% CPU"],
            ["PhoneBoxHub.exe", "Hợp nhất Media Hub + bắt khóa máy Win + L & tắt màn hình hệ thống (GUID_CONSOLE_DISPLAY_STATE) trong 1 tiến trình C# native duy nhất.", "127.0.0.1:8769", "~33 MB RAM, ~0% CPU"],
            ["LibreHardwareMonitor", "Đã tối ưu CHỈ quét 3 cụm CPU + DGPU + iGPU (tắt 15 cụm thừa: SSD SMART, 8 card mạng, RAM SPD, Mainboard, Pin).", "127.0.0.1:8085", "~90 MB RAM (chạy khay)"],
            ["Extension v2.1.0", "Quét từng tab YouTube/Shorts/Music/FB/Twitch/SoundCloud, đồng bộ âm lượng YouTube 1:1, 0 timer trên tab không media.", "Edge/Chrome/Cốc Cốc...", "~0% CPU"],
        ],
        [2100, 3938, 1900, 1700]
    ))

    # Chapter 2
    parts.append(h1("2. Cấu trúc thư mục phần mềm"))
    parts.append(w_p("Thư mục cài đặt gốc duy nhất trên Windows (không cần quyền Administrator):"))
    parts.append(callout([
        "C:\\Tool\\PhoneBoxRazer\\",
        "├── PhoneBoxRazer.exe          (App quản lý trung tâm — Start Menu shortcut)",
        "├── install.cmd                (Cài đặt / Sửa chữa shortcuts, Startup, Installed Apps)",
        "├── uninstall.cmd              (Gỡ cài đặt sạch toàn bộ hệ thống)",
        "├── src\\",
        "│   ├── agent\\                 (PhoneBoxAgent.exe + các DLL chạy nền)",
        "│   ├── hub\\                   (PhoneBoxHub.exe + PhoneBoxHub.cs — native, không Node.js)",
        "│   └── manager\\               (Mã nguồn GUI, app.ico, setup-suite.ps1, build-docx.py)",
        "├── libre\\                     (LibreHardwareMonitor v0.9.6 portable + config cổng 8085)",
        "├── extension\\                 (Extension PhoneBox Multi-Tab Media Hub v2.1.0)",
        "├── apk\\",
        "│   ├── PhoneBoxRazer-A21s.apk (File cài đặt Android đã build sẵn)",
        "│   └── custom-patch\\          (Bản lưu 7 file code tùy biến giao diện & Kotlin)",
        "├── config\\config.backup.json  (Bản sao lưu cấu hình chuẩn đang hoạt động)",
        "└── docs\\Huong_Dan_PhoneBox_Razer.docx",
    ]))
    parts.append(w_p(
        "Lưu ý: File cấu hình sống mà PhoneBoxAgent đọc luôn nằm ở %APPDATA%\\PhoneBox\\config.json "
        "(theo đúng chuẩn Windows). Bạn có thể sao lưu/khôi phục 1 chạm ngay trong PhoneBoxRazer.exe.",
        italic=True, color="405746"
    ))

    # Chapter 3
    parts.append(h1("3. Sử dụng PhoneBox Razer Control Center"))
    parts.append(w_p(
        "Mở Start Menu → tìm thư mục PhoneBox Razer → chọn PhoneBox Razer. "
        "Cửa sổ điều khiển trung tâm hiển thị đèn trạng thái trực tiếp mỗi 2,5 giây cho 4 thành phần: "
        "Agent (8765), Media Hub (8769), LHM (8085) và kết nối A21s USB."
    ))
    parts.append(table(
        ["Nhóm chức năng", "Nút bấm / Tùy chọn", "Tác dụng"],
        [
            ["Điều khiển dịch vụ", "Khởi động tất cả", "Bật Agent, Media Hub (+ lock-watch) và mở LibreHardwareMonitor nếu cổng 8085 chưa chạy."],
            ["Điều khiển dịch vụ", "Khởi động lại / Dừng", "Khởi động lại hoặc dừng sạch Agent, Media Hub và lock-watch."],
            ["Điều khiển dịch vụ", "Mở Web PhoneBox", "Mở trang cấu hình gốc http://127.0.0.1:8765 trên trình duyệt để chỉnh bố cục widget."],
            ["Tinh chỉnh nhanh", "Tự khởi động cùng Windows", "Bật/tắt chạy ngầm Agent và Media Hub mỗi khi đăng nhập Windows."],
            ["Tinh chỉnh nhanh", "Lịch Night Mode theo giờ", "Mặc định TẮT để khi làm việc khuya A21s luôn hiện thông số, chỉ tối khi khóa máy Win + L."],
            ["Tinh chỉnh nhanh", "Test khóa 4s", "Thử ngay màn hình đồng hồ đen + thời tiết trong 4 giây mà không cần khóa laptop."],
            ["Tinh chỉnh nhanh", "Sao lưu / Khôi phục", "Đồng bộ qua lại giữa %APPDATA%\\PhoneBox\\config.json và config\\config.backup.json."],
            ["Module & Cài đặt", "Mở & Copy đường dẫn Extension", "Copy sẵn đường dẫn thư mục extension vào Clipboard và mở Explorer để cài vào trình duyệt."],
            ["Module & Cài đặt", "Cài / Cập nhật APK lên A21s", "Tự gọi adb install -r apk\\PhoneBoxRazer-A21s.apk lên điện thoại đang cắm USB."],
            ["Module & Cài đặt", "Tạo shortcut Desktop", "Tạo biểu tượng PhoneBox Razer ngoài màn hình nền (tùy chọn)."],
            ["Module & Cài đặt", "Sửa / Cài lại (Repair)", "Đăng ký lại toàn bộ shortcut Start Menu, Startup và mục Installed Apps."],
            ["Module & Cài đặt", "Gỡ cài đặt", "Chạy uninstall.cmd (cho phép chọn giữ config.json và tùy chọn gỡ APK trên A21s)."],
        ],
        [2000, 2900, 4738]
    ))

    # Chapter 4
    parts.append(h1("4. Cài đặt Extension đa trình duyệt (v2.1.0)"))
    parts.append(w_p(
        "Chỉ cần dùng đúng một thư mục extension duy nhất cho mọi trình duyệt nhân Chromium: "
        "Microsoft Edge, Google Chrome, Cốc Cốc, Brave, Opera, Vivaldi."
    ))
    parts.append(callout([
        r"Đường dẫn Extension: C:\Tool\PhoneBoxRazer\extension"
    ]))
    parts.append(bullet("Bước 1 — Dọn bản cũ (nếu trước đây cài ở scratch): ", "Mở edge://extensions → bấm Remove (Gỡ) ở extension cũ đã mất đường dẫn."))
    parts.append(bullet("Bước 2 — Bật chế độ nhà phát triển: ", "Mở edge://extensions (hoặc chrome://extensions, coccoc://extensions, brave://extensions) → gạt bật Developer mode."))
    parts.append(bullet("Bước 3 — Tải thư mục extension: ", "Bấm Load unpacked (Tải tiện ích đã giải nén) → dán đường dẫn ở trên (hoặc bấm nút 'Mở & Copy đường dẫn Extension' trong Control Center) → Select Folder."))
    parts.append(bullet("Bước 4 — Hoàn tất: ", "Mở song song nhiều tab hoặc nhiều cửa sổ YouTube/nhạc, Extension sẽ tự nhận diện và đồng bộ sang A21s ngay lập tức (không cần refresh tab)."))
    parts.append(w_p(
        "Mẹo: Bản v2.1.0 đọc/ghi trực tiếp qua API movie_player.getVolume() / setVolume() của YouTube nên khắc phục "
        "triệt để lỗi Loudness Normalization (tỉ lệ 1:2 trên các bài nhạc/remix). Kéo trên điện thoại đến 100% sẽ khớp đúng 100% trên YouTube.",
        italic=True, color="0F511A"
    ))

    # Chapter 5
    parts.append(h1("5. Hướng dẫn sử dụng giao diện Razer Chroma trên A21s"))
    parts.append(bullet("Tự động xoay dọc / ngang: ", "Đặt đứng hiển thị layout 6×12 tối ưu một tay; xoay ngang điện thoại tự chuyển sang giao diện ngang."))
    parts.append(bullet("Thời tiết tự động theo vị trí: ", "Sử dụng GPS/Network Location của Android để tự cập nhật địa phương hiện tại (ví dụ: TP. Hồ Chí Minh)."))
    parts.append(bullet("Cụm CPU / DGPU / IGPU / Mạng: ", "Tự rút gọn tên model nổi bật (i7-13620H, RTX 4050 Laptop, UHD), hiển thị nhiệt độ (°C) và công suất thực chính xác tới 1 chữ số thập phân (VD: 5.2/12.8 W, 0.2/12.8 W)."))
    parts.append(bullet("Bộ nhớ, VRAM & Thời gian hoạt động: ", "Hiển thị UP HH:MM:SS theo giây thực, RAM & VRAM kèm %. Chạm vào dòng VRAM để nhảy nhanh sang trang System chi tiết."))
    parts.append(bullet("Tương tác ổ đĩa (C:, D:, E:, F:): ", "Tự đổi màu cảnh báo (vàng cam khi ≥75%, đỏ khi ≥90%). Chạm nhanh mở đúng ổ đĩa trong Windows Explorer; nhấn giữ mở bảng chi tiết dung lượng trống + nút mở Cài đặt lưu trữ."))
    parts.append(bullet("Media đa tab & lọc overlay rác: ", "Bấm nút góc phải (VD: EDGE · 1/2 ▾) để mở danh sách NGUỒN PHÁT liệt kê từng tab/cửa sổ và app Windows (tự lọc bỏ Microsoft.XboxGamingOverlay / Game Bar, Snipping Tool, NVIDIA Overlay và phiên rỗng đang dừng). Bấm ↗ để đưa đúng cửa sổ tab lên màn hình; vuốt ngang trên ảnh bìa để đổi nhanh nguồn."))
    parts.append(bullet("Âm lượng 2 nấc (TAB ↔ EDGE/APP): ", "Chạm vào ô nhãn cạnh thanh loa để đổi qua lại giữa TAB XX (màu xanh lá — chỉnh riêng 1 tab đang chọn) và EDGE XX / APP XX (màu xanh cyan — chỉnh riêng trình duyệt trong Windows Volume Mixer)."))
    parts.append(bullet("Màn hình khóa đồng hồ đen (Win + L / Tắt màn hình): ", "Khi làm việc luôn giữ màn hình thông số. Khi ấn Win + L, máy Sleep/tự khóa, hoặc Windows tự tắt toàn bộ màn hình (GUID_CONSOLE_DISPLAY_STATE — an toàn cho setup 2+ màn hình, không nhầm khi tắt 1 màn phụ), A21s tự chuyển sang đồng hồ đen Razer xanh lá kèm ngày tháng và dòng thời tiết gọn đẹp (VD: 26° · Trời quang · TP. Hồ Chí Minh). Mở khóa hoặc bật sáng màn hình sẽ quay lại giao diện thông số ngay."))

    # Chapter 6
    parts.append(h1("6. Cài đặt mới, Sửa chữa & Gỡ cài đặt hoàn toàn"))
    parts.append(h2("6.1. Cài đặt lại hoặc cài sang máy mới từ GitHub"))
    parts.append(w_p("Toàn bộ bản lưu trữ sạch được giữ tại: https://github.com/Shinano-2112/Phone-Box--monitor-ui. Khi muốn cài lại hoặc đổi máy, chỉ cần tải về (Code → Download ZIP hoặc git clone) rồi chạy install.cmd — script sẽ tự động tải PhoneBoxAgent.exe và LibreHardwareMonitor bản tối ưu, khởi tạo config.json từ mẫu Razer và đăng ký đầy đủ shortcuts."))
    parts.append(h2("6.2. Khởi động lại máy tính & nhận diện icon khay hệ thống"))
    parts.append(bullet("Không cần setup lại: ", "PhoneBoxAgent.exe và PhoneBoxHub.exe đã tự khởi động cùng Windows; Extension tự lưu trong trình duyệt."))
    parts.append(bullet("Tự chạy LibreHardwareMonitor (tùy chọn 1 lần): ", "Mở LibreHardwareMonitor từ khay hệ thống → menu Options → tích Run On Windows Startup để nhiệt độ & điện năng W tự có sau mỗi lần bật máy."))
    parts.append(bullet("Nhận diện icon khay hệ thống: ", "Biểu tượng màn hình có 3 cột xanh-tím-vàng là PhoneBoxAgent — KHÔNG nên Exit khi đang dùng A21s (chỉ Exit nếu bạn muốn ngắt kết nối hẳn). Icon con chip / bo mạch là LibreHardwareMonitor."))
    parts.append(h2("6.3. Gỡ cài đặt sạch (như phần mềm Windows chuẩn)"))
    parts.append(bullet("Cách 1 (Settings): ", "Vào Windows Settings → Apps → Installed apps → tìm PhoneBox Razer Control Suite → Uninstall."))
    parts.append(bullet("Cách 2 (Control Center): ", "Mở PhoneBoxRazer.exe → bấm nút đỏ 'Gỡ cài đặt'."))
    parts.append(bullet("Cách 3 (Trực tiếp): ", "Chạy file uninstall.cmd trong thư mục gốc. Trình gỡ sẽ hỏi xác nhận, tùy chọn giữ lại config.json và tùy chọn gỡ APK khỏi A21s qua ADB."))
    parts.append(w_p("Lưu ý: Khi gỡ trên PC, hãy tự bấm Remove extension trong các trình duyệt (do trình duyệt bảo mật không cho ứng dụng ngoài tự xóa extension).", italic=True, color="405746"))

    # Chapter 7
    parts.append(h1("7. Khắc phục sự cố thường gặp"))
    parts.append(table(
        ["Hiện tượng", "Nguyên nhân", "Cách xử lý nhanh"],
        [
            ["CPU/IGPU mất nhiệt độ hoặc hiện 0.0 W", "LibreHardwareMonitor chưa chạy hoặc chưa bật Remote Web Server cổng 8085.", "Mở Start Menu → PhoneBox Razer → LibreHardwareMonitor và đồng ý UAC (hoặc bấm Khởi động tất cả)."],
            ["Mở 2 tab Edge nhưng chỉ thấy 1 nguồn", "Extension v2.1.0 chưa được nạp hoặc Media Hub (8769) chưa bật.", "Kiểm tra đèn Media Hub xanh trong PhoneBoxRazer.exe; vào edge://extensions kiểm tra bản v2.1.0 đang bật."],
            ["Âm lượng YouTube nhạc bị lệch 1:2", "Đang dùng extension bản cũ (< v2.1.0) đọc trực tiếp <video>.volume.", "Gỡ extension cũ và Load unpacked lại từ PhoneBoxRazer\\extension (v2.1.0)."],
            ["Khóa Win + L không đổi sang đồng hồ đen", "PhoneBoxHub.exe bị dừng hoặc chưa kết nối Agent.", "Bấm 'Khởi động lại' trong PhoneBoxRazer.exe; bấm 'Test khóa 4s' để xác minh."],
            ["A21s không kết nối USB", "Chưa cắm cáp dữ liệu hoặc chưa bật USB Debugging.", "Cắm lại cáp, kiểm tra đèn A21s USB trong PhoneBoxRazer.exe hiện OK; rút cắm lại nếu ADB treo."],
            ["Điện thoại tự tối sau 15 giây ban đêm", "Tùy chọn Night Mode theo giờ đang bật.", "Mở PhoneBoxRazer.exe → bỏ tích 'Bật lịch Night Mode theo giờ'."],
            ["Thông báo 'Có bản mới' hoặc mất quota Antigravity", "Bản gốc PhoneBox trên GitHub ra mắt phiên bản mới (gây lỗi đọc quota Antigravity trên Agent v0.11.8).", "Đã khóa auto-update về tag v0.11.8 và nâng riêng PC PhoneBoxAgent.exe lên v0.12.0 (KHÔNG cài đè APK gốc lên A21s)."],
            ["Còn thư mục LibreHardwareMonitor cũ", "Tiến trình LHM cũ (chạy quyền Admin) vẫn đang giữ file DLL.", "Thoát LHM ở khay hệ thống hoặc khởi động lại Windows, sau đó xóa %LOCALAPPDATA%\\LibreHardwareMonitor."],
        ],
        [2700, 3000, 3938]
    ))

    parts.append(h1("8. Ghi công, Giấy phép & Miễn trừ"))
    parts.append(bullet("PhoneBox gốc (MIT License): ", "https://github.com/ersinkoc/phonebox — Copyright (c) 2026 Ersin KOÇ. Nền tảng cho PhoneBoxAgent và ứng dụng Android tùy biến."))
    parts.append(bullet("LibreHardwareMonitor (MPL-2.0): ", "https://github.com/LibreHardwareMonitor/LibreHardwareMonitor. Binary được tải trực tiếp từ GitHub chính thức qua download-deps.ps1."))
    parts.append(bullet("Giấy phép & phần tùy biến: ", "Phát hành theo MIT License (xem file LICENSE ở thư mục gốc)."))
    parts.append(bullet("Miễn trừ nhãn hiệu: ", "Razer và Razer Chroma là nhãn hiệu đã đăng ký của Razer Inc. Dự án cá nhân phi thương mại chỉ lấy cảm hứng phối màu xanh neon, không sử dụng logo Razer và không liên kết với Razer Inc."))

    parts.append(w_p(
        "Chúc bạn có góc setup gaming gọn gàng, đẹp mắt và mượt mà cùng PhoneBox Razer Control Suite!",
        bold=True, italic=True, size=19, color="0F511A", space_before=160, space_after=40, align="center"
    ))
    return ''.join(parts)


CONTENT_TYPES_XML = '''<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
  <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
  <Default Extension="xml" ContentType="application/xml"/>
  <Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>
  <Override PartName="/word/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml"/>
  <Override PartName="/docProps/core.xml" ContentType="application/vnd.openxmlformats-package.core-properties+xml"/>
  <Override PartName="/docProps/app.xml" ContentType="application/vnd.openxmlformats-officedocument.extended-properties+xml"/>
</Types>'''

RELS_XML = '''<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/>
  <Relationship Id="rId2" Type="http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties" Target="docProps/core.xml"/>
  <Relationship Id="rId3" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/extended-properties" Target="docProps/app.xml"/>
</Relationships>'''

DOC_RELS_XML = '''<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>
</Relationships>'''

STYLES_XML = '''<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
  <w:docDefaults>
    <w:rPrDefault>
      <w:rPr>
        <w:rFonts w:ascii="Segoe UI" w:hAnsi="Segoe UI" w:cs="Segoe UI"/>
        <w:sz w:val="20"/>
        <w:szCs w:val="20"/>
        <w:color w:val="222D25"/>
      </w:rPr>
    </w:rPrDefault>
  </w:docDefaults>
  <w:style w:type="paragraph" w:default="1" w:styleId="Normal">
    <w:name w:val="Normal"/>
  </w:style>
</w:styles>'''

created_iso = datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
CORE_XML = f'''<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<cp:coreProperties xmlns:cp="http://schemas.openxmlformats.org/package/2006/metadata/core-properties"
  xmlns:dc="http://purl.org/dc/elements/1.1/"
  xmlns:dcterms="http://purl.org/dc/terms/"
  xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
  <dc:title>Hướng dẫn sử dụng PhoneBox Razer Control Suite v2.1.3</dc:title>
  <dc:creator>PhoneBox Razer Custom</dc:creator>
  <dcterms:created xsi:type="dcterms:W3CDTF">{created_iso}</dcterms:created>
  <dcterms:modified xsi:type="dcterms:W3CDTF">{created_iso}</dcterms:modified>
</cp:coreProperties>'''

APP_XML = '''<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<Properties xmlns="http://schemas.openxmlformats.org/officeDocument/2006/extended-properties">
  <Application>PhoneBox Razer Doc Builder</Application>
</Properties>'''

DOCUMENT_XML = (
    '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
    '<w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">'
    '<w:body>'
    + build_body()
    + '<w:sectPr>'
      '<w:pgSz w:w="11906" w:h="16838"/>'
      '<w:pgMar w:top="850" w:right="1134" w:bottom="850" w:left="1134" w:header="400" w:footer="400" w:gutter="0"/>'
      '</w:sectPr>'
    + '</w:body></w:document>'
)

members = {
    "[Content_Types].xml": CONTENT_TYPES_XML,
    "_rels/.rels": RELS_XML,
    "word/_rels/document.xml.rels": DOC_RELS_XML,
    "word/styles.xml": STYLES_XML,
    "word/document.xml": DOCUMENT_XML,
    "docProps/core.xml": CORE_XML,
    "docProps/app.xml": APP_XML,
}

# Validate every XML member before writing archive
for name, content in members.items():
    ET.fromstring(content.encode("utf-8"))

with zipfile.ZipFile(OUT_PATH, "w", compression=zipfile.ZIP_DEFLATED) as zf:
    for name, content in members.items():
        zf.writestr(name, content.encode("utf-8"))

# Re-read and verify archive integrity
with zipfile.ZipFile(OUT_PATH, "r") as zf:
    bad = zf.testzip()
    assert bad is None, f"Corrupt zip entry: {bad}"
    for name in zf.namelist():
        ET.fromstring(zf.read(name))

print(f"DOCX_OK: {OUT_PATH} ({OUT_PATH.stat().st_size} bytes)")
