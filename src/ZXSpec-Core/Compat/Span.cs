namespace System
{
    /// <summary>A writable window onto part of an array.</summary>
    public readonly struct Span<T>
    {
        internal readonly T[] A; internal readonly int O; public int Length { get; } public Span(T[] a, int start, int length) { if ((uint)start > (uint)a.Length || (uint)length > (uint)(a.Length - start)) throw new ArgumentOutOfRangeException(nameof(start)); A = a; O = start; Length = length; } public bool IsEmpty => Length == 0;
        public ref T this[int i] { get { if ((uint)i >= (uint)Length) throw new IndexOutOfRangeException(); return ref A[O + i]; } } public Span<T> Slice(int start) => new(A ?? Array.Empty<T>(), O + start, Length - start); public Span<T> Slice(int start, int length) { if ((uint)start > (uint)Length || (uint)length > (uint)(Length - start)) throw new ArgumentOutOfRangeException(nameof(start)); return new(A ?? Array.Empty<T>(), O + start, length); }
        public static implicit operator Span<T>(T[]? a) => a == null ? default : new(a, 0, a.Length); public static implicit operator ReadOnlySpan<T>(Span<T> s) => new(s.A ?? Array.Empty<T>(), s.O, s.Length); public T[] ToArray() => ((ReadOnlySpan<T>)this).ToArray(); public void CopyTo(Span<T> d) => ((ReadOnlySpan<T>)this).CopyTo(d); public void Clear() { if (Length > 0) Array.Clear(A, O, Length); } public void Fill(T v) { for (int i = 0; i < Length; i++) A[O + i] = v; } public ReadOnlySpan<T>.Enumerator GetEnumerator() => ((ReadOnlySpan<T>)this).GetEnumerator();
    }
    /// <summary>A read-only window onto part of an array.</summary>
    public readonly struct ReadOnlySpan<T>
    {
        internal readonly T[] A; internal readonly int O; public int Length { get; } public ReadOnlySpan(T[] a, int start, int length) { if ((uint)start > (uint)a.Length || (uint)length > (uint)(a.Length - start)) throw new ArgumentOutOfRangeException(nameof(start)); A = a; O = start; Length = length; } public bool IsEmpty => Length == 0;
        public T this[int i] { get { if ((uint)i >= (uint)Length) throw new IndexOutOfRangeException(); return A[O + i]; } } public ReadOnlySpan<T> Slice(int start) => Slice(start, Length - start); public ReadOnlySpan<T> Slice(int start, int length) { if ((uint)start > (uint)Length || (uint)length > (uint)(Length - start)) throw new ArgumentOutOfRangeException(nameof(start)); return new(A ?? Array.Empty<T>(), O + start, length); }
        public static implicit operator ReadOnlySpan<T>(T[]? a) => a == null ? default : new(a, 0, a.Length); public T[] ToArray() { var r = new T[Length]; if (Length > 0) Array.Copy(A, O, r, 0, Length); return r; } public void CopyTo(Span<T> d) { if (Length > d.Length) throw new ArgumentException("The destination is too short."); if (Length > 0) Array.Copy(A, O, d.A, d.O, Length); } public Enumerator GetEnumerator() => new(this);
        public struct Enumerator { readonly ReadOnlySpan<T> _s; int _i; internal Enumerator(ReadOnlySpan<T> s) { _s = s; _i = -1; } public bool MoveNext() => ++_i < _s.Length; public readonly T Current => _s.A[_s.O + _i]; }
    }
}
