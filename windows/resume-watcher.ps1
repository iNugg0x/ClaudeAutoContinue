<#
=============================================================================
 resume-watcher.ps1  --  Auto-Continue per l'APP DESKTOP di Claude (Windows)
=============================================================================
 Perche' esiste:
   L'hook Stop di Claude Code NON scatta quando finisci i token (la sessione
   va in errore, non in "stop"). E l'app desktop (Microsoft Store / Electron)
   non passa dal wrapper da terminale. Quindi qui usiamo l'unica via che
   funziona davvero sull'app: la UI Automation di Windows.

 Cosa fa:
   - Sorveglia la finestra dell'app "Claude".
   - Quando compare "Limite di utilizzo raggiunto", legge l'ora di reset.
   - Appena passata l'ora di reset, CLICCA lui uno dei pulsanti di ripresa
     ("Continuar" / "Tentar novamente") tramite l'API di accessibilita'.
   - Ti avvisa con una notifica desktop a ogni passaggio.

 SICUREZZA: clicca SOLO pulsanti sicuri di ripresa. Non tocca MAI nulla che
   spenda denaro o cambi piano (Acquista crediti, Passa a Max, Aggiorna piano).

 Uso:
   powershell -ExecutionPolicy Bypass -File resume-watcher.ps1            # loop continuo
   powershell -ExecutionPolicy Bypass -File resume-watcher.ps1 -Once      # un solo scan (diagnostica)
   powershell -ExecutionPolicy Bypass -File resume-watcher.ps1 -NoClick   # rileva e notifica, ma non clicca

 Made in Italy.
=============================================================================
#>
[CmdletBinding()]
param(
    [switch]$Once,                 # esegue una sola scansione e stampa lo stato
    [switch]$NoClick,              # rileva + notifica ma NON clicca (solo avviso)
    [int]$IntervalSeconds = 60,    # ogni quanto controllare
    [int]$BufferSeconds = 30,      # margine dopo l'ora di reset prima di cliccare
    [switch]$AutoSendQueue,
    [string]$QueuePath,
    [switch]$NoToast,              # a app trata das notificações do Windows
    [string]$ControlPath           # control.json: pausa / envio automático / cliques, lido em cada ciclo
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

$AE = [System.Windows.Automation.AutomationElement]

# --- Configurazione: nomi pulsanti ----------------------------------------
# SOLO questi vengono cliccati. MATCH ESATTO (nome del pulsante == voce),
# per non confondersi con testo della chat o nomi di file tipo "resume-...".
$SAFE_RESUME = @('continuar', 'tentar novamente', 'continue', 'try again')
# Questi NON vanno MAI cliccati (sicurezza anti-spesa):
$NEVER_CLICK = @('acquist', 'passa a max', 'aggiorna il tuo piano', 'upgrade', 'paga', 'purchase', 'buy', 'piano')
# Pattern stretto per leggere SOLO l'ora di reset (non per rilevare il limite):
# Inclui os avisos atuais do Claude em inglês e português.
# Ex.: "Paused: Your free usage returns at 4:10 PM" e
# "You are out of free messages until 4:10 PM".
$LIMIT_RX = '(?is)(?:limite\s+de\s+(?:uso|utiliza[cç][aã]o)\s+atingido|limite\s+di\s+uso\s+raggiunto|paused\s*:\s*(?:your\s+)?(?:free|usage)|out\s+of\s+(?:free\s+)?(?:messages|usage)|free\s+usage\s+(?:returns|resets)|usage\s+(?:limit|will\s+reset)|limite\s+de\s+mensagens)'

$LogDir = Join-Path $env:USERPROFILE '.cache\claude-ac'
$LogFile = Join-Path $LogDir 'resume-watcher.log'
if (-not (Test-Path $LogDir)) { New-Item -ItemType Directory -Force -Path $LogDir | Out-Null }

function Write-Log([string]$msg) {
    $line = "[{0}] {1}" -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $msg
    Write-Output $line
    Add-Content -Path $LogFile -Value $line -Encoding utf8
}

# Notifica desktop (balloon, zero dipendenze)
$script:Notifier = $null
function Send-Toast([string]$title, [string]$text) {
    if ($NoToast) { return }
    try {
        if (-not $script:Notifier) {
            $script:Notifier = New-Object System.Windows.Forms.NotifyIcon
            $script:Notifier.Icon = [System.Drawing.SystemIcons]::Information
            $script:Notifier.Visible = $true
        }
        $script:Notifier.BalloonTipTitle = $title
        $script:Notifier.BalloonTipText = $text
        $script:Notifier.ShowBalloonTip(8000)
    } catch { }
}

# Trova le finestre top-level dell'APP desktop Claude (non la CLI claude-code)
function Get-ClaudeWindows {
    $storePids = @(Get-Process claude -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -like '*WindowsApps*' } | Select-Object -ExpandProperty Id)
    if ($storePids.Count -eq 0) { return @() }
    $cond = New-Object System.Windows.Automation.PropertyCondition($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::Window)
    $wins = $AE::RootElement.FindAll([System.Windows.Automation.TreeScope]::Children, $cond)
    $out = @()
    foreach ($w in $wins) { if ($storePids -contains $w.Current.ProcessId) { $out += $w } }
    return $out
}

