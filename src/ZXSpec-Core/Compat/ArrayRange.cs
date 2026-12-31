namespace System.Runtime.CompilerServices
{
    /// <summary>Called by the compiler for array[a..b]. It looks for this name, and each project needs its own copy.</summary>
    internal static class RuntimeHelpers { public static T[] GetSubArray<T>(T[] array, Range range) { var (o, n) = range.GetOffsetAndLength(array.Length); var r = new T[n]; Array.Copy(array, o, r, 0, n); return r; } }
}
