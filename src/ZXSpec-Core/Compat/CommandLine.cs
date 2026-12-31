using System.Text;
namespace ZXSpec.Core;

/// <summary>One command-line option. bool options are switches; string[] options may be repeated.</summary>
public abstract class CliOption
{
    protected CliOption(string[] names, string help) { Names = names; Help = help; } public string[] Names { get; } public string Help { get; } public abstract Type ValueType { get; } public abstract void Set(string? text); public bool IsSwitch => ValueType == typeof(bool); internal bool Seen;
    public string Usage => string.Join(", ", Names) + (IsSwitch ? "" : $" <{Names[Names.Length - 1].TrimStart('-')}>");
}
public sealed class CliOption<T> : CliOption
{
    public CliOption(string name, string help) : base(new[] { name }, help) { } public CliOption(string[] names, string help) : base(names, help) { } public override Type ValueType => typeof(T); public T? Value { get; private set; }
    public override void Set(string? text)
    {
        object v; var t = typeof(T); string n = Names[Names.Length - 1];
        if (t == typeof(bool)) v = text == null || (bool.TryParse(text, out var b) ? b : throw new ArgumentException($"{n} is a switch and takes no value.")); else if (text == null || text.Length == 0) throw new ArgumentException($"{n} needs a value."); else if (t == typeof(string)) v = text; else if (t == typeof(int?) || t == typeof(int)) v = int.TryParse(text, out int i) ? i : throw new ArgumentException($"{n} needs a whole number, not '{text}'."); else if (t == typeof(FileInfo)) v = new FileInfo(text); else if (t == typeof(DirectoryInfo)) v = new DirectoryInfo(text); else if (t == typeof(string[])) v = (Value as string[] ?? Array.Empty<string>()).Append(text).ToArray(); else throw new NotSupportedException(t.Name);
        if (Seen && t != typeof(string[]) && t != typeof(bool)) throw new ArgumentException($"{n} was given twice."); Seen = true; Value = (T)v;
    }
}
/// <summary>Command line made of one input file and options, with --help and --version.</summary>
public sealed class CommandLine
{
    readonly string _name, _about, _inputHelp; readonly CliOption[] _options; public CommandLine(string name, string about, string inputHelp, params CliOption[] options) { _name = name; _about = about; _inputHelp = inputHelp; _options = options; } public string Input { get; private set; } = "";
    public static string Version => typeof(CommandLine).Assembly.GetName().Version!.ToString(3);
    /// <summary>The copyright notice from Directory.Build.props, as built into this file.</summary>
    public static string Copyright => typeof(CommandLine).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyCopyrightAttribute), false).OfType<System.Reflection.AssemblyCopyrightAttribute>().FirstOrDefault()?.Copyright ?? "";
    /// <summary>Reads the arguments. Accepts "--name value", "--name=value" and "--name:value". Returns an exit code when there is nothing left to do.</summary>
    public int? Parse(string[] args, TextWriter output, TextWriter error)
    {
        try
        {
            if (args.Any(a => a is "--help" or "--?" or "-h" or "-?" or "/?")) { output.Write(Help()); return 0; } if (args.Contains("--version")) { output.WriteLine(Version); return 0; } bool plain = false;
            for (int i = 0; i < args.Length; i++)
            {
                var a = args[i]; if (a == "--" && !plain) { plain = true; continue; } if (plain || a.Length < 2 || a[0] != '-') { if (Input.Length > 0) throw new ArgumentException($"Only one input file is allowed, but '{a}' was also given."); Input = a; continue; }
                int e = a.IndexOfAny(new[] { '=', ':' }); string n = e < 0 ? a : a.Substring(0, e); string? v = e < 0 ? null : a.Substring(e + 1); var o = Find(n) ?? throw new ArgumentException($"Unknown option '{n}'."); if (v == null && !o.IsSwitch && i + 1 < args.Length && Find(args[i + 1]) == null) v = args[++i]; o.Set(v);
            }
            if (Input.Length == 0) throw new ArgumentException("No input file was given."); return null;
        }
        catch (ArgumentException e) { error.WriteLine($"{_name}: {e.Message}"); error.WriteLine($"Use {_name} --help to see the options."); return 2; }
    }
    CliOption? Find(string n) => _options.FirstOrDefault(o => o.Names.Contains(n));
    public string Help()
    {
        var s = new StringBuilder($"{_name} {Version} - {_about}\n{Copyright}\n\nUsage:\n  {_name} <input> [options]\n\n"); var rows = new List<(string, string)> { ("<input>", _inputHelp) }; rows.AddRange(_options.Select(o => (o.Usage, o.Help))); rows.Add(("--version", "Show the version")); rows.Add(("-h, --help", "Show this help")); int w = rows.Max(r => r.Item1.Length) + 4, width = 100; foreach (var (a, b) in rows) { s.Append("  ").Append(a.PadRight(w - 2)); int col = w; foreach (var word in b.Split(' ')) { if (col + word.Length + 1 > width) { s.Append('\n').Append(' ', w); col = w; } s.Append(word).Append(' '); col += word.Length + 1; } s.Append('\n'); } return s.ToString().Replace(" \n", "\n").Replace("\n", Environment.NewLine);
    }
}