# Tutti gli elementi Text di una finestra concatenati (per cercare il banner limite + ora reset)
function Get-WindowText($win) {
    $all = $win.FindAll(
        [System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.Condition]::TrueCondition
    )

    $sb = New-Object System.Text.StringBuilder

    foreach ($element in $all) {
        try {
            $name = $element.Current.Name
            if (-not [string]::IsNullOrWhiteSpace($name)) {
                [void]$sb.AppendLine($name)
            }
        } catch {}
    }

    return $sb.ToString()
}
# Verifica che un elemento sia realmente cliccabile (espone InvokePattern)
function Test-Invokable($el) {
    try {
        $patt = $null
        return $el.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$patt)
    } catch { return $false }
}

# Cerca un pulsante/link SICURO di ripresa. MATCH ESATTO sul nome + dev'essere
# realmente cliccabile. Cerca tra Button E Hyperlink (il "Continua a lavorare"
# di Cowork e' un link). Restituisce l'elemento o $null.
function Find-ResumeButtons($win) {
    $cond = New-Object System.Windows.Automation.PropertyCondition(
        $AE::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::Button
    )

    $elements = $win.FindAll(
        [System.Windows.Automation.TreeScope]::Descendants,
        $cond
    )

    $found = @()
    foreach ($element in $elements) {
        try {
            $name = $element.Current.Name.Trim()
            if ($SAFE_RESUME -notcontains $name.ToLowerInvariant()) { continue }
            if ($element.Current.IsOffscreen) { continue }

            $found += [pscustomobject]@{
                Element   = $element
                Name      = $name
                Enabled   = [bool]$element.Current.IsEnabled
                Invokable = [bool](Test-Invokable $element)
            }
        } catch {}
    }

    # Primeiro os botoes ativos; em empate, "Tentar novamente" tem prioridade.
    return @($found | Sort-Object `
        @{ Expression = { if ($_.Enabled -and $_.Invokable) { 0 } else { 1 } } },
        @{ Expression = { if ($_.Name -in @('Tentar novamente','Try again')) { 0 } else { 1 } } })
}
# Estrae l'ora di reset (HH:MM) dal testo del banner; ritorna [datetime] o $null
function Parse-ResetTime([string]$text) {
    # Claude Desktop (English): "returns at 4:10 PM" / "until 4:10 PM".
    $englishTime = [regex]::Match($text, '(?i)\b(?:at|until)\s+(\d{1,2}):(\d{2})\s*(AM|PM)\b')
    if ($englishTime.Success) {
        $hour = [int]$englishTime.Groups[1].Value
        $minute = [int]$englishTime.Groups[2].Value
        $ampm = $englishTime.Groups[3].Value.ToUpperInvariant()
        if ($hour -lt 1 -or $hour -gt 12 -or $minute -gt 59) { return $null }
        if ($ampm -eq 'AM') { $hour = if ($hour -eq 12) { 0 } else { $hour } }
        else { $hour = if ($hour -eq 12) { 12 } else { $hour + 12 } }
        $now = Get-Date
        $date = Get-Date -Hour $hour -Minute $minute -Second 0
        if ($date -lt $now.AddMinutes(-5)) { $date = $date.AddDays(1) }
        return $date
    }

    # Claude Desktop (English 24-hour clock): "until 16:10".
    $english24 = [regex]::Match($text, '(?i)\b(?:at|until|returns\s+at)\s+(\d{1,2}):(\d{2})\b')
    if ($english24.Success) {
        $hour = [int]$english24.Groups[1].Value
        $minute = [int]$english24.Groups[2].Value
        if ($hour -le 23 -and $minute -le 59) {
            $now = Get-Date
            $date = Get-Date -Hour $hour -Minute $minute -Second 0
            if ($date -lt $now.AddMinutes(-5)) { $date = $date.AddDays(1) }
            return $date
        }
    }

    $months = @{
        jan=1; janeiro=1
        fev=2; fevereiro=2
        mar=3; marco=3; março=3
        abr=4; abril=4
        mai=5; maio=5
        jun=6; junho=6
        jul=7; julho=7
        ago=8; agosto=8
        set=9; setembro=9
        out=10; outubro=10
        nov=11; novembro=11
        dez=12; dezembro=12
    }

    $m = [regex]::Match(
        $text,
        '(?i)\b(\d{1,2})\s+de\s+([a-zçã]+)\.?,?\s*(?:às|as|alle)?\s*(\d{1,2}):(\d{2})'
    )

    if ($m.Success) {
        $day = [int]$m.Groups[1].Value
        $monthName = $m.Groups[2].Value.ToLower()
        $hour = [int]$m.Groups[3].Value
        $minute = [int]$m.Groups[4].Value

        if (-not $months.ContainsKey($monthName)) { return $null }

        try {
            $now = Get-Date
            $year = $now.Year
            $date = Get-Date -Year $year -Month $months[$monthName] -Day $day -Hour $hour -Minute $minute -Second 0

            if ($date -lt $now.AddMinutes(-5)) {
                $date = $date.AddYears(1)
            }

            return $date
        } catch {
            return $null
        }
    }

    $timeMatch = [regex]::Match(
        $text,
        '(?i)(?:redefinid[oa]|reset|ripristin[ao]|reimpost[ao]|azzera)[\s\S]{0,50}?(\d{1,2}):(\d{2})'
    )

    if (-not $timeMatch.Success) { return $null }

    $hour = [int]$timeMatch.Groups[1].Value
    $minute = [int]$timeMatch.Groups[2].Value

    if ($hour -gt 23 -or $minute -gt 59) { return $null }

    $now = Get-Date
    $date = Get-Date -Hour $hour -Minute $minute -Second 0

    if ($date -lt $now.AddMinutes(-5)) {
        $date = $date.AddDays(1)
    }

    return $date
}
# Clicca un elemento via InvokePattern (vero click di accessibilita', no coordinate)
function Invoke-Element($el) {
    try {
        if ($el.Current.ControlType -ne [System.Windows.Automation.ControlType]::Button) {
            return $false
        }

        if ($SAFE_RESUME -notcontains $el.Current.Name.Trim().ToLowerInvariant()) { return $false }
        if (-not $el.Current.IsEnabled) { return $false }
        if ($el.Current.IsOffscreen) { return $false }

        $pattern = $el.GetCurrentPattern(
            [System.Windows.Automation.InvokePattern]::Pattern
        )

        $pattern.Invoke()
        return $true
    } catch {
        return $false
    }
}
# Una scansione: ritorna un oggetto stato
function Scan-Once {
    $wins = Get-ClaudeWindows

    $result = [pscustomobject]@{
        AppRunning = ($wins.Count -gt 0)
        Limited    = $false
        Responding = $false
        ResetTime  = $null
        Button     = $null
        Buttons    = @()
        ButtonName = $null
        WindowName = $null
    }

    foreach ($w in $wins) {
        $text = Get-WindowText $w
        $buttons = @(Find-ResumeButtons $w)
        # O botão de parar geração é o indicador de que Claude está a responder.
        $allButtons = $w.FindAll([System.Windows.Automation.TreeScope]::Descendants,
            (New-Object System.Windows.Automation.PropertyCondition($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)))
        foreach ($b in $allButtons) {
            try {
                if (-not $b.Current.IsOffscreen -and $b.Current.Name -match '(?i)^(parar|stop)(?:\s|$)|parar de gerar|stop generating|cancelar resposta|stop response') {
                    $result.Responding = $true
                    break
                }
            } catch {}
        }

        # Procurar os botoes em todas as verificacoes, mesmo que o banner
        # desapareca automaticamente depois da hora de reset.
        if ($buttons.Count -gt 0) {
            $result.Buttons += $buttons
        }

        if ($text -match $LIMIT_RX) {
            $result.Limited = $true
            $result.WindowName = $w.Current.Name
            $parsedReset = Parse-ResetTime $text
            if ($parsedReset) { $result.ResetTime = $parsedReset }
        }
    }

    if ($result.Buttons.Count -gt 0) {
        $ordered = @($result.Buttons | Sort-Object `
            @{ Expression = { if ($_.Enabled -and $_.Invokable) { 0 } else { 1 } } },
            @{ Expression = { if ($_.Name -in @('Tentar novamente','Try again')) { 0 } else { 1 } } })
        $result.Buttons = $ordered
        $result.Button = $ordered[0].Element
        $result.ButtonName = $ordered[0].Name
    }

    return $result
}
# ----------------------------- MODALITA' -Once -----------------------------
if ($Once) {
    $s = Scan-Once
    Write-Log ("SCAN: AppRunning={0} Limited={1} Reset={2} Button='{3}'" -f `
        $s.AppRunning, $s.Limited, $(if($s.ResetTime){$s.ResetTime.ToString('HH:mm')}else{'-'}), $s.ButtonName)
    if (-not $s.AppRunning) { Write-Log "  -> App Claude non in esecuzione." }
    elseif (-not $s.Limited) { Write-Log "  -> Nessun limite attivo adesso. Tutto ok." }
    else {
        $names = @($s.Buttons | ForEach-Object { "$($_.Name) [ativo=$($_.Enabled), Invoke=$($_.Invokable)]" })
        Write-Log "  -> LIMITE ATTIVO. Botoes encontrados: $($names -join '; ')"
    }
    return
}


# Lê o ficheiro de controlo escrito pela app (null se não existir ou estiver a ser escrito).
$script:wasPaused = $false
function Get-Control {
    if (-not $ControlPath -or -not (Test-Path -LiteralPath $ControlPath)) { return $null }
    try { return (Get-Content -LiteralPath $ControlPath -Raw -Encoding UTF8 | ConvertFrom-Json) } catch { return $null }
}

# ----------------------------- LOOP CONTINUO -------------------------------
Write-Log "Resume Watcher iniciado (intervalo ${IntervalSeconds}s, buffer ${BufferSeconds}s, NoClick=$NoClick)."
Send-Toast "Claude Auto-Continue" "Monitorizacao ativa: vou verificar o estado e aguardar pelo reset."

$armed = $false
$queueLaunched = $false
$queueCyclePaused = $false
$wasLimited = $false
$lastQueueCheck = $false
$armedResetTime = $null
$lastResumeTry = [datetime]::MinValue
$checkNumber = 0

while ($true) {
    try {
        # Estado de controlo definido na app (pausa, envio automático, cliques).
        $ctl = Get-Control
        $autoSendNow = [bool]$AutoSendQueue
        $noClickNow = [bool]$NoClick
        if ($ctl) {
            $autoSendNow = [bool]$ctl.autoSend
            $noClickNow = -not [bool]$ctl.autoClick
        }
        $isPaused = ($ctl -and [bool]$ctl.paused)
        if ($isPaused) {
            if (-not $script:wasPaused) { Write-Log 'MONITORIZACAO PAUSADO pelo utilizador. Sem verificacoes, cliques nem envios.'; $script:wasPaused = $true }
            Start-Sleep -Seconds 2
            continue
        }
        if ($script:wasPaused) { Write-Log 'MONITORIZACAO RETOMADA pelo utilizador.'; $script:wasPaused = $false }

        $checkNumber++
        $s = Scan-Once
        $now = Get-Date

        # Guardar a hora de reset enquanto esperamos, mesmo que o banner desapareca.
        if ($s.Limited -and $s.ResetTime) {
            $armedResetTime = $s.ResetTime
        }
        if ($s.Limited -and -not $wasLimited) {
            # Só reativar uma vez por novo ciclo de limite, não em todas as verificações.
            if ($queueCyclePaused) { Write-Log 'CICLO: limite de tokens voltou a ser detetado; monitorização automática reativada.' }
            $queueCyclePaused = $false
            $queueLaunched = $false
        }
        $wasLimited = $s.Limited

        if ($s.Limited -and -not $armed) {
            $armed = $true
            $rt = if ($s.ResetTime) { $s.ResetTime.ToString('HH:mm') } else { 'hora desconhecida' }
            Write-Log "LIMITE DETETADO. Reset previsto: $rt. A monitorizar..."
            Send-Toast "Claude: limite atingido" "Vou continuar a verificar e procurar os botoes de retoma."
        }

        $readyButtons = @($s.Buttons | Where-Object {
            $_.Enabled -and $_.Invokable
        })
        # Consultar a fila em cada ciclo: pode receber mensagens enquanto o watcher corre.
        $hasPendingQueue = $false
        if ($autoSendNow -and $QueuePath -and (Test-Path -LiteralPath $QueuePath)) {
            try {
                $queueSnapshot = @(Get-Content -LiteralPath $QueuePath -Raw -Encoding UTF8 | ConvertFrom-Json)
                $hasPendingQueue = (@($queueSnapshot | Where-Object { $_.status -eq 'À espera' }).Count -gt 0)
            } catch { Write-Log ('AVISO: não consegui ler a fila: ' + $_.Exception.Message) }
        }
        # Mensagens da fila ainda não foram submetidas ao Claude: retomar a resposta
        # interrompida com Continuar antes de tentar enviar qualquer item da fila.
        if ($hasPendingQueue) {
            $readyButtons = @($readyButtons | Where-Object { $_.Name -in @('Continuar', 'Continue') })
        }

        $buttonSummary = if ($s.Buttons.Count -gt 0) {
            (@($s.Buttons | ForEach-Object {
                "$($_.Name) [ativo=$($_.Enabled), Invoke=$($_.Invokable)]"
            }) -join '; ')
        } else {
            'nenhum'
        }

        $resetLabel = 'desconhecido'
        $remainingLabel = 'indisponivel'
        if ($armedResetTime) {
            $resetLabel = $armedResetTime.ToString('HH:mm:ss')
            $remaining = [int][math]::Ceiling(($armedResetTime.AddSeconds($BufferSeconds) - $now).TotalSeconds)
            if ($remaining -gt 0) {
                $remainingLabel = "$remaining s"
            } else {
                $remainingLabel = 'janela de retoma aberta'
            }
        }

        $limitLabel = if ($s.Limited) { 'ATIVO' } else { 'SEM LIMITE VISIVEL' }
        $responseLabel = if ($s.Responding) { 'SIM' } else { 'NAO' }
        $queueState = if ($hasPendingQueue) { 'MENSAGENS PENDENTES' } else { 'SEM MENSAGENS PENDENTES' }
        $appLabel = if ($s.AppRunning) { 'ABERTO' } else { 'NAO DETETADO' }

        Write-Log ("VERIFICACAO #{0} | Claude={1} | A responder={2} | Limite={3} | Reset={4} | Estado={5} | Fila={6} | Botoes: {7}" -f `
            $checkNumber, $appLabel, $responseLabel, $limitLabel, $resetLabel, $remainingLabel, $queueState, $buttonSummary)

        # Sem limite visível: se há mensagens na fila e Claude está livre, enviar uma única vez.
        # Depois do envio, suspender os disparos automáticos até voltar a detetar o limite.
        if ($s.AppRunning -and -not $s.Limited -and $autoSendNow -and $hasPendingQueue -and
            -not $s.Responding -and -not $queueLaunched -and -not $queueCyclePaused) {
            $sender = Join-Path $PSScriptRoot 'queue-sender.ps1'
            if (Test-Path $sender) {
                $queueLaunched = $true
                $queueCyclePaused = $true
                Write-Log 'FILA: Claude está livre e sem limite visível. A iniciar envio da fila; monitorização de retoma automática fica suspensa até voltar a detetar limite.'
                Send-Toast 'Claude: a enviar fila' 'Claude está disponível. Vou enviar as mensagens pendentes e aguardar até voltar a detetar um limite.'
                Start-Process -FilePath 'powershell.exe' -WindowStyle Hidden -ArgumentList @(
                    '-NoProfile','-ExecutionPolicy','Bypass','-File',('"' + $sender + '"'),'-QueuePath',('"' + $QueuePath + '"')
                )
            } else { Write-Log 'ERRO: queue-sender.ps1 não encontrado.' }
        }
        elseif ($s.AppRunning -and -not $s.Limited -and $autoSendNow -and -not $hasPendingQueue -and -not $lastQueueCheck) {
            Write-Log 'FILA: verificada; não existem mensagens pendentes para enviar.'
            $lastQueueCheck = $true
        }
        if ($hasPendingQueue) { $lastQueueCheck = $false }

        # Nao desarmar se a app desaparecer temporariamente.
        $canResume = ($s.AppRunning -and $armed -and -not $s.Limited -and $armedResetTime -and ($now -ge $armedResetTime.AddSeconds($BufferSeconds)))

        if ($canResume -and $readyButtons.Count -gt 0 -and -not $noClickNow) {
            if (($now - $lastResumeTry).TotalSeconds -ge 20) {
                $lastResumeTry = $now
                $attemptedNames = @()
                $clickSucceeded = $false

                foreach ($candidate in $readyButtons) {
                    # Segunda leitura imediatamente antes do clique: se o aviso de limite
                    # ainda estiver visivel, nunca tentar Continue/Tentar novamente.
                    $preClick = Scan-Once
                    if ($preClick.Limited) {
                        Write-Log "CLIQUE BLOQUEADO: o aviso de limite continua visivel. A aguardar a reposicao real."
                        break
                    }
                    $bn = $candidate.Name
                    $attemptedNames += $bn
                    Write-Log "TENTATIVA DE CLIQUE: '$bn'."

                    if (-not (Invoke-Element $candidate.Element)) {
                        Write-Log "FALHA: '$bn' nao aceitou o Invoke. A tentar o botao alternativo, se existir."
                        continue
                    }

                    $clickSucceeded = $true
                    Write-Log "CLIQUE ENVIADO para '$bn'. A verificar o estado..."
                    Start-Sleep -Seconds 3
                    $after = Scan-Once

                    if (-not $after.Limited) {
                        Write-Log "O banner de limite ja nao esta visivel depois do clique em '$bn'. Confirma no Claude se a resposta retomou."
                        Send-Toast "Claude: clique enviado" "Foi acionado '$bn'. Confirma se a resposta retomou."
                        $armed = $false
                        $armedResetTime = $null
                        if ($autoSendNow -and -not $queueLaunched -and $QueuePath) {
                            $queueNow = @()
                            if (Test-Path -LiteralPath $QueuePath) {
                                try { $queueNow = @(Get-Content -LiteralPath $QueuePath -Raw -Encoding UTF8 | ConvertFrom-Json) } catch { }
                            }
                            $pendingNow = @($queueNow | Where-Object { $_.status -eq 'À espera' })
                            if ($pendingNow.Count -gt 0) {
                            $sender = Join-Path $PSScriptRoot 'queue-sender.ps1'
                            if (Test-Path $sender) {
                                $queueLaunched = $true
                                $queueCyclePaused = $true
                                Start-Process -FilePath 'powershell.exe' -WindowStyle Hidden -ArgumentList @(
                                    '-NoProfile','-ExecutionPolicy','Bypass','-File',('"' + $sender + '"'),'-QueuePath',('"' + $QueuePath + '"')
                                )
                                Write-Log 'ENVIO AUTOMATICO: motor da fila iniciado depois da retoma.'
                            } else { Write-Log 'ERRO: queue-sender.ps1 não encontrado.' }
                            }
                        }
                        break
                    }

                    Write-Log "O limite continua visivel depois do clique em '$bn'."
                }

                if (-not $clickSucceeded) {
                    Write-Log "NENHUM CLIQUE EXECUTADO. Botoes testados: $($attemptedNames -join ', ')."
                } elseif ($after.Limited) {
                    Write-Log "O clique foi enviado, mas a retoma ainda nao foi observada. Vou continuar a monitorizar."
                }
            }
        }
        elseif ($canResume -and $noClickNow -and $readyButtons.Count -gt 0) {
            Write-Log ("MODO SEM CLIQUE: botoes prontos ({0}), mas NoClick esta ativo." -f `
                ((@($readyButtons | ForEach-Object { $_.Name })) -join ' / '))
        }
        elseif ($armed -and $canResume -and $readyButtons.Count -eq 0) {
            Write-Log "RESET PASSOU, mas ainda nao ha botao de retoma adequado, ativo e clicavel. Vou continuar a verificar."
        }
        elseif ($armed -and -not $s.Limited -and -not $canResume) {
            Write-Log "O banner desapareceu antes da janela de retoma. Mantenho a monitorizacao usando a hora de reset guardada."
        }
    }
    catch {
        Write-Log ("ERRO NA VERIFICACAO: " + $_.Exception.Message)
    }

    # Dormir em passos curtos para reagir depressa a pausa/retoma.
    for ($slept = 0; $slept -lt $IntervalSeconds; $slept++) {
        Start-Sleep -Seconds 1
        $c2 = Get-Control
        if ([bool]($c2 -and $c2.paused) -ne $script:wasPaused) { break }
    }
}
