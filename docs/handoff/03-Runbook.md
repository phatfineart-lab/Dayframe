# Runbook · Kiểm tra lại trong bản sao riêng

Cần Windows với phiên desktop và .NET 8 SDK có hỗ trợ WPF. Dùng PowerShell tại thư mục gốc của một checkout sạch, giữ Import-DayframePhoto.ps1 tại đây. DayframeSmoke tạo thư viện tạm và desktop riêng. Không cấp khóa API hay dữ liệu người dùng.

```powershell
$ErrorActionPreference = 'Stop'
if (!(Test-Path -LiteralPath .\Import-DayframePhoto.ps1)) { throw 'Missing helper' }
$out = Join-Path $env:TEMP ('DayframeReview-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $out | Out-Null
dotnet build source/DayframeSmoke/DayframeSmoke.csproj -c Release
if ($LASTEXITCODE) { throw 'Build failed' }
$exe = Resolve-Path '.\source\DayframeSmoke\bin\Release\net8.0-windows\DayframeSmoke.exe'
foreach ($suite in 'default','visual','gallery','timer-alarm') {
    $parameters = @()
    if ($suite -ne 'default') { $parameters = @("--$suite", (Join-Path $out $suite)) }
    & $exe @parameters 2>&1 | Tee-Object (Join-Path $out "$suite.log")
    if ($LASTEXITCODE) { throw "Failed $suite" }
}
Write-Output $out
```

Nếu desktop riêng không khởi tạo được, dừng phần kiểm thử UI và báo lỗi. Không có đường lui sang desktop làm việc. Không bật âm thanh, hotkey thật hoặc balloon thật. Dùng hướng dẫn trong [README](../../README.md) khi tên, thư mục đích hoặc cấu hình project thay đổi.

## Bằng chứng kèm theo

Xem [kết quả và mã thăm dò](evidence/Probe.md) cùng [ảnh chụp Phase 6](evidence). Mã này dùng để tái hiện lỗi riêng, không thay cho test hồi quy.

Để tái hiện riêng, chỉ dùng một **bản sao disposable thứ hai** của mã Phase 6. Chép khối C# từ [Probe.md](evidence/Probe.md) thành Extra.cs trong source/DayframeSmoke và trong VisualReview.Run của bản sao thay duy nhất lời gọi `await CheckGallery(window, live, store, output, background)` trong nhánh galleryOnly bằng `await Probe(window, store, output)`. Build lại bản sao đó rồi chạy riêng --gallery với đường dẫn output tuyệt đối bằng DayframeSmoke. Nhánh tạm này kiểm tra hai lỗi, không tính là bộ Gallery chính. Không chép thay đổi đó về source. Trong bản sửa chính, bổ sung assertion tốt hơn vào Phase6Checks.Ui và bảo toàn Gallery.

Kiểm tra mới sau sửa phải đọc lại reminder đã lưu, không chỉ nhìn thông báo thành công. Khi nhập giờ sai, mong đợi không mở editor. Khi lỗi ghi, không có bản ghi mới. Khi thử lại, đúng một bản ghi với 123000, ghi chú, giờ cùng tất cả thiết lập ban đầu. Kiểm tra cả sau restart và trường hợp hủy.
