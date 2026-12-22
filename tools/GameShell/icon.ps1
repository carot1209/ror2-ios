# Gắn icon cho app: cắt ô vuông giữa ảnh rồi ghi đè mọi icon Unity xuất ra trong AppIcon.appiconset.
# Chạy sau khi Unity xuất project Xcode, trước khi nén xcode.zip.
# Ảnh gốc là hình của game: chỉ nằm ở data\ (không lên repo mở). Dựa trên 07_icon.ps1 của Valheim.
# Gọi: powershell -ExecutionPolicy Bypass -File tools\GameShell\icon.ps1
#      [-Anh C:\port\Risk of Rain 2\data\icon_goc.jpg] [-Xcode C:\port\Risk of Rain 2\data\spike\GameShell\Build\ios]
param(
    [string]$Anh   = "C:\port\Risk of Rain 2\data\icon_goc.jpg",
    [string]$Xcode = "C:\port\Risk of Rain 2\data\spike\GameShell\Build\ios"
)
$ErrorActionPreference = "Stop"
$IconSet = Join-Path $Xcode "Unity-iPhone\Images.xcassets\AppIcon.appiconset"
if (-not (Test-Path "$IconSet\Contents.json")) { throw "Không thấy $IconSet\Contents.json" }
Add-Type -AssemblyName PresentationCore, WindowsBase
$f = [IO.File]::OpenRead($Anh)
$src = [Windows.Media.Imaging.BitmapDecoder]::Create($f, 'PreservePixelFormat', 'OnLoad').Frames[0]
$f.Close()
$s = [math]::Min($src.PixelWidth, $src.PixelHeight)
$rect = New-Object Windows.Int32Rect ([int](($src.PixelWidth - $s) / 2)), ([int](($src.PixelHeight - $s) / 2)), $s, $s
$crop = New-Object Windows.Media.Imaging.CroppedBitmap $src, $rect

$images = (Get-Content "$IconSet\Contents.json" -Raw | ConvertFrom-Json).images
$n = 0
foreach ($i in $images) {
    if (-not $i.filename) { continue }
    $px = [int]([double]($i.size -split 'x')[0] * [int]($i.scale -replace 'x', ''))
    $v = New-Object Windows.Media.DrawingVisual
    [Windows.Media.RenderOptions]::SetBitmapScalingMode($v, 'HighQuality')
    $dc = $v.RenderOpen()
    $dc.DrawImage($crop, (New-Object Windows.Rect 0, 0, $px, $px))
    $dc.Close()
    $r = New-Object Windows.Media.Imaging.RenderTargetBitmap $px, $px, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
    $r.Render($v)
    # Icon iOS không được có kênh trong suốt
    $rgb = New-Object Windows.Media.Imaging.FormatConvertedBitmap $r, ([Windows.Media.PixelFormats]::Bgr24), $null, 0
    $e = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $e.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($rgb))
    $o = [IO.File]::Create("$IconSet\$($i.filename)")
    $e.Save($o); $o.Close()
    $n++
}
if ($n -eq 0) { throw "Không ghi được icon nào" }
Write-Host "Da thay $n icon (cat $s x $s)"
