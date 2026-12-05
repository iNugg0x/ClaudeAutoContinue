using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;

namespace ClaudeAutoContinue.Services;

/// <summary>
/// Tradução da interface. Os textos vivem em Lang\xx.txt (recursos incorporados, formato chave=texto).
/// Ordem de procura: idioma atual → idioma base (pt-BR→pt) → inglês → a própria chave.
/// </summary>
internal static class Loc
{
    private static readonly Dictionary<string, Dictionary<string, string>> Cache = new();
    private static Dictionary<string, string> _en = Load("en");
    private static Dictionary<string, string> _cur = _en;
    private static Dictionary<string, string>? _base;

    public static string Lang { get; private set; } = "en";

    public static void SetLanguage(string code)
    {
        Lang = string.IsNullOrWhiteSpace(code) ? "en" : code;
        _cur = Load(Lang);
        _base = Lang.Contains('-') ? Load(Lang.Split('-')[0]) : null;
    }

    private static Dictionary<string, string> Load(string code)
    {
        if (Cache.TryGetValue(code, out var cached)) return cached;
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"Lang.{code}.txt");
            if (stream is not null)
            {
                using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
                string? line;
                while ((line = reader.ReadLine()) is not null)
                {
                    if (line.Length == 0 || line[0] == '#') continue;
                    var i = line.IndexOf('=');
                    if (i <= 0) continue;
                    map[line[..i].Trim()] = line[(i + 1)..].Replace("\\n", "\n");
                }
            }
        }
        catch { }
        Cache[code] = map;
        return map;
    }

    public static bool Has(string key) => _cur.ContainsKey(key) || (_base?.ContainsKey(key) ?? false) || _en.ContainsKey(key);

    public static string T(string key)
    {
        if (_cur.TryGetValue(key, out var v)) return v.Replace("{app}", AppInfo.Name);
        if (_base is not null && _base.TryGetValue(key, out v)) return v.Replace("{app}", AppInfo.Name);
        if (_en.TryGetValue(key, out v)) return v.Replace("{app}", AppInfo.Name);
        return key;
    }

    public static string T(string key, params object?[] args)
    {
        var template = T(key);
        try { return string.Format(template, args); }
        catch (FormatException) { return template; }
    }

    // ------------------------------------------------------------------ textos guardados em dados

    private sealed record Rule(Regex Pattern, string Key);
    private static readonly List<Rule> Rules = BuildRules();

    private static Rule Exact(string english, string key)
    {
        // Converte "Added to the queue (position {0})" num regex com grupos g0, g1…
        var escaped = Regex.Escape(english);
        escaped = Regex.Replace(escaped, @"\\\{(\d)\}", "(?<g$1>.+?)");
        return new Rule(new Regex("^" + escaped + "$", RegexOptions.Singleline), key);
    }

    private static Rule Engine(string pattern, string key) =>
        new(new Regex(pattern, RegexOptions.Singleline | RegexOptions.IgnoreCase), key);

    private static List<Rule> BuildRules() => new()
    {
        // Resultados e detalhes que a própria app/motor grava em inglês no histórico.
        Exact("Waiting", "qs.waiting"), Exact("Sent", "qs.sent"), Exact("Error", "qs.error"),
        Exact("Uncertain", "e.Uncertain"), Exact("Removed", "e.Removed"), Exact("Limit detected", "st.limitdet"),
        Exact("Click sent", "d.clicksent"), Exact("Sent (user confirmed)", "d.sentuser"), Exact("Re-queued", "d.requeued"),
        Exact("Not sent", "d.notsent"), Exact("Started", "d.started"),
        Exact("Already confirmed earlier (not sent again)", "d.already"),
        Exact("Added to the queue (position {0})", "d.added"),
        Exact("The user confirmed that the message had been sent.", "d.usersent"),
        Exact("The user confirmed that the message was NOT sent and queued it again.", "d.usernot"),
        Exact("New copy of {0}", "d.newcopy"),
        Exact("Found in the sent-message ledger.", "d.ledger"),
        Exact("Confirmed: the message box was emptied after sending.", "d.confirmed"),
        Exact("The send was interrupted before it could be confirmed.", "d.interrupted"),

        // Mensagens de erro do motor de envio (PowerShell, em português).
        Engine(@"^Não foi possível obter o bloqueio da fila", "t.lock"),
        Engine(@"^(Não encontrei o botão de anexar|O menu abriu, mas não encontrei|A janela de seleção de ficheiros não apareceu|Não encontrei o campo do nome do ficheiro)", "t.attach"),
        Engine(@"^Um ou mais ficheiros anexados já não existem", "t.missing"),
        Engine(@"^(A janela do Claude deixou de estar disponível|Não consegui localizar a caixa de mensagem|Os ficheiros foram anexados, mas não consegui voltar)", "t.window"),
        Engine(@"^O texto não foi colado na caixa de mensagem", "t.paste"),
        Engine(@"^(Não consegui confirmar pela acessibilidade|O texto continua na caixa de mensagem)", "t.confirm"),

        // Linhas do motor de monitorização (registo em português).
        Engine(@"^CICLO: limite de tokens voltou", "e.cycle"),
        Engine(@"^LIMITE DETETADO\. Reset previsto: (?<g0>.*?)\. A monitorizar", "e.limdet"),
        Engine(@"^Resume Watcher iniciado \(intervalo (?<g0>\d+)s, buffer (?<g1>\d+)s", "e.started"),
        Engine(@"^MONITORIZACAO PAUSADO", "e.pausedby"),
        Engine(@"^MONITORIZACAO RETOMADA", "e.resumedby"),
        Engine(@"^AVISO: não consegui ler a fila: (?<g0>.*)$", "e.qread"),
        Engine(@"^FILA: Claude está livre", "e.qfree"),
        Engine(@"^FILA: verificada", "e.qchk"),
        Engine(@"^ERRO: queue-sender\.ps1 não encontrado", "e.nosender"),
        Engine(@"^CLIQUE BLOQUEADO", "e.clkblock"),
        Engine(@"^TENTATIVA DE CLIQUE: '(?<g0>.*)'", "e.clkatt"),
        Engine(@"^FALHA: '(?<g0>.*?)' nao aceitou", "e.invfail"),
        Engine(@"^CLIQUE (ENVIADO|EXECUTADO) para '(?<g0>.*?)'", "e.clksent"),
        Engine(@"^O banner de limite ja nao esta visivel depois do clique em '(?<g0>.*?)'", "e.bannergone"),
        Engine(@"^ENVIO AUTOMATICO", "e.autosend"),
        Engine(@"^O limite continua visivel depois do clique em '(?<g0>.*?)'", "e.limstill"),
        Engine(@"^NENHUM CLIQUE EXECUTADO\. Botoes testados: (?<g0>.*?)\.?$", "e.noclick"),
        Engine(@"^O clique foi enviado, mas a retoma", "e.noobserved"),
        Engine(@"^MODO SEM CLIQUE: botoes prontos \((?<g0>.*?)\)", "e.noclickmode"),
        Engine(@"^RESET PASSOU", "e.resetpassed"),
        Engine(@"^O banner desapareceu", "e.bannervan"),
        Engine(@"^ERRO NA VERIFICACAO: (?<g0>.*)$", "e.checkerr"),

        // Linhas do motor de envio da fila.
        Engine(@"^Já existe um envio em curso", "s.running"),
        Engine(@"^Claude Desktop não está aberto", "s.noclaude"),
        Engine(@"^A iniciar envio da fila \(origem: (?<g0>.*?)\)", "s.starting"),
        Engine(@"^Mensagem (?<g0>\S+) já constava como enviada", "s.already"),
        Engine(@"^Mensagem (?<g0>\S+) enviada\.", "s.sent"),
        Engine(@"^Falha na mensagem (?<g0>\S+): envio INCERTO \((?<g1>.*)\)\. Não será repetida", "s.unc"),
        Engine(@"^Falha na mensagem (?<g0>\S+): (?<g1>.*)\. Não será repetida", "s.fail"),
        Engine(@"^Processamento da fila terminado", "s.done"),
        Engine(@"^ERRO: (?<g0>.*)$", "s.err"),
    };

    private static readonly Regex CheckLine = new(
        @"^VERIFICACAO #(?<n>\d+) \| Claude=(?<app>[^|]*?) \| A responder=(?<resp>[^|]*?) \| Limite=(?<lim>[^|]*?) \| Reset=(?<reset>[^|]*?) \| Estado=(?<est>[^|]*?) \| Fila=(?<q>[^|]*?) \| Botoes:",
        RegexOptions.Singleline | RegexOptions.IgnoreCase);

    /// <summary>Traduz um texto gravado nos dados (histórico) ou uma linha do motor; o que não for conhecido fica como está.</summary>
    public static string Data(string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return raw ?? "";
        var text = raw.Trim();

        var c = CheckLine.Match(text);
        if (c.Success)
        {
            var app = c.Groups["app"].Value.Trim().Equals("ABERTO", StringComparison.OrdinalIgnoreCase) ? T("v.open") : T("v.notdet");
            var resp = c.Groups["resp"].Value.Trim().Equals("SIM", StringComparison.OrdinalIgnoreCase) ? T("v.yes") : T("v.no");
            var lim = c.Groups["lim"].Value.Trim().Equals("ATIVO", StringComparison.OrdinalIgnoreCase) ? T("v.limon") : T("v.limoff");
            var q = c.Groups["q"].Value.Contains("SEM", StringComparison.OrdinalIgnoreCase) ? T("v.qnone") : T("v.qpend");
            return T("e.check", c.Groups["n"].Value, app, resp, lim, c.Groups["reset"].Value.Trim(), q);
        }

        foreach (var rule in Rules)
        {
            var m = rule.Pattern.Match(text);
            if (!m.Success) continue;
            var args = new List<object>();
            for (var i = 0; i < 4; i++)
            {
                var g = m.Groups["g" + i];
                if (!g.Success) break;
                args.Add(g.Value);
            }
            return T(rule.Key, args.ToArray());
        }
        return raw;
    }
}
