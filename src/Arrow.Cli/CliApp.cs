using System.CommandLine;
using System.CommandLine.Help;
using System.CommandLine.Invocation;
using Arrow.Business.UseCases;
using Arrow.Cli.Commands;
using Arrow.Cli.Protocol;
using Arrow.Cli.Rendering;
using Arrow.Cli.Repl;
using Arrow.Common.Config;
using Arrow.Common.Errors;
using Arrow.Common.Logging;
using Microsoft.Extensions.DependencyInjection;

namespace Arrow.Cli;

/// <summary>What a command needs while it runs.</summary>
public sealed record CommandContext(
    GlobalOptions Globals,
    CliConsole Console,
    IRenderer Renderer,
    ErrorCatalog Catalog,
    IAppLog Log,
    IServiceProvider Services)
{
    /// <summary>The project of the current folder, used by the project layer of the configuration.</summary>
    public string ProjectRoot => Console.CurrentDirectory;

    /// <summary>
    /// True when the command may ask questions: a keyboard without <c>--json</c> (P08 §4.3), or the VS Code extension through
    /// <c>--protocol</c> (P12 §3.3).
    /// </summary>
    public bool CanPrompt => Globals.Protocol || (Console.HasKeyboard && !Globals.Json);

    public T Get<T>() where T : notnull => Services.GetRequiredService<T>();
}

/// <summary>
/// The <c>arrow</c> command line (P08): global options, commands, rendering mode, error output and exit codes.
/// </summary>
public sealed class CliApp
{
    /// <summary>Name shown in help and error hints.</summary>
    public const string CommandName = "arrow";

    /// <summary>Environment variable with the rules file of the fake model (P11 §3.2).</summary>
    public const string FakeLlmVariable = "ARROW_FAKE_LLM";

    /// <summary>The rules file of the fake model, or null when <see cref="FakeLlmVariable"/> is not set.</summary>
    public static string? FakeLlmRules(IReadOnlyDictionary<string, string?> environment) =>
        environment.GetValueOrDefault(FakeLlmVariable) is { Length: > 0 } path ? Path.GetFullPath(path) : null;

    /// <summary>Version written into <c>run.json</c> (<c>arrow_version</c>).</summary>
    /// <remarks>The informational version keeps a pre-release suffix such as <c>-rc.1</c>, which the assembly version drops.</remarks>
    public static string Version { get; } =
        typeof(CliApp).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion.Split('+')[0]
        ?? typeof(CliApp).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    /// <summary>Short commit of the build; <c>unknown</c> when it was built without git.</summary>
    public static string Commit { get; } = Metadata("ArrowCommit");

    /// <summary>UTC date of the build, <c>yyyy-MM-dd</c>.</summary>
    public static string BuildDate { get; } = Metadata("ArrowBuildDate");

    /// <summary>What <c>arrow --version</c> prints (P11 §7): version, commit and build date.</summary>
    public static string VersionLine => $"{CommandName} {Version} (commit {Commit}, build {BuildDate})";

