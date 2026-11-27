param(
    [Parameter(Mandatory)][string]$Source,
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][string]$Version
)

$ErrorActionPreference = 'Stop'
$history = [IO.File]::ReadAllText($Source).Replace("`r`n", "`n")
$headings = [regex]::Matches($history, '(?m)^## (\d+\.\d+\.\d+)[ \t]*$')
if ($headings.Count -eq 0 -or $headings[0].Groups[1].Value -ne $Version) {
    throw "Expected the first release heading in $Source to be ## $Version."
}

$header = "# Changelog`n`n"
$footer = "`n`n[Full changelog on GitHub](https://github.com/sighsorry1029/InventorySlots/blob/main/Thunderstore/CHANGELOG.md)`n"
$start = $headings[0].Index
# Keep up to three complete releases within Ymir's 50,000-character limit.
for ($count = [Math]::Min(3, $headings.Count); $count -ge 1; $count--) {
    $end = if ($count -lt $headings.Count) { $headings[$count].Index } else { $history.Length }
    $notes = $header + $history.Substring($start, $end - $start).TrimEnd() + $footer
    if ($notes.Length -le 50000) {
        [IO.File]::WriteAllText($Destination, $notes, [Text.UTF8Encoding]::new($false))
        return
    }
}
throw "The $Version release notes alone exceed the 50,000-character store limit. Shorten that entry before packaging."
