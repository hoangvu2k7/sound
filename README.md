# SoundDesk

SoundDesk là app Windows portable để chỉnh âm lượng, balance trái/phải và EQ cho loa jack 3.5 mm. Tải `SoundDesk.exe` hoặc tải ZIP của repository, giải nén rồi mở app; không cần cài .NET SDK.

## Tải và chạy

1. Mở repository, bấm **Code → Download ZIP**, rồi giải nén; hoặc tải riêng `SoundDesk.exe`.
2. Mở `SoundDesk.exe`.
3. Âm lượng và balance điều khiển thiết bị phát mặc định của Windows.

SoundDesk dùng Equalizer APO để chỉnh Bass, Mid, Treble và các mẫu âm thanh trên toàn hệ thống. Cài Equalizer APO từ [trang dự án](https://sourceforge.net/projects/equalizerapo/), chọn thiết bị loa jack 3.5 mm trong bước cấu hình (thường tên `Speakers` hoặc `Realtek Audio`), rồi khởi động lại nếu được yêu cầu. Mở lại SoundDesk để dùng EQ. Nếu app báo không ghi được cấu hình, chọn **Mở SoundDesk bằng quyền quản trị** trong tab **Tự chỉnh**.

Khi chưa cài Equalizer APO, SoundDesk vẫn chỉnh được âm lượng và balance; app sẽ tắt các nút EQ và báo cách bật.

## Tính năng

- Âm lượng, tắt tiếng và balance trái/phải.
- Mẫu Cân bằng, Nghe nhạc, Bass dày, Rõ giọng, Phim và Nghe đêm.
- Tự chỉnh Bass, Mid/Giọng và Treble từ -12 đến +12 dB.
- Lưu mẫu riêng, thử loa trái/phải, mono và đặt lại mặc định.
- Tự nhớ thiết lập trong `%APPDATA%\SoundDesk\settings.xml`.

## Dựng từ mã nguồn

Trên Windows có .NET Framework Compiler, chạy `Build-SoundDesk.bat`. Đầu ra là `SoundDesk.exe`. Người dùng app không cần compiler hoặc SDK.

## Lưu ý

Jack 3.5 mm tự nó không xử lý EQ; Windows xem loa là một thiết bị phát. Một số ứng dụng dùng chế độ phát độc quyền có thể bỏ qua Equalizer APO. SoundDesk tự giảm preamp để hạn chế rè khi tăng EQ.
