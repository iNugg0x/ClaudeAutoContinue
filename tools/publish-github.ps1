<#
.SYNOPSIS
  Publica o projeto no GitHub (cria o repositorio, envia o codigo e, opcionalmente, a primeira versao).

.EXAMPLE
  .\tools\publish-github.ps1 -Author "O Teu Nome"
  .\tools\publish-github.ps1 -Author "O Teu Nome" -Release      # tambem cria a tag v<versao> e gera a Release

.NOTES
  Requer o Git. Se tiver o GitHub CLI (gh, https://cli.github.com) com sessao iniciada (gh auth login),
  o repositorio e criado automaticamente. Sem o gh, o script faz o commit e mostra os 2 comandos finais.
#>
param(
    [Parameter(Mandatory = $true)][string]$Author,      # nome que fica na licenca (LICENSE)
    [string]$RepoName = "ClaudeAutoContinue",
    [ValidateSet("public", "private")][string]$Visibility = "public",
    [switch]$Release
)

$ErrorActionPreference = "Stop"
Set-Location (Split-Path -Parent $PSScriptRoot)

if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
    throw "O Git nao esta instalado. Instale-o em https://git-scm.com/download/win e volte a executar."
}

# 1) Nome na licenca
$licensePath = Join-Path (Get-Location) "LICENSE"
$license = Get-Content $licensePath -Raw
if ($license -match "\[O TEU NOME\]") {
    $license -replace "\[O TEU NOME\]", $Author | Set-Content $licensePath -NoNewline -Encoding UTF8
    Write-Host "LICENSE atualizada com o nome: $Author"
}

# 2) Repositorio local + commit
$version = ([xml](Get-Content .\ClaudeAutoContinue.csproj)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not (Test-Path .git)) { git init -b main | Out-Null }
git add -A
git diff --cached --quiet
if ($LASTEXITCODE -ne 0) {
    git commit -m "Claude Auto Continue $version" | Out-Null
    Write-Host "Commit criado."
} else {
    Write-Host "Nada de novo para o commit."
}

# 3) GitHub
$description = "Automatic resume and message queue for Claude Desktop (Windows, 22 languages, 100% local)"
$topics = @("claude", "claude-desktop", "windows", "wpf", "dotnet", "automation", "message-queue", "i18n")
$hasGh = [bool](Get-Command gh -ErrorAction SilentlyContinue)
$ghReady = $false
if ($hasGh) { gh auth status 2>$null | Out-Null; $ghReady = ($LASTEXITCODE -eq 0) }

if ($ghReady) {
    $remote = git remote
    if ($remote -notcontains "origin") {
        gh repo create $RepoName "--$Visibility" --source . --remote origin --push --description $description
    } else {
        git push -u origin main
    }
    foreach ($t in $topics) { gh repo edit --add-topic $t 2>$null | Out-Null }
    Write-Host "Repositorio publicado."
} else {
    Write-Host ""
    Write-Host "GitHub CLI nao encontrado (ou sem sessao). Faca assim:"
    Write-Host "  1. Crie um repositorio VAZIO (sem README nem licenca) em https://github.com/new"
    Write-Host "  2. Execute (troque o URL):"
    Write-Host "       git remote add origin https://github.com/O_SEU_UTILIZADOR/$RepoName.git"
    Write-Host "       git push -u origin main"
}

# 4) Primeira versao (a Action 'Release' compila e anexa o .zip)
if ($Release) {
    $tag = "v$version"
    git tag $tag 2>$null
    if ($ghReady -or (git remote) -contains "origin") {
        git push origin $tag
        Write-Host "Tag $tag enviada: a Release sera gerada pelo GitHub Actions."
    } else {
        Write-Host "Depois do 'git push', envie a tag:  git push origin $tag"
    }
}

Write-Host ""
Write-Host "Falta apenas (no site do GitHub): Settings > General > Social preview > carregar docs\assets\social-preview.png"
