param(
    [string]$Wav = 'C:\Users\matte\Videos\LECTUREcompanion\reports\phase7\acceptance\audio\q1.wav',
    [int]$HoldExtraMs = 1400
)
$ErrorActionPreference = 'Stop'
. 'C:\Users\matte\Videos\LECTUREcompanion\scripts\phase7-ui-helpers.ps1'

# Read a standard PCM WAV header to get the clip duration.
$fs = [System.IO.File]::OpenRead($Wav)
$br = New-Object System.IO.BinaryReader($fs)
$fs.Position = 28; $byteRate = $br.ReadInt32()
$fs.Position = 40; $dataLen = $br.ReadInt32()
$br.Dispose(); $fs.Dispose()
if ($byteRate -le 0) { throw 'Invalid WAV header.' }
$durationMs = [int](1000.0 * $dataLen / $byteRate)
Write-Output "Clip duration=${durationMs}ms"

Bring-LcToFront
$root = Get-LcRoot
$button = Find-LcElementById -Root $root -AutomationId 'PushToTalkButton'
if (-not $button) { throw 'PushToTalkButton not found.' }
$center = Get-LcElementCenter -Element $button
Write-Output "PTT center=$($center.X),$($center.Y)"

$player = New-Object System.Media.SoundPlayer($Wav)
$player.Load()

Start-LcMouseHold -X $center.X -Y $center.Y
Write-Output 'PTT pressed'
Start-Sleep -Milliseconds 600
$listening = (Get-LcTexts) -join "`n"
Write-Output ('listening-state=' + [bool](($listening -split "`n") | Where-Object { $_ -match '^Ascult' }))
Save-LcScreenshot -Name '29-ptt-listening.png' -NoFocus | Out-Null
$player.Play()
Write-Output 'playback started'
Start-Sleep -Milliseconds ($durationMs + $HoldExtraMs)
Stop-LcMouseHold
Write-Output 'PTT released'
Start-Sleep -Milliseconds 300
$released = (Get-LcTexts) -join "`n"
Write-Output ('released-state-recognizing=' + [bool]($released -match 'Recunosc'))

$sawRecognizing = $false
$sawThinking = $false
$sawSpeaking = $false
$stopped = $false
for ($i = 0; $i -lt 150; $i++) {
    Start-Sleep -Milliseconds 1000
    $joined = (Get-LcTexts) -join "`n"
    if (-not $sawRecognizing -and $joined -match 'Recunosc') {        $sawRecognizing = $true
        Write-Output 'STATE recognizing'
        Save-LcScreenshot -Name '30-ptt-recognizing.png' | Out-Null
    }
    if (-not $sawThinking -and $joined -match 'ndesc') {
        $sawThinking = $true
        Write-Output 'STATE thinking'
        Save-LcScreenshot -Name '31-ptt-thinking.png' | Out-Null
    }
    if (-not $sawSpeaking -and $joined -match 'Vorbesc') {
        $sawSpeaking = $true
        Write-Output 'STATE speaking'
        Save-LcScreenshot -Name '32-tts-speaking.png' | Out-Null
        Start-Sleep -Seconds 2
        Save-LcScreenshot -Name '32b-tts-playing.png' | Out-Null
        $stopButton = $null
        $buttonCondition = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::Button)
        $allButtons = (Get-LcRoot).FindAll([System.Windows.Automation.TreeScope]::Descendants, $buttonCondition)
        foreach ($b in $allButtons) {
            if ($b.Current.Name -match 'vocea' -and $b.Current.Name -notmatch 'vorbi') { $stopButton = $b; break }
        }
        if ($stopButton) {
            Invoke-LcElement -Element $stopButton
            Write-Output 'STATE stop-voice-clicked'
            Start-Sleep -Seconds 1
            Save-LcScreenshot -Name '33-tts-stopped.png' | Out-Null
            $stopped = $true
        } else {
            Write-Output 'STOP BUTTON NOT FOUND'
        }
    }
    if ($stopped -and $joined -match 'Redarea a fost oprit') { break }
    if ($i -gt 20 -and $joined -match 'Nu am') { break }
    if ($i -gt 20 -and $joined -match 'eroare') { break }
}
Write-Output "SawRecognizing=$sawRecognizing SawThinking=$sawThinking SawSpeaking=$sawSpeaking Stopped=$stopped"
