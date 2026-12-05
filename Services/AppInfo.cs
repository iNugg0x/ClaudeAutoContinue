namespace ClaudeAutoContinue.Services;

/// <summary>
/// Nome mostrado ao utilizador (janela, bandeja, notificações, textos traduzidos através de «{app}»).
/// Para mudar o nome da aplicação altere apenas <see cref="Name"/>.
/// Os identificadores internos (pasta de dados, entrada de arranque, mutexes) mantêm-se para não perder dados.
/// </summary>
internal static class AppInfo
{
    public const string Name = "Claude Auto Continue";
}
