// .NET Framework 4.8 lacks a few types that the C# compiler looks for by name. Declaring them here lets the suite use
// current C# while depending on nothing but what is already part of Windows.
namespace System.Runtime.CompilerServices
{
    /// <summary>Lets the compiler accept init-only properties.</summary>
    public static class IsExternalInit { }
    [AttributeUsage(AttributeTargets.All, AllowMultiple = true, Inherited = false)] public sealed class CompilerFeatureRequiredAttribute : Attribute { public CompilerFeatureRequiredAttribute(string featureName) => FeatureName = featureName; public string FeatureName { get; } public bool IsOptional { get; init; } }
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Field | AttributeTargets.Property, Inherited = false)] public sealed class RequiredMemberAttribute : Attribute { }
}
namespace System.Diagnostics.CodeAnalysis
{
    [AttributeUsage(AttributeTargets.Constructor, Inherited = false)] public sealed class SetsRequiredMembersAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Parameter)] public sealed class NotNullWhenAttribute : Attribute { public NotNullWhenAttribute(bool returnValue) => ReturnValue = returnValue; public bool ReturnValue { get; } }
}
namespace System
{
    /// <summary>A position counted from the start or, with ^, from the end.</summary>
    public readonly struct Index : IEquatable<Index>
    {
        readonly int _v; public Index(int value, bool fromEnd = false) => _v = fromEnd ? ~value : value; public static Index Start => new(0); public static Index End => new(0, true); public bool IsFromEnd => _v < 0; public int Value => _v < 0 ? ~_v : _v;
        public int GetOffset(int length) => _v < 0 ? length + _v + 1 : _v; public static implicit operator Index(int value) => new(value); public bool Equals(Index o) => _v == o._v; public override bool Equals(object? o) => o is Index i && Equals(i); public override int GetHashCode() => _v;
    }
    /// <summary>A start and end position, written a..b.</summary>
    public readonly struct Range : IEquatable<Range>
    {
        public Range(Index start, Index end) { Start = start; End = end; } public Index Start { get; } public Index End { get; } public static Range StartAt(Index s) => new(s, Index.End); public static Range EndAt(Index e) => new(Index.Start, e); public static Range All => new(Index.Start, Index.End);
        public (int Offset, int Length) GetOffsetAndLength(int length) { int s = Start.GetOffset(length), e = End.GetOffset(length); if ((uint)e > (uint)length || (uint)s > (uint)e) throw new ArgumentOutOfRangeException(nameof(length)); return (s, e - s); } public bool Equals(Range o) => Start.Equals(o.Start) && End.Equals(o.End); public override bool Equals(object? o) => o is Range r && Equals(r); public override int GetHashCode() => Start.GetHashCode() * 31 + End.GetHashCode();
    }
}
