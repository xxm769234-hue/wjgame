param([string]$Path)
$full = (Resolve-Path -LiteralPath $Path).ProviderPath
$x = New-Object -ComObject Excel.Application
$x.Visible = $false
$x.DisplayAlerts = $false
try {
  $wb = $x.Workbooks.Open($full)
  $x.CalculateFull()
  $wb.Save()
  $wb.Close($false)
  "recalculated $full"
} finally { $x.Quit(); [void][System.Runtime.InteropServices.Marshal]::ReleaseComObject($x) }
