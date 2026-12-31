using ZXSpec.Core.Basic;
namespace ZXSpec.Core.Compiler;

/// <summary>A problem found while compiling, tied to a source line (1-based) and BASIC line number.</summary>
public sealed record Diagnostic(bool IsError, int SourceLine, int BasicLine, string Message)
{ public override string ToString() => $"{(IsError ? "error" : "warning")}: {(SourceLine > 0 ? $"source line {SourceLine}" : "program")}{(BasicLine >= 0 ? $" (BASIC {BasicLine})" : "")}: {Message}"; }
public sealed class CompileException : Exception { public int SourceLine; public CompileException(string m, int line = 0) : base(m) { SourceLine = line; } }

// ---- expressions ----
public abstract record Expr { public abstract bool IsString { get; } }
public sealed record NumExpr(double Value) : Expr { public override bool IsString => false; }
public sealed record StrExpr(byte[] Bytes) : Expr { public override bool IsString => true; }
public sealed record VarExpr(string Name) : Expr { public override bool IsString => Name.EndsWith('$'); }
public sealed record IndexExpr(string Name, List<Expr> Args) : Expr { public override bool IsString => false; }
/// <summary>Element of a string array, with an optional slice on the last subscript.</summary>
public sealed record StrIndexExpr(string Name, List<Expr> Args, Expr? From, Expr? To, bool HasSlice) : Expr { public override bool IsString => true; }
/// <summary>String slice. A single subscript a$(n) sets Single and uses From.</summary>
public sealed record SliceExpr(Expr Source, Expr? From, Expr? To, bool Single) : Expr { public override bool IsString => true; }
public sealed record NegExpr(Expr A) : Expr { public override bool IsString => false; }
public sealed record NotExpr(Expr A) : Expr { public override bool IsString => false; }
public sealed record BinExpr(string Op, Expr A, Expr B) : Expr { public override bool IsString => Op is "+" or "AND" && A.IsString; }
/// <summary>One-argument function named by its keyword.</summary>
public sealed record FuncExpr(string Name, Expr A) : Expr { public override bool IsString => Name.EndsWith('$'); }
public sealed record RndExpr : Expr { public override bool IsString => false; }
public sealed record InkeyExpr(Expr? Stream) : Expr { public override bool IsString => true; }
public sealed record PairExpr(string Name, Expr A, Expr B) : Expr { public override bool IsString => Name == "SCREEN$"; }
public sealed record FnExpr(string Name, List<Expr> Args) : Expr { public override bool IsString => Name.EndsWith('$'); }
/// <summary>@name: the address of an asset or assembly label.</summary>
public sealed record AddressExpr(string Name) : Expr { public override bool IsString => false; }

// ---- statements ----
public abstract record Stmt { public int Src; public int Line; }
public sealed record LetStmt(Expr Target, Expr Value) : Stmt;
public sealed record PrintItem(string Kind, Expr? A = null, Expr? B = null);
public sealed record PrintStmt(int Stream, List<PrintItem> Items) : Stmt;
public sealed record InputStmt(List<PrintItem> Items) : Stmt;
public sealed record JumpTarget(Expr? Number, string? Label);
public sealed record GotoStmt(JumpTarget Target) : Stmt;
public sealed record GosubStmt(JumpTarget Target) : Stmt;
public sealed record RestoreStmt(JumpTarget? Target) : Stmt;
public sealed record RunStmt(JumpTarget? Target) : Stmt;
public sealed record IfStmt(Expr Cond) : Stmt;
public sealed record ForStmt(string Var, Expr From, Expr To, Expr? Step) : Stmt;
public sealed record NextStmt(string Var) : Stmt;
public sealed record DimStmt(string Name, List<Expr> Dims) : Stmt;
public sealed record ReadStmt(List<Expr> Targets) : Stmt;
public sealed record DataStmt(List<Expr> Items) : Stmt;
public sealed record DefFnStmt(string Name, List<string> Params, Expr Body) : Stmt;
public sealed record ColourStmt(string Name, Expr Value) : Stmt;
/// <summary>PLOT, DRAW and CIRCLE with optional embedded colours.</summary>
public sealed record GraphicsStmt(string Name, List<PrintItem> Colours, List<Expr> Args) : Stmt;
/// <summary>Any command whose operands are plain expressions (POKE, BEEP, PAUSE, OUT, SPRITE ...).</summary>
public sealed record SimpleStmt(string Name, List<Expr> Args) : Stmt;
public sealed record TapeStmt(string Command, Expr Name, string Kind, List<Expr> Args, string? Array) : Stmt;
public sealed record RemStmt(byte[] Bytes) : Stmt;
public sealed record AsmStmt(List<string> Lines, int FirstSrc) : Stmt;
public sealed record AssetStmt(string Kind, string Name, string Ref, List<Expr> Args) : Stmt;

public sealed class SourceLine { public int Number; public bool Numbered; public string? Label; public int Src; public List<Stmt> Stmts = new(); }

/// <summary>Binary asset declared with #SPRITE, #UDG, #MAP or #INCBIN.</summary>
public sealed class Asset { public string Kind = "", Name = ""; public byte[] Data = Array.Empty<byte>(); public int Bank = -1, Width, Height, Src; public string Info = ""; }

public sealed class ParsedProgram
{
    public List<SourceLine> Lines { get; } = new(); public List<Asset> Assets { get; } = new(); public Dictionary<string, string> Types { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string? AllType; public int? Org; public string? Model; public byte[]? Screen; public bool? Break; public List<(int Bank, List<string> Lines, int Src)> BankAsm { get; } = new(); public List<Diagnostic> Diagnostics { get; } = new();
    /// <summary>Every REM line, with the address of its text in the original program.</summary>
    public List<RemLine> Rems { get; } = new();
    /// <summary>Files that follow the program on its tape, from #BLOCK and #BLOCKS.</summary>
    public List<ZXSpec.Core.Formats.MediaFile> Blocks { get; } = new(); /// <summary>Memory to stay out of, from #RESERVE.</summary>
    public List<Obstacle> Reserved { get; } = new();
}
