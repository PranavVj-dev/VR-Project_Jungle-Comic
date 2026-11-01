# VoiceGen.ps1
# Makes a spoken audio file for every line of dialogue and narration in the Yarn script,
# using the voices that are already built into Windows (free, offline, nothing to install).
#
# It writes:
#   - one WAV per line into Assets/Resources/Voices  (L001.wav, L002.wav, ...)
#   - a copy of your script with a <<speak ...>> command before each spoken line,
#     saved as Grove_voiced.yarn.txt in the folder you run this from
#
# Run it from your Unity project folder (the one that contains Assets), in WINDOWS PowerShell:
#   powershell -ExecutionPolicy Bypass -File .\VoiceGen.ps1
# To see which voices your PC has:
#   powershell -ExecutionPolicy Bypass -File .\VoiceGen.ps1 -ListVoices
#
# Safe to run again after you edit the dialogue. Old <<speak>> lines are removed and re-added.

param(
    [string]$YarnIn  = "Assets/Dialogue/Grove.yarn",
    [string]$YarnOut = "Grove_voiced.yarn.txt",
    [string]$OutDir  = "Assets/Resources/Voices",
    [switch]$ListVoices
)

Add-Type -AssemblyName System.Speech
$synth = New-Object System.Speech.Synthesis.SpeechSynthesizer

$installed = @($synth.GetInstalledVoices() | Where-Object { $_.Enabled } | ForEach-Object { $_.VoiceInfo.Name })

if ($ListVoices) {
    "Voices installed on this PC:"
    $installed
    return
}
if ($installed.Count -eq 0) {
    Write-Error "No Windows voices found."
    exit 1
}

# EDIT THIS TABLE to change who sounds like what.
# Voice = a number into the list of installed voices (0 is the first one; it wraps around if you have fewer).
# Rate  = speed from -10 (slow) to 10 (fast).
# Pitch = x-low, low, medium, high or x-high. With only two voices installed, pitch is what makes
#         five characters sound different. If you get more voices, spread the Voice numbers out.
# (With the usual two voices, 0 is David and 1 is Zira.)
$profiles = @{
    "Narrator" = @{ Voice = 1; Rate = -1; Pitch = "medium" }
    "Sage"     = @{ Voice = 0; Rate = -3; Pitch = "low" }
    "Buster"   = @{ Voice = 0; Rate = 3;  Pitch = "high" }
    "Dash"     = @{ Voice = 1; Rate = 2;  Pitch = "high" }
    "Cleo"     = @{ Voice = 1; Rate = 0;  Pitch = "low" }
}

if (-not (Test-Path $YarnIn)) {
    Write-Error "Cannot find $YarnIn. Run this from your Unity project folder."
    exit 1
}

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$dir = (Resolve-Path $OutDir).Path

$lines = Get-Content -Path $YarnIn -Encoding UTF8
$out = New-Object System.Collections.Generic.List[string]
$n = 0

foreach ($line in $lines) {
    $t = $line.Trim()

    # drop speak commands from an earlier run, we add fresh ones
    if ($t.StartsWith("<<speak ")) { continue }

    # keep everything that is not spoken: blank lines, headers, comments, commands, choices
    $skip = ($t -eq "") -or $t.StartsWith("title:") -or ($t -eq "---") -or ($t -eq "===") -or
            $t.StartsWith("//") -or $t.StartsWith("<<") -or $t.StartsWith("->")
    if ($skip) { $out.Add($line); continue }

    # who is speaking?
    if ($t -match '^(?<who>Sage|Buster|Dash|Cleo) the (Deer|Dog|Horse|Cat):\s*(?<text>.+)$') {
        $who = $Matches['who']
        $text = $Matches['text']
    } else {
        $who = "Narrator"
        $text = $t
    }

    # make the speech sound a little more natural
    $text = $text -replace '\.\.\.', ', '

    $n++
    $id = "L{0:D3}" -f $n
    $p = $profiles[$who]
    $voice = $installed[$p.Voice % $installed.Count]

    $synth.SelectVoice($voice)
    $synth.Rate = $p.Rate
    $synth.SetOutputToWaveFile((Join-Path $dir "$id.wav"))
    try {
        # SSML lets us set the pitch. The language tag must match the voice's own language.
        $culture = $synth.Voice.Culture.Name
        $safe = [System.Security.SecurityElement]::Escape($text)
        $ssml = "<speak version='1.0' xmlns='http://www.w3.org/2001/10/synthesis' xml:lang='$culture'><prosody pitch='$($p.Pitch)'>$safe</prosody></speak>"
        $synth.SpeakSsml($ssml)
    } catch {
        # if this voice does not accept pitch, speak the plain text instead
        $synth.Speak($text)
    }
    $synth.SetOutputToNull()

    $indent = $line.Substring(0, $line.Length - $line.TrimStart().Length)
    $out.Add("$indent<<speak $id $who>>")
    $out.Add($line)

    Write-Host ("{0}  {1,-8} {2}" -f $id, $who, $voice)
}

# write without a byte order mark so Yarn Spinner reads it cleanly
[System.IO.File]::WriteAllLines((Join-Path (Get-Location).Path $YarnOut), $out, (New-Object System.Text.UTF8Encoding($false)))

$synth.Dispose()
Write-Host ""
Write-Host "Done. $n lines voiced."
Write-Host "Audio is in $OutDir"
Write-Host "Copy the contents of $YarnOut into your Grove script in Unity."
