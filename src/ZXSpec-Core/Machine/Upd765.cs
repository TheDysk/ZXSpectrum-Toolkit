using ZXSpec.Core.Formats;
namespace ZXSpec.Core.Machine;

/// <summary>Minimal NEC uPD765A floppy controller, enough for +3DOS to read, write and format standard disks.</summary>
public sealed class Upd765
{
    public DskImage? Disk { get; set; }
    public bool Motor { get; set; }
    readonly List<byte> _cmd = new(); readonly Queue<byte> _result = new(); byte[] _data = Array.Empty<byte>(); int _dataPos; bool _reading, _writing, _seekEnd; int _track, _idSector;
    byte _st0; static readonly int[] CmdLen = { 1, 1, 9, 3, 2, 9, 9, 2, 1, 9, 2, 1, 9, 6, 1, 3, 1, 9, 1, 1, 1, 1, 1, 1, 1, 9, 1, 1, 1, 9, 1, 1 };
    List<DskSector> _pending = new();

    public byte ReadStatus()
    {
        int s = 0x80;
        if (_reading) s |= 0x70; else if (_writing) s |= 0x30; else if (_result.Count > 0) s |= 0x50; else if (_cmd.Count > 0) s |= 0x10;
        return (byte)s;
    }
    public byte ReadData()
    {
        if (_reading)
        {
            byte b = _data[_dataPos++];
            if (_dataPos >= _data.Length) { _reading = false; Finish(0x40, 0x80); }
            return b;
        }
        return _result.Count > 0 ? _result.Dequeue() : (byte)0xFF;
    }
    public void WriteData(byte v)
    {
        if (_writing)
        {
            _data[_dataPos++] = v;
            if (_dataPos >= _data.Length) { _writing = false; Commit(); Finish(0x40, 0x80); }
            return;
        }
        if (_reading || _result.Count > 0) return;
        _cmd.Add(v);
        if (_cmd.Count >= CmdLen[_cmd[0] & 0x1F]) { Execute(); }
    }
    bool Ready => Disk != null && Motor && (_cmd.Count < 2 || (_cmd[1] & 3) == 0);
    DskTrack? Track(int side) => Disk?.GetTrack(_track, side);
    void Finish(byte st0, byte st1, byte st2 = 0)
    {
        var c = _cmd.ToArray(); _cmd.Clear();
        _result.Enqueue((byte)(st0 | c[1] & 7)); _result.Enqueue(st1); _result.Enqueue(st2);
        for (int i = 2; i < 6; i++) _result.Enqueue(c.Length > i ? c[i] : (byte)0);
    }
    void Commit()
    {
        int op = _cmd[0] & 0x1F;
        if (op == 0x0D)
        {
            var t = new DskTrack { Cylinder = _track, Side = _cmd[1] >> 2 & 1, SectorSize = _cmd[2], Gap = _cmd[4], Filler = _cmd[5] };
            for (int i = 0; i < _data.Length; i += 4) { var d = new byte[128 << (_cmd[2] & 7)]; Compat.Fill(d, _cmd[5]); t.Sectors.Add(new DskSector { C = _data[i], H = _data[i + 1], R = _data[i + 2], N = _data[i + 3], Data = d }); }
            Disk!.SetTrack(t); return;
        }
        int p = 0; foreach (var s in _pending) { Array.Copy(_data, p, s.Data, 0, s.Data.Length); p += s.Data.Length; }
    }
    void Execute()
    {
        int op = _cmd[0] & 0x1F;
        switch (op)
        {
            case 0x03: _cmd.Clear(); return;
            case 0x04:
                { int d = _cmd[1]; _cmd.Clear(); _result.Enqueue((byte)(d & 7 | (Disk != null && Motor && (d & 3) == 0 ? 0x20 : 0) | (_track == 0 ? 0x10 : 0) | ((d & 3) == 0 && Disk?.Sides > 1 ? 8 : 0))); return; }
            case 0x07: _st0 = (byte)(0x20 | _cmd[1] & 3 | ((_cmd[1] & 3) != 0 ? 0x50 : 0)); _track = 0; _seekEnd = true; _cmd.Clear(); return;
            case 0x0F: _track = _cmd[2]; _st0 = (byte)(0x20 | _cmd[1] & 7); _seekEnd = true; _cmd.Clear(); return;
            case 0x08: _cmd.Clear(); if (_seekEnd) { _seekEnd = false; _result.Enqueue(_st0); _result.Enqueue((byte)_track); } else _result.Enqueue(0x80); return;
            case 0x0A:
                {
                    int side = _cmd[1] >> 2 & 1; var t = Ready ? Track(side) : null;
                    if (t == null || t.Sectors.Count == 0) { Finish(0x40, 0x01); return; }
                    var s = t.Sectors[_idSector++ % t.Sectors.Count]; byte dr = _cmd[1]; _cmd.Clear();
                    foreach (var b in new[] { (byte)(dr & 7), (byte)0, (byte)0, s.C, s.H, s.R, s.N }) _result.Enqueue(b);
                    return;
                }
            case 0x06: case 0x0C: case 0x05: case 0x09:
                {
                    int side = _cmd[1] >> 2 & 1; var t = Ready ? Track(side) : null;
                    if (t == null) { Finish(Disk == null || !Motor ? (byte)0x48 : (byte)0x40, 0x04); return; }
                    _pending = new(); int r = _cmd[4], eot = _cmd[6];
                    while (true) { var s = t.Sectors.FirstOrDefault(x => x.R == r && x.C == _cmd[2]); if (s == null) break; _pending.Add(s); if (r >= eot) break; r++; }
                    if (_pending.Count == 0) { Finish(0x40, 0x04); return; }
                    _dataPos = 0;
                    if (op is 0x06 or 0x0C) { _data = _pending.SelectMany(x => x.Data).ToArray(); _reading = true; } else { _data = new byte[_pending.Sum(x => x.Data.Length)]; _writing = true; }
                    return;
                }
            case 0x0D: if (!Ready) { Finish(0x48, 0); return; } _data = new byte[4 * _cmd[3]]; _dataPos = 0; _writing = true; return;
            default: _cmd.Clear(); _result.Enqueue(0x80); return;
        }
    }
}
