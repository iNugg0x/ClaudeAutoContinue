[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$QueuePath,
    [string]$OnlyId,                                   # enviar só esta mensagem (botão "Send now")
    [ValidateSet('Auto','Manual')][string]$Origin = 'Auto'
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class NativeFocus {
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);
}
'@
$AE = [System.Windows.Automation.AutomationElement]
$logDir = Join-Path $env:USERPROFILE '.cache\claude-ac'
if (!(Test-Path $logDir)) { New-Item -ItemType Directory -Force -Path $logDir | Out-Null }
$logFile = Join-Path $logDir 'resume-watcher.log'
$dataDir = Split-Path -Parent $QueuePath
$historyFile = Join-Path $dataDir 'history.jsonl'
$ledgerFile  = Join-Path $dataDir 'sent-ledger.jsonl'
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

function Log([string]$m) {
  $line = "[{0}] FILA: {1}" -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $m
  Add-Content -Path $logFile -Value $line -Encoding utf8
}

# ---- Bloqueio: só um envio de cada vez (evita duas instâncias a escrever no Claude) ----
$senderLock = New-Object System.Threading.Mutex($false, 'Local\ClaudeAutoContinue.SenderLock')
$haveSenderLock = $false
try { $haveSenderLock = $senderLock.WaitOne(0) } catch [System.Threading.AbandonedMutexException] { $haveSenderLock = $true }
if (!$haveSenderLock) { Log 'Já existe um envio em curso; esta instância termina sem enviar nada.'; exit 0 }

# ---- Fila partilhada com a app: mesmo mutex que a app usa ----
function Invoke-QueueLock([scriptblock]$Action) {
  $m = New-Object System.Threading.Mutex($false, 'Local\ClaudeAutoContinue.QueueLock')
  $held = $false
  try {
    try { $held = $m.WaitOne(5000) } catch [System.Threading.AbandonedMutexException] { $held = $true }
    if (!$held) { throw 'Não foi possível obter o bloqueio da fila.' }
    return (& $Action)
  } finally { if ($held) { try { $m.ReleaseMutex() } catch {} }; $m.Dispose() }
}
function Read-QueueFile {
  if (!(Test-Path -LiteralPath $QueuePath)) { return @() }
  $raw = Get-Content -LiteralPath $QueuePath -Raw -Encoding UTF8
  if ([string]::IsNullOrWhiteSpace($raw)) { return @() }
  return @($raw | ConvertFrom-Json)
}
function Write-QueueFile($items) {
  $tmp = "$QueuePath.tmp"
  $json = ConvertTo-Json -InputObject @($items) -Depth 8
  [System.IO.File]::WriteAllText($tmp, $json, $utf8NoBom)
  Move-Item -LiteralPath $tmp -Destination $QueuePath -Force
}
# Atualiza SÓ os campos pedidos do item indicado, relendo o ficheiro: nunca apaga mensagens
# adicionadas pela app enquanto o envio decorre.
function Update-Item([string]$id, [hashtable]$props) {
  Invoke-QueueLock {
    $all = Read-QueueFile
    foreach ($it in $all) {
      if ($it.id -eq $id) {
        foreach ($k in $props.Keys) { $it | Add-Member -NotePropertyName $k -NotePropertyValue $props[$k] -Force }
      }
    }
    Write-QueueFile $all
  } | Out-Null
}
function Get-NextPending {
  return (Invoke-QueueLock {
    $all = Read-QueueFile
    $cands = @($all | Where-Object { $_.status -eq 'À espera' -and (!$OnlyId -or $_.id -eq $OnlyId) })
    if ($cands.Count -gt 0) { return $cands[0] }
    return $null
  })
}

