#Requires -RunAsAdministrator
# ログオン時に BIFBrowsePlus.exe を最上位の特権で自動起動するタスクを登録する(UAC 確認なし)。
# 登録:  .\Register-AutoStart.ps1 [-ExePath C:\Tools\BIFBrowsePlus\BIFBrowsePlus.exe]
# 解除:  .\Register-AutoStart.ps1 -Remove
param(
    [string]$ExePath = (Join-Path $PSScriptRoot 'BIFBrowsePlus.exe'),
    [switch]$Remove
)
$name = 'BIFBrowsePlus'

# メッセージ(OS の表示言語が日本語なら日本語、それ以外は英語)
$msg = if ((Get-UICulture).TwoLetterISOLanguageName -eq 'ja') {
    @{ NotFound = '見つかりません'; Registered = '登録しました' }
} else {
    @{ NotFound = 'Not found'; Registered = 'Registered' }
}

if ($Remove) {
    Unregister-ScheduledTask -TaskName $name -Confirm:$false -ErrorAction SilentlyContinue
    return
}
if (-not (Test-Path $ExePath)) { throw "$($msg.NotFound): $ExePath" }
$user      = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
$action    = New-ScheduledTaskAction -Execute $ExePath
$trigger   = New-ScheduledTaskTrigger -AtLogOn -User $user
$principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Highest
$settings  = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
                 -ExecutionTimeLimit ([TimeSpan]::Zero)
Register-ScheduledTask -TaskName $name -Action $action -Trigger $trigger `
    -Principal $principal -Settings $settings -Force | Out-Null
Write-Host "$($msg.Registered): $name ($ExePath)"
