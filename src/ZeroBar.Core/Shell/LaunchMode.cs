using System.Globalization;

namespace ZeroBar.Core.Shell;

public enum LaunchKind
{
    /// <summary>Sin argumentos: la barra.</summary>
    Bar,
    /// <summary><c>--restore-taskbar [--deep]</c>.</summary>
    RestoreTaskbar,
    /// <summary><c>--watchdog &lt;pid&gt;</c>.</summary>
    Watchdog,
    /// <summary><c>--watchdog-launch &lt;pid&gt;</c>: lanza el watchdog sin relación padre-hijo y sale.</summary>
    WatchdogLaunch,
    /// <summary><c>--quit</c>.</summary>
    Quit,
    /// <summary>Argumentos no reconocidos: no se abre nada y se sale con código 2.</summary>
    Invalid,
}

/// <summary>Modo de arranque según la línea de comandos (SPEC §Invariante de seguridad). Parseo puro.</summary>
public sealed record LaunchMode(LaunchKind Kind, bool Deep = false, int Pid = 0)
{
    public const string RestoreTaskbarArg = "--restore-taskbar", DeepArg = "--deep", WatchdogArg = "--watchdog",
        WatchdogLaunchArg = "--watchdog-launch", QuitArg = "--quit";

    /// <summary>Código de salida de <see cref="LaunchKind.Invalid"/>.</summary>
    public const int InvalidExitCode = 2;

    public static LaunchMode Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.Count == 0) return new(LaunchKind.Bar);

        string verb = args[0];
        if (Is(verb, RestoreTaskbarArg))
        {
            if (args.Count == 1) return new(LaunchKind.RestoreTaskbar);
            return args.Count == 2 && Is(args[1], DeepArg) ? new(LaunchKind.RestoreTaskbar, Deep: true) : Invalid;
        }
        if (Is(verb, QuitArg)) return args.Count == 1 ? new(LaunchKind.Quit) : Invalid;
        if (Is(verb, WatchdogArg) || Is(verb, WatchdogLaunchArg))
        {
            if (args.Count != 2
                || !int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out int pid) || pid <= 0)
                return Invalid;
            return new(Is(verb, WatchdogArg) ? LaunchKind.Watchdog : LaunchKind.WatchdogLaunch, Pid: pid);
        }
        return Invalid;
    }

    private static LaunchMode Invalid => new(LaunchKind.Invalid);

    private static bool Is(string arg, string expected) => string.Equals(arg, expected, StringComparison.OrdinalIgnoreCase);
}