# ---- Histórico e registo de envios confirmados (JSON lines, UTF-8 sem BOM) ----
function Append-Line([string]$path, $obj) {
  $line = (ConvertTo-Json -InputObject $obj -Compress -Depth 6) + "`n"
  [System.IO.File]::AppendAllText($path, $line, $utf8NoBom)
}
function Add-History($item, [string]$event, [string]$result, [int]$attempt, [string]$detail) {
  try {
    $names = @(@($item.files) | Where-Object { $_ } | ForEach-Object { Split-Path -Leaf $_ })
    Append-Line $historyFile ([ordered]@{
      time = (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'); messageId = [string]$item.id; event = $event
      origin = $Origin; result = $result; attempt = $attempt; text = [string]$item.text
      files = $names; detail = $detail
    })
  } catch { }
}
function Test-InLedger([string]$id) {
  if (!(Test-Path -LiteralPath $ledgerFile)) { return $false }
  foreach ($l in (Get-Content -LiteralPath $ledgerFile -Encoding UTF8)) {
    if ($l -and $l.Contains('"' + $id + '"')) { return $true }
  }
  return $false
}
function Add-Ledger([string]$id) {
  Append-Line $ledgerFile ([ordered]@{ id = $id; time = (Get-Date).ToString('o'); how = 'sender' })
}

function Get-ClaudeWindow {
  $ps = @(Get-Process claude -ErrorAction SilentlyContinue | Where-Object { $_.Path -like '*WindowsApps*' })
  if (!$ps.Count) { return $null }
  $cond = New-Object System.Windows.Automation.PropertyCondition($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::Window)
  $wins = $AE::RootElement.FindAll([System.Windows.Automation.TreeScope]::Children, $cond)
  foreach ($w in $wins) { if ($ps.Id -contains $w.Current.ProcessId) { return $w } }
  return $null
}
function Find-Visible($win, $types) {
  $all = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
  $out = @()
  foreach ($el in $all) {
    try {
      if ($el.Current.IsOffscreen -or !$el.Current.IsEnabled) { continue }
      if ($types -contains $el.Current.ControlType.ProgrammaticName) { $out += $el }
    } catch {}
  }
  return $out
}
function Invoke-UI($el) {
  try { $p=$el.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern); $p.Invoke(); return $true } catch { return $false }
}
function Get-Composer($win) {
  $all = Find-Visible $win @('ControlType.Edit','ControlType.Document')
  $candidates = @()
  foreach ($el in $all) {
    try {
      $r=$el.Current.BoundingRectangle
      if ($r.Width -lt 100 -or $r.Height -lt 20) { continue }
      $candidates += [pscustomobject]@{ Element=$el; Bottom=$r.Bottom; Width=$r.Width }
    } catch {}
  }
  return ($candidates | Sort-Object Bottom -Descending | Select-Object -First 1).Element
}
function Read-Value($el) {
  try { $p=$el.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern); return [string]$p.Current.Value } catch { return $null }
}
function Set-ClipboardText([string]$value) {
  [System.Windows.Forms.Clipboard]::SetText($value)
  [System.Windows.Forms.SendKeys]::SendWait('^v')
}
function Attach-Files($win, [string[]]$paths) {
  if (!$paths -or $paths.Count -eq 0) { return }
  $buttons = Find-Visible $win @('ControlType.Button')
  $add = $buttons | Where-Object { $_.Current.Name -match '(?i)adicionar arquivos, conectores e mais|adicionar ficheiros|add files' } | Select-Object -First 1
  if (!$add -or !(Invoke-UI $add)) { throw 'Não encontrei o botão de anexar ficheiros do Claude.' }
  Start-Sleep -Milliseconds 500
  $items = Find-Visible $win @('ControlType.MenuItem','ControlType.Button','ControlType.ListItem')
  $fileItem = $items | Where-Object { $_.Current.Name -match '(?i)adicionar ficheiros|adicionar arquivos|add files|upload files' } | Select-Object -First 1
  if (!$fileItem -or !(Invoke-UI $fileItem)) { throw 'O menu abriu, mas não encontrei a opção para adicionar ficheiros.' }
  Start-Sleep -Seconds 1
  # Diálogo padrão do Windows: preencher o campo Nome do ficheiro com vários caminhos entre aspas.
  $dialog = $null
  for ($i=0; $i -lt 20; $i++) {
    $wins = $AE::RootElement.FindAll([System.Windows.Automation.TreeScope]::Children, [System.Windows.Automation.Condition]::TrueCondition)
    foreach ($w in $wins) { try { if ($w.Current.ControlType -eq [System.Windows.Automation.ControlType]::Window -and $w.Current.Name -match '(?i)abrir|open|selecionar') { $dialog=$w; break } } catch {} }
    if ($dialog) { break }
    Start-Sleep -Milliseconds 250
  }
  if (!$dialog) { throw 'A janela de seleção de ficheiros não apareceu.' }
  $edits = Find-Visible $dialog @('ControlType.Edit')
  $nameEdit = $edits | Select-Object -Last 1
  if (!$nameEdit) { throw 'Não encontrei o campo do nome do ficheiro na janela de seleção.' }
  $quoted = ($paths | ForEach-Object { '"' + $_ + '"' }) -join ' '
  try { $vp=$nameEdit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern); $vp.SetValue($quoted) }
  catch { [System.Windows.Forms.SendKeys]::SendWait('%n'); Start-Sleep -Milliseconds 200; Set-ClipboardText $quoted }
  [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
  Start-Sleep -Seconds 2
}


