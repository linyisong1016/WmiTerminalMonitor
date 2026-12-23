$ErrorActionPreference = 'Continue'
$session = New-Object -ComObject Microsoft.Update.Session
$searcher = $session.CreateUpdateSearcher()
$queries = @(
  "IsInstalled=0",
  "IsAssigned=1 and IsHidden=0 and IsInstalled=0",
  "IsAssigned=1 and IsHidden=0 and IsInstalled=0 and IsDriver=1",
  "IsDriver=1 and IsInstalled=0"
)
foreach ($q in $queries) {
  try {
    $r = $searcher.Search($q)
    Write-Output ("OK   [" + $q + "] => " + $r.Updates.Count)
  } catch {
    Write-Output ("FAIL [" + $q + "] => " + $_.Exception.Message)
  }
}
