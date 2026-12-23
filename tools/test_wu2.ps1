$session = New-Object -ComObject Microsoft.Update.Session
$searcher = $session.CreateUpdateSearcher()
$r = $searcher.Search("IsInstalled=0")
Write-Output ("Total=" + $r.Updates.Count)
foreach ($u in $r.Updates) {
  Write-Output ("Type=[" + $u.Type + "] Driver=" + $u.IsDriver + " :: " + $u.Title)
}
