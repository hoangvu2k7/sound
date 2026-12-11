# SoundDesk

SoundDesk là bảng điều khiển âm thanh cho Windows, phù hợp với loa cắm jack 3.5 mm. Ứng dụng chỉnh âm lượng và balance trái/phải trực tiếp qua Windows Core Audio; bass, mid, treble và mono dùng Equalizer APO để áp dụng cho âm thanh toàn hệ thống.

## Tính năng

- Âm lượng, tắt tiếng và balance trái/phải.
- Sáu mẫu có sẵn: Cân bằng, Nghe nhạc, Bass dày, Rõ giọng, Phim và Nghe đêm.
- Chế độ tự chỉnh Bass, Mid/Giọng và Treble từ -12 đến +12 dB.
- Lưu mẫu riêng, thử loa trái/phải, trộn mono và đặt lại mặc định.
- Tự lưu thiết lập trong `%APPDATA%\SoundDesk\settings.json`.

## Yêu cầu

- Windows 10 hoặc Windows 11.
- PowerShell 5.1 trở lên và .NET Desktop Runtime có sẵn trong Windows.
- Loa jack 3.5 mm phải xuất hiện là thiết bị phát mặc định của Windows.
- **Equalizer APO** (tùy chọn nhưng cần để bass/mid/treble tác động lên mọi ứng dụng). Âm lượng và balance vẫn dùng được khi chưa cài APO.

## Chạy thử

1. Tải toàn bộ repository về máy.
2. Cài Equalizer APO từ trang chính thức của dự án nếu muốn dùng EQ toàn hệ thống.
3. Trong lúc cài APO, chọn đúng thiết bị loa 3.5 mm (thường có tên `Speakers` hoặc `Realtek Audio`). Khởi động lại nếu trình cài đặt yêu cầu.
4. Mở `Run-SoundDesk.bat`.

Nếu APO không nằm ở thư mục cài đặt mặc định hoặc SoundDesk không ghi được cấu hình, mở `Run-SoundDesk.bat` bằng **Run as administrator**. SoundDesk chỉ sửa phần cấu hình có đánh dấu riêng và tạo bản sao lưu `SoundDesk.backup.txt` trước lần sửa đầu tiên.

## Kiểm tra đầu ra âm thanh

Chạy lệnh sau trong PowerShell tại thư mục dự án:

```powershell
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File .\SoundDesk.ps1 -ProbeAudio
```

Lệnh này in ra số kênh, âm lượng và trạng thái tắt tiếng của thiết bị phát mặc định.

## Đưa lên GitHub

Tạo một repository mới trên GitHub, sau đó chạy trong thư mục này:

```powershell
git init
git add SoundDesk.ps1 Run-SoundDesk.bat README.md LICENSE .gitignore
git commit -m "Initial SoundDesk release"
git branch -M main
git remote add origin https://github.com/USERNAME/SoundDesk.git
git push -u origin main
```

Thay `USERNAME/SoundDesk` bằng repository của bạn. Khi muốn cho mọi người tải dễ hơn, tạo **GitHub Release** và đính kèm file ZIP gồm `SoundDesk.ps1`, `Run-SoundDesk.bat`, `README.md` và `LICENSE`.

## Lưu ý

Jack 3.5 mm không tự cung cấp API EQ riêng; Windows xem nó là một audio endpoint. Một số ứng dụng dùng exclusive mode có thể bỏ qua APO. Tăng bass quá mạnh có thể gây rè, vì vậy SoundDesk tự hạ preamp theo mức boost lớn nhất.
