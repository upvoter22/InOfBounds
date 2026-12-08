<#
.SYNOPSIS
  Checks every byte signature the plugin uses against the installed game.

.DESCRIPTION
  Reads the `const string ...Sig = "..."` constants straight from Features/*.cs (so the
  list can never drift from the code), scans the .text section of ffxiv_dx11.exe and
  prints the match count and RVA for each. Every signature must match exactly once.
  The game files are only read, never modified.

  Exit code: 0 when all signatures match exactly once, 1 otherwise.

.EXAMPLE
  powershell -File tools\sigcheck.ps1
  powershell -File tools\sigcheck.ps1 -GamePath "D:\Games\FINAL FANTASY XIV - A Realm Reborn"
#>
param(
    # Folder that contains game\ffxiv_dx11.exe. Defaults to XIVLauncher's GamePath setting.
    [string]$GamePath
)

$ErrorActionPreference = 'Stop'

if (-not ('SigCheckScanner' -as [type])) {
    Add-Type -TypeDefinition @'
public static class SigCheckScanner {
    public static System.Collections.Generic.List<long> Find(byte[] hay, int start, int len, byte[] pat, bool[] mask) {
        var r = new System.Collections.Generic.List<long>();
        int end = start + len - pat.Length;
        for (int i = start; i <= end; i++) {
            if (mask[0] && hay[i] != pat[0]) continue;
            bool ok = true;
            for (int j = 1; j < pat.Length; j++) {
                if (mask[j] && hay[i + j] != pat[j]) { ok = false; break; }
            }
            if (ok) { r.Add(i); if (r.Count > 5) break; }
        }
        return r;
    }
}
'@
}

# ---- Signatures from the source ---------------------------------------------------
$featureDir = Join-Path $PSScriptRoot '..\Features'
$sigs = @()
foreach ($file in Get-ChildItem $featureDir -Filter *.cs) {
    $text = Get-Content $file.FullName -Raw
    $decls = [regex]::Matches($text, 'const\s+string\s+(\w+Sig)\s*=\s*((?:"[^"]*"\s*\+?\s*)+);')
    foreach ($d in $decls) {
        $pattern = ([regex]::Matches($d.Groups[2].Value, '"([^"]*)"') | ForEach-Object { $_.Groups[1].Value }) -join ''
        $sigs += [pscustomobject]@{ Name = "$($file.BaseName).$($d.Groups[1].Value)"; Pattern = $pattern.Trim() }
    }
}
if ($sigs.Count -eq 0) { throw "No signatures found under $featureDir" }

# ---- Game executable --------------------------------------------------------------
if (-not $GamePath) {
    $launcherConfig = Join-Path $env:APPDATA 'XIVLauncher\launcherConfigV3.json'
    $GamePath = (Get-Content $launcherConfig -Raw | ConvertFrom-Json).GamePath
}
$exePath = Join-Path $GamePath 'game\ffxiv_dx11.exe'
$verPath = Join-Path $GamePath 'game\ffxivgame.ver'
"Game version: " + (Get-Content $verPath -Raw).Trim()

$bytes = [System.IO.File]::ReadAllBytes($exePath)

# Find .text from the PE section headers (its raw offset changes between patches).
$peHeader = [BitConverter]::ToInt32($bytes, 0x3C)
$sectionCount = [BitConverter]::ToUInt16($bytes, $peHeader + 6)
$optionalSize = [BitConverter]::ToUInt16($bytes, $peHeader + 20)
$sectionTable = $peHeader + 24 + $optionalSize
$textVA = 0; $textRaw = 0; $textSize = 0
for ($i = 0; $i -lt $sectionCount; $i++) {
    $o = $sectionTable + $i * 40
    if ([System.Text.Encoding]::ASCII.GetString($bytes, $o, 5) -eq '.text') {
        $textVA = [BitConverter]::ToUInt32($bytes, $o + 12)
        $textSize = [BitConverter]::ToUInt32($bytes, $o + 16)
        $textRaw = [BitConverter]::ToUInt32($bytes, $o + 20)
    }
}
if ($textSize -eq 0) { throw ".text section not found in $exePath" }
"Scanning {0} signatures in .text (VA 0x{1:X}, raw 0x{2:X})`n" -f $sigs.Count, $textVA, $textRaw

# ---- Scan ---------------------------------------------------------------------------
$bad = 0
foreach ($sig in $sigs) {
    $parts = $sig.Pattern -split '\s+'
    $pat = New-Object byte[] $parts.Count
    $mask = New-Object bool[] $parts.Count
    for ($j = 0; $j -lt $parts.Count; $j++) {
        if ($parts[$j] -match '^\?+$') { $mask[$j] = $false }
        else { $pat[$j] = [Convert]::ToByte($parts[$j], 16); $mask[$j] = $true }
    }

    $hits = [SigCheckScanner]::Find($bytes, [int]$textRaw, [int]$textSize, $pat, $mask)
    $rvas = ($hits | ForEach-Object { '0x{0:X}' -f ($_ - $textRaw + $textVA) }) -join ', '
    if ($hits.Count -eq 1) {
        "  OK    {0,-45} {1}" -f $sig.Name, $rvas
    } else {
        $bad++
        $status = if ($hits.Count -eq 0) { 'NONE' } else { 'MULTI' }
        "  {0,-5} {1,-45} {2} match(es) {3}" -f $status, $sig.Name, $(if ($hits.Count -gt 5) { '6+' } else { $hits.Count }), $rvas
    }
}

""
if ($bad -eq 0) {
    "All $($sigs.Count) signatures match exactly once."
    exit 0
}
"$bad of $($sigs.Count) signatures need updating (NONE = gone, MULTI = ambiguous)."
exit 1