$processed = 0
try {
  $win = Get-ClaudeWindow
  if (!$win) { Log 'Claude Desktop não está aberto.'; exit 0 }
  $proc = Get-Process -Id $win.Current.ProcessId -ErrorAction Stop
  [void][NativeFocus]::ShowWindowAsync($proc.MainWindowHandle, 9)
  [void][NativeFocus]::SetForegroundWindow($proc.MainWindowHandle)
  Log ("A iniciar envio da fila (origem: {0})." -f $Origin)

  while ($true) {
    $item = Get-NextPending
    if (!$item) { break }
    $id = [string]$item.id

    # Proteção contra duplicados: já confirmada no registo → nunca voltar a enviar.
    if (Test-InLedger $id) {
      Update-Item $id @{ status = 'Enviada' }
      Add-History $item 'Sent' 'Already confirmed earlier (not sent again)' ([int]$item.attempts) 'Found in the sent-message ledger.'
      Log ("Mensagem {0} já constava como enviada; não foi reenviada." -f $id)
      if ($OnlyId) { break } else { continue }
    }

    $attempt = 1
    if ($item.PSObject.Properties['attempts'] -and $item.attempts) { $attempt = [int]$item.attempts + 1 }
    # Persistir o estado ANTES de qualquer ação: se a app/PC falhar a meio, a mensagem fica "A enviar"
    # e será tratada como incerta (nunca reenviada automaticamente).
    Update-Item $id @{ status = 'A enviar'; attempts = $attempt; error = $null }
    Add-History $item 'SendAttempt' 'Started' $attempt ''
    $enterPressed = $false
    try {
      $files = @($item.files | Where-Object { $_ -and (Test-Path -LiteralPath $_ -PathType Leaf) })
      if (@($item.files).Count -ne $files.Count) { throw 'Um ou mais ficheiros anexados já não existem no caminho guardado.' }
      # Esperar até a geração anterior terminar e o compositor estar disponível.
      $composer = $null
      for ($wait=0; $wait -lt 180; $wait++) {
        $win = Get-ClaudeWindow
        if (!$win) { throw 'A janela do Claude deixou de estar disponível.' }
        $busy = $false
        $buttons = Find-Visible $win @('ControlType.Button')
        if ($buttons | Where-Object { $_.Current.Name -match '(?i)^parar|^stop generating|^stop$' }) { $busy = $true }
        $composer = Get-Composer $win
        if ($composer -and !$busy) { break }
        Start-Sleep -Seconds 2
      }
      if (!$composer) { throw 'Não consegui localizar a caixa de mensagem do Claude.' }
      if ($files.Count -gt 0) {
        Attach-Files $win $files
        $win = Get-ClaudeWindow
        $composer = Get-Composer $win
        if (!$composer) { throw 'Os ficheiros foram anexados, mas não consegui voltar a localizar a caixa de mensagem.' }
      }
      $text = [string]$item.text
      if ([string]::IsNullOrWhiteSpace($text)) { $text = 'Analisa os ficheiros anexados.' }
      [void]$composer.SetFocus()
      Start-Sleep -Milliseconds 250
      Set-ClipboardText $text
      Start-Sleep -Milliseconds 250
      # Verificação ANTES de enviar: se a caixa está legível e vazia, a colagem falhou e não se carrega em Enter
      # (evita confundir "nada colado" com "mensagem enviada").
      $beforeEnter = Read-Value $composer
      if ($null -ne $beforeEnter -and [string]::IsNullOrWhiteSpace($beforeEnter)) { throw 'O texto não foi colado na caixa de mensagem; nada foi enviado.' }
      $enterPressed = $true
      [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
      Start-Sleep -Seconds 3
      $remaining = Read-Value $composer
      if ($null -eq $remaining) { throw 'Não consegui confirmar pela acessibilidade se a mensagem foi enviada; para evitar duplicados, não vou repetir.' }
      if (![string]::IsNullOrWhiteSpace($remaining)) { throw 'O texto continua na caixa de mensagem; não foi possível confirmar o envio.' }

      # Confirmado: primeiro o registo permanente, depois o estado da fila.
      Add-Ledger $id
      Update-Item $id @{ status = 'Enviada'; sentAt = (Get-Date).ToString('o'); error = $null }
      Add-History $item 'Sent' 'Sent' $attempt 'Confirmed: the message box was emptied after sending.'
      Log ("Mensagem {0} enviada." -f $id)
      $processed++
      Start-Sleep -Seconds 2
      if ($OnlyId) { break }
    }
    catch {
      $msg = $_.Exception.Message
      if ($enterPressed) {
        # Enter já foi premido: pode ter sido enviada. Nunca repetir sozinho; a app pede confirmação ao utilizador.
        Update-Item $id @{ status = 'Incerta — confirmar'; error = $msg }
        Add-History $item 'Uncertain' 'Uncertain' $attempt $msg
        Log ("Falha na mensagem {0}: envio INCERTO ({1}). Não será repetida automaticamente." -f $id, $msg)
      } else {
        Update-Item $id @{ status = 'Erro — confirmar manualmente'; error = $msg }
        Add-History $item 'Error' 'Not sent' $attempt $msg
        Log ("Falha na mensagem {0}: {1}. Não será repetida automaticamente." -f $id, $msg)
      }
      break
    }
  }
  Log 'Processamento da fila terminado.'
}
catch { Log ('ERRO: ' + $_.Exception.Message); exit 1 }
finally { try { $senderLock.ReleaseMutex() } catch {}; $senderLock.Dispose() }
