# Uygulama kaynaklarını testlerle birlikte derler ve çalıştırır. Başarısız denetim varsa çıkış kodu 1 olur.
# Güncelleme denetimini gerçek GitHub sorgusuyla da sınamak için: .\test.ps1 -Ag
param([switch]$Ag)
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$out = Join-Path $PSScriptRoot 'obj\tests'
$null = New-Item -Path $out -ItemType Directory -Force
$sources = 'Studio.cs', 'Documents.cs', 'LocalPdf.cs', 'ExcelLayout.cs', 'WordLayout.cs', 'PdfLayout.cs', 'HelpCenter.cs', 'Vault.cs', 'Export.cs', 'Ledger.cs', 'Csv.cs', 'tests\Tests.cs' | ForEach-Object { Join-Path $PSScriptRoot $_ }
$references = 'System.Xml.Linq.dll', 'System.IO.Compression.dll', 'System.IO.Compression.FileSystem.dll', 'System.Drawing.dll', 'System.Security.dll', 'System.Xaml.dll', 'System.Web.Extensions.dll', 'WPF\PresentationCore.dll', 'WPF\PresentationFramework.dll', 'WPF\WindowsBase.dll' | ForEach-Object { '/r:' + (Join-Path $framework $_) }
$exe = Join-Path $out 'Tests.exe'
& (Join-Path $framework 'csc.exe') /nologo /codepage:65001 /platform:x64 /target:exe /main:Tests "/out:$exe" "/resource:$(Join-Path $PSScriptRoot 'Workspace.xaml'),Workspace.xaml" "/resource:$(Join-Path $PSScriptRoot 'TaxLabs.png'),TaxLabs.png" @references @sources
if ($LASTEXITCODE -ne 0) { throw 'Test derlemesi tamamlanamadi.' }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'vendor\pdfium.dll') -Destination $out -Force
$work = Join-Path $out 'work'
if (Test-Path $work) { Remove-Item -LiteralPath $work -Recurse -Force }
$arguments = @($work)
if ($Ag) { $arguments += '--ag' }
& $exe @arguments
if ($LASTEXITCODE -ne 0) { throw 'Testler basarisiz.' }
