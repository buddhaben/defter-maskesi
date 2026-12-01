$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$release = Join-Path $PSScriptRoot 'bin'
$null = New-Item -Path $release -ItemType Directory -Force
$sources = 'Studio.cs', 'Documents.cs', 'LocalPdf.cs', 'ExcelLayout.cs', 'WordLayout.cs', 'PdfLayout.cs', 'HelpCenter.cs', 'Vault.cs', 'Export.cs', 'Ledger.cs', 'Csv.cs' | ForEach-Object { Join-Path $PSScriptRoot $_ }
$references = 'System.Xml.Linq.dll', 'System.IO.Compression.dll', 'System.IO.Compression.FileSystem.dll', 'System.Drawing.dll', 'System.Security.dll', 'System.Xaml.dll', 'System.Web.Extensions.dll', 'WPF\PresentationCore.dll', 'WPF\PresentationFramework.dll', 'WPF\WindowsBase.dll' | ForEach-Object { '/r:' + (Join-Path $framework $_) }
$layout = Join-Path $PSScriptRoot 'Workspace.xaml'
$logo = Join-Path $PSScriptRoot 'TaxLabs.png'
$icon = Join-Path $PSScriptRoot 'TaxLabs.ico'
$app = Join-Path $release 'DefterMaskesi.exe'
& $compiler /nologo /codepage:65001 /optimize+ /platform:x64 /target:winexe "/out:$app" "/win32icon:$icon" "/resource:$layout,Workspace.xaml" "/resource:$logo,TaxLabs.png" @references @sources
if ($LASTEXITCODE -ne 0) { throw 'Derleme tamamlanamadi.' }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'vendor\pdfium.dll') -Destination $release -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'LICENSE') -Destination $release -Force
$notices = Join-Path $release 'PDFium-licenses'
$null = New-Item -ItemType Directory -Path $notices -Force
Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'vendor\PDFium-licenses') -File | Copy-Item -Destination $notices -Force
Write-Output $app
