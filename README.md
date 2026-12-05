<div align="center">

<img src="docs/assets/banner.png" alt="Claude Auto Continue — retoma automática e fila de mensagens para o Claude Desktop" width="100%">

<br>

![Versão](https://img.shields.io/badge/vers%C3%A3o-1.0.0-00B050?style=for-the-badge)
![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?style=for-the-badge&logo=windows&logoColor=white)
![.NET](https://img.shields.io/badge/.NET-10-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
![Idiomas](https://img.shields.io/badge/idiomas-22-00B050?style=for-the-badge)
![Local](https://img.shields.io/badge/100%25-local-43C78B?style=for-the-badge)

**[Português](README.md)** · **[English](README.en.md)**

</div>

---

## O que é o Claude Auto Continue

O **Claude Auto Continue** é uma aplicação para Windows que acompanha o **Claude Desktop** e trata de duas coisas aborrecidas por ti:

1. **Retoma automática** — deteta o aviso de limite de utilização e a hora de reposição, espera pelo fim do limite e carrega no botão seguro de retomar (`Continue` / `Try again`).
2. **Fila de mensagens** — escreves as mensagens (com ficheiros anexos) quando te der jeito e o Claude Auto Continue envia-as, uma a uma, quando o Claude estiver livre.

Tudo corre **no teu computador**: definições, fila, anexos e histórico ficam em ficheiros locais e não é usado nenhum serviço externo.

> [!NOTE]
> O Claude Auto Continue é um projeto independente e **não é afiliado, patrocinado nem apoiado pela Anthropic**. «Claude» é uma marca da Anthropic. A aplicação apenas usa os elementos de acessibilidade (UI Automation) que o Claude Desktop expõe no Windows.

## Índice

- [Funcionalidades](#funcionalidades)
- [Como funciona](#como-funciona)
- [Instalação e compilação](#instalação-e-compilação)
- [Primeiros passos](#primeiros-passos)
- [Os separadores](#os-separadores)
- [Proteção contra duplicados](#proteção-contra-duplicados)
- [Atalhos globais](#atalhos-globais)
- [Idiomas](#idiomas)
- [Temas e aparência](#temas-e-aparência)
- [Dados, privacidade e registo](#dados-privacidade-e-registo)
- [Estrutura do projeto](#estrutura-do-projeto)
- [Resolução de problemas](#resolução-de-problemas)
- [Limitações conhecidas](#limitações-conhecidas)
- [Contribuir](#contribuir) · [Licença](#licença)

<!--
CAPTURAS DE ECRÃ — tira-as no Windows, guarda-as em docs/screenshots/ e descomenta este bloco:

## Capturas de ecrã

| Monitorização | Escrita automática |
|:--:|:--:|
| ![Monitorização](docs/screenshots/monitoring.png) | ![Escrita automática](docs/screenshots/auto-write.png) |
| **Histórico** | **Definições** |
| ![Histórico](docs/screenshots/history.png) | ![Definições](docs/screenshots/settings.png) |
-->

## Funcionalidades

| | |
|---|---|
| 🔎 **Monitorização** | Verifica o Claude em segundo plano (de 30 a 120 s), mostra o estado, a contagem decrescente até à reposição, o número de verificações e de cliques. |
| 🖱️ **Cliques seguros** | Só clica nos botões de retoma do Claude, e **só depois** de o aviso de limite desaparecer. Os cliques automáticos podem ser desligados. |
| 📨 **Fila de mensagens** | Várias mensagens, com vários anexos cada, reordenáveis. A fila sobrevive a reinícios do Windows. |
| 🛡️ **Sem duplicados** | Um envio que não possa ser confirmado nunca é repetido automaticamente. |
| 🧾 **Histórico e estatísticas** | Registo de tudo o que aconteceu, com pesquisa, filtros e exportação para CSV. |
| 📋 **Modelos** | Mensagens reutilizáveis para usar com um clique. |
| 🔔 **Bandeja do sistema** | Corre em segundo plano; notificações do Windows para limite reposto, mensagem enviada, resposta terminada e erros. |
| ⌨️ **Atalhos globais** | Pausar, retomar, mostrar/ocultar e parar tudo, mesmo com a janela escondida. |
| 🚀 **Arranque com o Windows** | Opcional, sem administrador; pode também iniciar o Claude Desktop contigo. |
| 🌍 **22 idiomas** | Toda a interface muda de idioma na hora, incluindo a atividade recente e o histórico. |
| 🎨 **Temas** | Preto (predefinição) e Branco. |

## Como funciona

<p align="center">
  <img src="docs/assets/how-it-works.png" alt="Fluxo: monitorizar, detetar o limite, esperar pela reposição, retomar e enviar a fila" width="100%">
</p>

1. **Monitoriza** — de X em X segundos lê a janela do Claude Desktop e distingue três situações: *a responder*, *limite ativo* e *sem limite visível*.
2. **Deteta o limite** — lê o aviso de limite e a hora de reposição (reconhece os avisos em português e em inglês, por exemplo `Paused: Your free usage returns at 4:10 PM`, e converte AM/PM para a hora local do Windows).
3. **Espera pela reposição** — contagem decrescente na aplicação, mais a espera configurada (0, 15, 30 ou 60 s). Mesmo depois da hora prevista, **não clica enquanto o aviso continuar visível**.
4. **Retoma** — clica no botão seguro de retoma e confirma que o aviso desapareceu.
5. **Envia a fila** — se o envio automático estiver ativo, o Claude estiver aberto, sem limite visível e sem resposta em curso, envia as mensagens pendentes, uma de cada vez. Durante o envio da fila, os cliques automáticos de retoma ficam suspensos até ser detetado um novo limite.

> A deteção depende dos nomes e controlos de acessibilidade da versão instalada do Claude Desktop. Convém validá-la no teu computador, sobretudo depois de atualizações do Claude.

## Instalação e compilação

**Já compilado:** descarrega o `.zip` mais recente em **Releases** (aqui no GitHub), extrai-o para uma pasta e abre o `ClaudeAutoContinue.exe`.

**Compilar tu mesmo — requisitos:** Windows 10 ou 11 (x64) e o [.NET 10 SDK](https://dotnet.microsoft.com/download). Não precisas de privilégios de administrador para usar a aplicação.

Num PowerShell, na pasta do projeto:

```powershell
.\windows\build-exe.ps1
```

ou, diretamente:

```powershell
dotnet publish .\ClaudeAutoContinue.csproj -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true
```

O executável fica em:

```text
bin\Release\net10.0-windows\win-x64\publish\ClaudeAutoContinue.exe
```

> [!IMPORTANT]
> A pasta `windows\` tem de acompanhar o executável: contém os motores `resume-watcher.ps1` e `queue-sender.ps1` e o ícone. As traduções (`Lang\*.txt`) já vão **dentro** do `.exe`.

## Primeiros passos

1. Abre o **Claude Desktop** e inicia sessão.
2. Abre o **Claude Auto Continue** e vai ao separador **Monitorização** → **Iniciar monitorização**.
3. (Opcional) No separador **Escrita automática**, escreve mensagens, anexa ficheiros e carrega em **Adicionar à fila**. Deixa ativa a opção *Enviar automaticamente quando o Claude estiver disponível*.
4. Podes fechar a janela: o Claude Auto Continue continua na bandeja do sistema. Para sair de vez usa **Sair por completo** (menu da bandeja ou *Ficheiro → Sair*).

Abrir o Claude Auto Continue uma segunda vez apenas traz a janela já aberta para a frente (instância única).

## Os separadores

| Separador | Para que serve |
|---|---|
| **Monitorização** | Iniciar, parar, pausar e retomar. Mostra o estado, a contagem decrescente, o intervalo de verificação (30/60/90/120 s), a espera após a reposição (0/15/30/60 s), o interruptor dos cliques automáticos e a atividade recente. |
| **Escrita automática** | Compor mensagens, anexar ficheiros e gerir a fila (subir, descer, remover, limpar enviadas, *Enviar agora*, *Marcar como enviada*, *Recolocar na fila*). Estados: À espera, A enviar, Enviada, Erro e Incerta. |
| **Histórico** | Tudo o que aconteceu (em fila, tentativas, envios, erros, cliques, limites…) com data/hora, origem (**Manual** = ação tua, **Automática** = monitorização) e resultado. Pesquisa, filtros por evento/origem/período, detalhe por mensagem e **Exportar CSV**. |
| **Estatísticas** | Contagens calculadas localmente a partir do histórico e da fila. |
| **Modelos** | Uma biblioteca de mensagens prontas — ver abaixo. |
| **Definições** | Idioma, temas, arranque com o Windows, notificações e atalhos globais. |
| **Sobre** | Versão, pastas de dados e do registo (com botões para as abrir). |

### Modelos (Templates)

Serve para guardares as mensagens que usas muitas vezes (por exemplo «Continua», um *prompt* grande ou um conjunto de instruções) e reutilizá-las com um clique, sem voltar a escrever.

- **Guardar:** dá um nome, escreve o texto e carrega em **Guardar modelo**.
- **Usar na Escrita automática:** passa o texto para a caixa de escrita para o poderes editar antes de enviar.
- **Adicionar à fila:** coloca o modelo diretamente na fila de envio.
- **Novo / Eliminar:** cria um modelo em branco ou apaga o selecionado.

## Proteção contra duplicados

- Cada mensagem tem um identificador único; os envios **confirmados** ficam num registo permanente (`sent-ledger.jsonl`).
- Antes de carregar em Enter, o motor confirma que o texto foi mesmo colado — uma caixa vazia não é confundida com «enviada».
- Se o envio foi iniciado mas **não pôde ser confirmado** (ou se o programa/PC parou a meio), a mensagem fica **Incerta** e **nunca** é reenviada sozinha. A aplicação pergunta: *foi enviada* / *não foi enviada (voltar à fila)* / *decidir depois*.
- Só corre um envio de cada vez (*mutex*), e o motor só grava o item que altera, sem apagar mensagens adicionadas entretanto.

## Atalhos globais

Funcionam com a janela escondida e são personalizáveis em **Definições → Atalhos globais**.

| Ação | Predefinição |
|---|---|
| Pausar monitorização | `Ctrl+Alt+Shift+P` |
| Retomar monitorização | `Ctrl+Alt+Shift+R` |
| Mostrar / ocultar janela | `Ctrl+Alt+Shift+H` |
| Alternar envio automático | `Ctrl+Alt+Shift+A` |
| Parar todas as ações automáticas | `Ctrl+Alt+Shift+X` |

Regras: pelo menos dois modificadores; combinações reservadas (Windows, atalhos do Claude Desktop/Electron) e `Ctrl+Alt+letra` (que é AltGr em muitos teclados) são recusadas; se outro programa já usar a combinação, a aplicação avisa. *Parar todas as ações* termina a monitorização e qualquer envio em curso.

## Idiomas

A interface começa em inglês. Em **Definições → Idioma** escolhes um dos 22 idiomas; a mudança é imediata e fica guardada.

| | | | |
|---|---|---|---|
| `en` English | `pt` Português | `pt-BR` Português (Brasil) | `fr` Français |
| `es` Español | `ar` العربية | `pl` Polski | `el` Ελληνικά |
| `tr` Türkçe | `sv` Svenska | `ru` Русский | `uk` Українська |
| `de` Deutsch | `it` Italiano | `nl` Nederlands | `ja` 日本語 |
| `ko` 한국어 | `zh` 中文 | `cs` Čeština | `ro` Română |
| `hu` Magyar | `id` Bahasa Indonesia | | |

Traduz-se **tudo**: menus, separadores, botões, listas, estados, a atividade recente, o histórico, as estatísticas, a bandeja do sistema, as notificações e os diálogos. As linhas do motor de monitorização (escritas em português) são traduzidas na hora para o idioma escolhido. Em árabe a janela passa a ler-se da direita para a esquerda.

**Corrigir ou acrescentar traduções:** os textos estão em `Lang\<código>.txt`, no formato `chave=texto` (`\n` = nova linha; `{0}`, `{1}` = valores inseridos). Se uma chave faltar, a aplicação usa o idioma base (`pt-BR` → `pt`) e depois o inglês. Para um idioma novo, copia `Lang\en.txt`, traduz e acrescenta-o à lista em `MainWindow.Language.cs`.

## Temas e aparência

Em **Definições → Temas** escolhes **Branco** ou **Preto** (predefinição); a escolha é imediata e fica guardada. A paleta escura (Delquen) usa fundo `#252525`, painéis `#303030`, botões `#414141`, texto `#F0F0F0` / `#B8B8B8`, destaque `#00B050` e contornos `#666666`. As caixas de texto acompanham o tema (escuras no tema preto).

## Dados, privacidade e registo

Nada sai do teu computador.

| Ficheiro / pasta | Conteúdo |
|---|---|
| `%LOCALAPPDATA%\ClaudeAutoContinue\settings.json` | Definições (idioma, tema, notificações, atalhos…) |
| `…\queue.json` | A fila (ordem, estado, tentativas) |
| `…\attachments\<id>\` | Cópias dos anexos — a fila não depende dos ficheiros originais |
| `…\history.jsonl` | Histórico de eventos |
| `…\sent-ledger.jsonl` | Registo permanente dos envios confirmados |
| `…\templates.json` | Modelos de mensagem |
| `…\control.json` | Pausa / envio automático em tempo real |
| `%USERPROFILE%\.cache\claude-ac\resume-watcher.log` | Registo do motor de monitorização (texto original) |

**Arranque com o Windows** (Definições → *Arranque e segundo plano*): usa a chave `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` — por utilizador, sem administrador. Há duas opções independentes: iniciar o Claude Auto Continue (`--minimized`, arranca na bandeja e retoma a monitorização se estava ativa) e iniciar o Claude Desktop (`--start-claude-only`, usa o mecanismo normal do Windows, confirma que ficou a correr e termina). Nenhum ficheiro do Claude é alterado.

## Estrutura do projeto

```text
ClaudeAutoContinue/
├── ClaudeAutoContinue.csproj            Projeto .NET 10 (WPF + WinForms para o ícone da bandeja)
├── App.xaml / .cs            Arranque, tema, instância única
├── MainWindow.xaml           Interface (todos os textos têm um Uid de tradução)
├── MainWindow*.cs            Lógica: monitorização, fila, histórico, definições, idiomas
├── Services/                 Loc (traduções), modelos, ficheiros, bandeja, atalhos, arranque
├── Lang/                     Traduções (en.txt, pt.txt, … 22 ficheiros)
│   └── src/                  Fontes das traduções + build.py (valida e gera os .txt)
├── windows/
│   ├── resume-watcher.ps1    Motor de monitorização
│   ├── queue-sender.ps1      Motor de envio da fila
│   ├── build-exe.ps1         Script de compilação
│   └── claude-ac.ico           Ícone da aplicação e da bandeja
├── docs/assets/              Logo, banner e diagrama deste README
└── tools/make-branding.py    Gera o logo, o ícone, o banner e o diagrama
```

Para refazer o logo, o ícone e as imagens do README: `pip install pillow` e depois `python tools/make-branding.py`.

## Resolução de problemas

<details>
<summary><b>Não clica em «Continue» / «Try again»</b></summary>

O aviso de limite ainda está visível (o Claude Auto Continue espera por ele desaparecer) ou os cliques automáticos estão desligados. Vê o separador **Monitorização** e o registo em `%USERPROFILE%\.cache\claude-ac\resume-watcher.log`. Após uma atualização do Claude Desktop os nomes dos controlos podem ter mudado.
</details>

<details>
<summary><b>Uma mensagem ficou «Incerta»</b></summary>

É propositado: o Claude Auto Continue não conseguiu confirmar o envio e, para não duplicar, não repete. Abre a conversa no Claude Desktop e usa **Marcar como enviada** ou **Recolocar na fila**.
</details>

<details>
<summary><b>«Erro» ao anexar ficheiros</b></summary>

O menu de anexos e a janela de seleção de ficheiros do Claude podem variar com a versão e o idioma do Claude. Se um passo não puder ser confirmado, a mensagem fica em erro e não é reenviada sozinha.
</details>

<details>
<summary><b>«Iniciar o Claude Desktop com o Windows» não funciona</b></summary>

Esta opção procura a versão do Claude Desktop da **Microsoft Store**. Se não estiver instalada, a aplicação avisa que não a encontrou.
</details>

<details>
<summary><b>Os botões Sim / Não dos avisos estão noutro idioma</b></summary>

Esses botões são do próprio Windows e seguem o idioma do sistema, não o da aplicação.
</details>

<details>
<summary><b>O Windows SmartScreen avisa ao abrir o .exe</b></summary>

O executável compilado por ti não está assinado digitalmente. Podes continuar em *Mais informações → Executar mesmo assim*, ou assiná-lo com o teu certificado.
</details>

## Limitações conhecidas

- Só Windows (usa UI Automation, `RegisterHotKey` e o registo do Windows).
- A automação depende da interface de acessibilidade do Claude Desktop e pode precisar de ajustes após atualizações.
- O Claude Auto Continue não consulta o saldo exato de tokens: só vê se o aviso de limite está, ou não, visível.
- O ficheiro de registo do motor (PowerShell) fica no texto original; só o que a aplicação mostra é traduzido.

## Contribuir

Sugestões, correções de traduções e *pull requests* são bem-vindos — vê o [CONTRIBUTING.md](CONTRIBUTING.md) e usa os modelos de *issues*. O histórico de alterações está no [CHANGELOG.md](CHANGELOG.md).

## Licença

[MIT](LICENSE).


## Instalador para Windows

A versão oficial para utilizadores finais é distribuída como `ClaudeAutoContinue-1.0.0-Setup.exe` na página **GitHub Releases**. O instalador é criado com Inno Setup, instala por utilizador (sem pedir permissões de administrador), cria atalhos e disponibiliza um desinstalador no Windows. As definições, fila, histórico e anexos do utilizador ficam fora da pasta de instalação e não são removidos durante a desinstalação.

### Criar o instalador localmente

Requisitos: .NET 10 SDK e Inno Setup 6.

Execute no PowerShell, a partir da pasta do projeto:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File ".\windows\build-installer.ps1"
```

O instalador será criado em `artifacts\ClaudeAutoContinue-1.0.0-Setup.exe`.