    private static string Metadata(string key) =>
        typeof(CliApp).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
            .OfType<System.Reflection.AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == key)?.Value ?? "unknown";

    /// <summary>The action of <c>--version</c>.</summary>
    private sealed class PrintVersion : SynchronousCommandLineAction
    {
        public override int Invoke(ParseResult parseResult)
        {
            parseResult.InvocationConfiguration.Output.WriteLine(VersionLine);
            return 0;
        }
    }

    private readonly CliConsole _console;
    private readonly Func<CliConsole, GlobalOptions, IServiceProvider> _compose;

    private readonly Option<bool> _plain = new("--plain") { Description = "Không màu, ký hiệu ASCII", Recursive = true };
    private readonly Option<bool> _json = new("--json") { Description = "In kết quả dạng JSON ra stdout", Recursive = true };
    private readonly Option<bool> _verbose = new("--verbose", "-v") { Description = "In thêm log chi tiết ra stderr", Recursive = true };
    private readonly Option<bool> _yes = new("--yes", "-y") { Description = "Đồng ý mọi câu hỏi", Recursive = true };
    private readonly Option<string?> _home = new("--home") { Description = "Thư mục dữ liệu, thay cho ARROW_HOME", Recursive = true };

    // Hidden: only the VS Code extension uses it (P12 §3).
    private readonly Option<string?> _protocol = CreateProtocolOption();

    private static Option<string?> CreateProtocolOption()
    {
        var option = new Option<string?>("--protocol") { Description = "Giao thức JSON Lines cho extension VS Code", Recursive = true, Hidden = true };
        option.AcceptOnlyFromAmong(ProtocolChannel.Format);
        return option;
    }

    /// <param name="console">Streams and environment; tests pass their own.</param>
    /// <param name="compose">Builds the services; defaults to <see cref="CompositionRoot"/>.</param>
    public CliApp(CliConsole console, Func<CliConsole, GlobalOptions, IServiceProvider>? compose = null)
    {
        _console = console;
        _compose = compose ?? ((c, g) => CompositionRoot.Build(c, g));
    }

    /// <summary>Parses <paramref name="args"/>, runs the command and returns the exit code of P08 §8.</summary>
    public async Task<int> RunAsync(string[] args, CancellationToken ct)
    {
        var root = BuildCommands();
        var parse = root.Parse(args);
        var configuration = new InvocationConfiguration { Output = _console.Out, Error = _console.Error, EnableDefaultExceptionHandler = false };

        if (parse.Action is ParseErrorAction)
        {
            IRenderer renderer = args.Contains("--protocol")
                ? new ProtocolRenderer(new ProtocolChannel(TextReader.Null, _console.Out))
                : new Renderer(RenderMode.Plain, _console.Out, _console.Error);
            var catalog = ErrorCatalog.For(null);
            var help = string.Join(' ', [CommandName, .. CommandPath(parse.CommandResult), "--help"]);
            var detail = string.Join(" ", parse.Errors.Select(e => e.Message).Distinct(StringComparer.Ordinal));
            renderer.Error(catalog.Describe(ErrorCodes.CliArgs, detail, new Dictionary<string, string> { ["help_command"] = help }));
            return ExitCodes.Usage;
        }

        return await parse.InvokeAsync(configuration, ct).ConfigureAwait(false);
    }

    private Command BuildCommands()
    {
        // A plain Command named "arrow" rather than RootCommand, whose name would be the assembly name (Arrow.Cli).
        // The command name is arrow and the package ArrowDev (Chính, 15/11/2026).
        var root = new Command(CommandName, "ARROW: sinh unit test Java bằng LLM, xác minh trên build thật và sửa tự động.");
        root.Options.Add(new HelpOption());
        root.Options.Add(new VersionOption { Action = new PrintVersion() });
        foreach (var option in new Option[] { _plain, _json, _verbose, _yes, _home, _protocol })
        {
            root.Options.Add(option);
        }

        root.Subcommands.Add(SetupCommand.Build(this));
        root.Subcommands.Add(ModelsCommand.Build(this));
        root.Subcommands.Add(GenCommand.Build(this));
        root.Subcommands.Add(InspectCommand.Build(this));
        root.Subcommands.Add(ToolsCommand.Build(this));
        root.Subcommands.Add(ShowCommand.BuildHistory(this));
        root.Subcommands.Add(ShowCommand.BuildShow(this));
        root.Subcommands.Add(DoctorCommand.Build(this));
        root.Subcommands.Add(ConfigCommand.Build(this));
        root.Subcommands.Add(PromptsCommand.Build(this));
        root.Subcommands.Add(SecretsCommand.Build(this));

        // "arrow" alone opens the interactive session (P08 §5); without a keyboard, with --json, or inside a session (a line of
        // options only), it shows the help.
        root.SetAction((parse, ct) => _console.HasKeyboard && !parse.GetValue(_json) && parse.GetValue(_protocol) is null && _session is null
            ? Execute(parse, ct, (context, token) => SessionAsync(context, token))
            : root.Parse(["--help"]).InvokeAsync(new InvocationConfiguration { Output = _console.Out, Error = _console.Error }, ct));
        return root;
    }

    /// <summary>
    /// Ctrl+C from the console (P08 §5.4): inside the interactive session it cancels the running command and returns true; otherwise
    /// false, and the caller cancels the whole process.
    /// </summary>
    public bool Interrupt() => _session?.Interrupt() ?? false;

    private InteractiveSession? _session;

    private async Task<int> SessionAsync(CommandContext context, CancellationToken ct)
    {
        var globals = context.Globals;
        string[] passThrough = [.. globals.Home is { } h ? new[] { "--home", h } : [], .. globals.Plain ? new[] { "--plain" } : [], .. globals.Verbose ? new[] { "--verbose" } : []];
        await SetupCommand.OfferFirstRunAsync(context, ct).ConfigureAwait(false);
        var sessionUseCase = context.Get<ISessionUseCase>();
        InteractiveSession? session = null;
        var editor = new LineEditor(new ConsoleKeySource(), _console.Out, sessionUseCase.HistoryFile, line => session!.Complete(line));
        session = new InteractiveSession(sessionUseCase, editor, context.Renderer, new SpectreClassPicker(),
            (args, token) => RunAsync([.. args, .. passThrough], token), _console.CurrentDirectory, Version);
        _session = session;
        try
        {
            return await session.RunAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _session = null;
        }
    }

    /// <summary>
    /// Runs one command body with its context and turns failures into output and exit codes:
    /// coded errors print code, message and hint (exit 2); Ctrl+C exits 3; anything else is logged with its stack trace (exit 4).
    /// </summary>
    internal async Task<int> Execute(ParseResult parse, CancellationToken ct, Func<CommandContext, CancellationToken, Task<int>> body)
    {
        var globals = new GlobalOptions(parse.GetValue(_plain), parse.GetValue(_json), parse.GetValue(_verbose), parse.GetValue(_yes), parse.GetValue(_home),
            parse.GetValue(_protocol) is not null);
        var services = _compose(_console, globals);
        // {"t":"cancel"} on stdin cancels like Ctrl+C (P12 §3.4).
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(ct);
        ct = cancel.Token;
        try
        {
            var log = services.GetRequiredService<IAppLog>();
            var (color, language) = UiSettings(services);
            IRenderer renderer;
            if (globals.Protocol)
            {
                var channel = services.GetRequiredService<ProtocolChannel>();
                channel.Send("hello", new { protocol = ProtocolChannel.Version, version = Version, commit = Commit });
                channel.OnCancel(() =>
                {
                    try
                    {
                        cancel.Cancel();
                    }
                    catch (ObjectDisposedException)
                    {
                        // The command has already ended.
                    }
                });
                renderer = new ProtocolRenderer(channel);
            }
            else
            {
                renderer = new Renderer(
                    RenderModes.Select(globals.Plain, globals.Json, _console.IsOutputRedirected, _console.Environment.GetValueOrDefault("NO_COLOR"), color),
                    _console.Out,
                    _console.Error);
            }

            var context = new CommandContext(globals, _console, renderer, ErrorCatalog.For(language), log, services);
            log.Info("arrow " + string.Join(' ', parse.Tokens.Select(t => t.Value)));
            if (FakeLlmRules(_console.Environment) is { } fake)
            {
                // P11 §3.2: a run on the fake model must never be taken for a real one.
                renderer.Warn("FAKE LLM: các lượt gọi model đọc từ " + fake);
            }

            try
            {
                return await body(context, ct).ConfigureAwait(false);
            }
            catch (ArrowException ex)
            {
                log.Warning($"{ex.Code}: {ex.Message}");
                renderer.Error(context.Catalog.Describe(ex));
                return ExitCodes.For(ex);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                renderer.Warn("Đã huỷ.");
                return ExitCodes.Cancelled;
            }
            catch (Exception ex)
            {
                log.Error("Unexpected exception", ex);
                renderer.Error(context.Catalog.Describe(ErrorCodes.CliInternal, args: new Dictionary<string, string> { ["log_path"] = log.FilePath }));
                return ExitCodes.Internal;
            }
        }
        finally
        {
            (services as IDisposable)?.Dispose();
        }
    }

    /// <summary>Colors and language from the configuration; a broken configuration falls back to the defaults here.</summary>
    private (ColorMode Color, string Language) UiSettings(IServiceProvider services)
    {
        try
        {
            var ui = services.GetRequiredService<ConfigUseCase>().List(_console.CurrentDirectory).Effective.Config.Ui;
            return (ui.Color, ui.Language);
        }
        catch (ArrowException)
        {
            return (ColorMode.Auto, ErrorCatalog.DefaultLanguage);
        }
    }

    private static IEnumerable<string> CommandPath(System.CommandLine.Parsing.CommandResult? result)
    {
        var names = new Stack<string>();
        for (var current = result; current?.Parent is not null; current = current.Parent as System.CommandLine.Parsing.CommandResult)
        {
            names.Push(current.Command.Name);
        }

        return names;
    }
}
