using System.Diagnostics;
using PelletTester.Core.Models;

namespace PelletTester.Core.Plc;

/// <summary>
/// Fake CCM machine for development and demos (spec 5.5). It keeps a memory image of DB10 and DB11
/// and behaves like the PLC program, so the PC side runs exactly the same code as with the real PLC.
/// </summary>
/// <remarks>Used by the unit tests only; the program always talks to the real PLC.</remarks>
public sealed class SimulatedPlcService : IPlcService
{
    public const double NormalPelletInterval = 1.5;
    public const double FastPelletInterval = 0.1;

    private readonly object _lock = new();
    private readonly byte[] _db10 = new byte[PlcAddresses.Db10Size];
    private readonly byte[] _db11 = new byte[PlcAddresses.Db11Size];
    private readonly byte[] _memory = new byte[1024]; // %M area
    private readonly Random _random;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task? _loop;

    private bool _connected;
    private double _heartbeatTimer;
    private double _pelletTimer;
    private double _currentBreakForce;
    private uint _alarmBits;

    /// <param name="pelletIntervalSeconds">Time per pellet (1.5 s normal, 0.1 s "fast").</param>
    /// <param name="seed">Random seed (null = random) - fixed seeds give repeatable tests.</param>
    /// <param name="autoRun">True: a background loop advances the machine in real time. False: call <see cref="Step"/>.</param>
    public SimulatedPlcService(double pelletIntervalSeconds = NormalPelletInterval, int? seed = null, bool autoRun = true)
    {
        PelletIntervalSeconds = pelletIntervalSeconds;
        _random = seed is null ? new Random() : new Random(seed.Value);
        S7Codec.SetInt(_db10, PlcAddresses.SetPelletsToTest, TestHeader.DefaultPellets);
        UpdateStatusBits(running: false, complete: false, aborted: false);

        if (autoRun)
            _loop = Task.Run(() => RunLoopAsync(_cts.Token));
    }

    /// <summary>Seconds per pellet. Can be changed at any time.</summary>
    public double PelletIntervalSeconds { get; set; }

    /// <summary>When true, every read/write throws (simulates a pulled Ethernet cable).</summary>
    public bool SimulateCommunicationFailure { get; set; }

    /// <summary>When true, the simulated PLC heartbeat stops (simulates a PLC in STOP).</summary>
    public bool FreezeHeartbeat { get; set; }

    public string Description => "Simulator";
    public bool IsSimulation => true;
    public bool IsConnected => _connected && !SimulateCommunicationFailure;

    // ------------------------------------------------------------------ IPlcService

    public Task ConnectAsync(CancellationToken ct)
    {
        ThrowIfFailing();
        _connected = true;
        return Task.CompletedTask;
    }

    public void Disconnect() => _connected = false;

    public Task<byte[]> ReadBytesAsync(int db, int startByte, int count, CancellationToken ct)
    {
        ThrowIfNotConnected();
        lock (_lock)
        {
            var src = Block(db);
            if (startByte < 0 || startByte + count > src.Length)
                throw new ArgumentOutOfRangeException(nameof(count), $"Read DB{db} {startByte}+{count} is outside the block.");
            return Task.FromResult(src.AsSpan(startByte, count).ToArray());
        }
    }

    public Task WriteBytesAsync(int db, int startByte, byte[] data, CancellationToken ct)
    {
        ThrowIfNotConnected();
        lock (_lock)
        {
            var dst = Block(db);
            if (startByte < 0 || startByte + data.Length > dst.Length)
                throw new ArgumentOutOfRangeException(nameof(data), $"Write DB{db} {startByte}+{data.Length} is outside the block.");
            data.CopyTo(dst, startByte);
        }
        return Task.CompletedTask;
    }

    public Task WriteBitAsync(int db, int startByte, int bit, bool value, CancellationToken ct)
    {
        ThrowIfNotConnected();
        lock (_lock)
        {
            var dst = Block(db);
            if (value) dst[startByte] |= (byte)(1 << bit);
            else dst[startByte] &= (byte)~(1 << bit);
            if (db == PlcAddresses.MemoryArea)
                MemoryWrites.Add((new PlcBitAddress(db, startByte, bit), value, DateTime.Now));
        }
        return Task.CompletedTask;
    }

    // ------------------------------------------------------------------ Test / demo hooks

    /// <summary>Every bit write to the merker area, in order (to check pulses in tests and the simulator).</summary>
    public List<(PlcBitAddress Address, bool Value, DateTime Time)> MemoryWrites { get; } = [];

    /// <summary>Raises an alarm bit (0..31) as if the machine reported it.</summary>
    public void InjectAlarm(int bit)
    {
        lock (_lock)
        {
            _alarmBits |= 1u << bit;
            ApplyAlarms();
        }
    }

    /// <summary>Clears an alarm bit without needing Cmd_AlarmReset.</summary>
    public void ClearAlarm(int bit)
    {
        lock (_lock)
        {
            _alarmBits &= ~(1u << bit);
            ApplyAlarms();
        }
    }

    /// <summary>Bits treated as faults by the simulator (block Ready). Default: the spec's Fault alarms.</summary>
    public uint FaultMask { get; set; } = AlarmDefinition.Defaults()
        .Where(a => a.Severity == AlarmSeverity.Fault)
        .Aggregate(0u, (m, a) => m | (1u << a.Bit));

    // ------------------------------------------------------------------ Machine behaviour

    /// <summary>Advances the simulated machine by <paramref name="seconds"/>.</summary>
    public void Step(double seconds)
    {
        lock (_lock)
        {
            if (!FreezeHeartbeat)
            {
                _heartbeatTimer += seconds;
                while (_heartbeatTimer >= 1.0)
                {
                    _heartbeatTimer -= 1.0;
                    S7Codec.SetInt(_db10, PlcAddresses.PlcHeartbeat, unchecked((short)(S7Codec.GetInt(_db10, PlcAddresses.PlcHeartbeat) + 1)));
                }
            }

            bool running = GetStatus(PlcAddresses.Bit_StsRunning);
            bool complete = GetStatus(PlcAddresses.Bit_StsComplete);
            bool aborted = GetStatus(PlcAddresses.Bit_StsAborted);

            // --- Commands (the PLC resets each command bit when it takes it)
            if (TakeCommand(PlcAddresses.Bit_CmdParamsWritten))
            {
                // Setpoints are simply kept in DB10, nothing else to do.
            }

            if (TakeCommand(PlcAddresses.Bit_CmdAlarmReset))
            {
                _alarmBits = 0;
                ApplyAlarms();
            }

            if (TakeCommand(PlcAddresses.Bit_CmdStop) && running)
            {
                running = false;
                aborted = true;
                complete = false;
                SetLive(0, 0);
            }

            if (TakeCommand(PlcAddresses.Bit_CmdStart) && !running && !HasFault)
            {
                running = true;
                complete = false;
                aborted = false;
                S7Codec.SetInt(_db10, PlcAddresses.ActPelletCounter, 0);
                Array.Clear(_db11);
                _pelletTimer = 0;
                _currentBreakForce = NextStrength();
            }

            // --- Running: crush one pellet per interval
            if (running && HasFault)
            {
                running = false;
                aborted = true;
                SetLive(0, 0);
            }

            if (running)
            {
                double interval = Math.Max(0.01, PelletIntervalSeconds);
                _pelletTimer += seconds;
                while (running && _pelletTimer >= interval)
                {
                    _pelletTimer -= interval;
                    running = CompletePellet(out complete);
                }

                if (running)
                {
                    double phase = _pelletTimer / interval;
                    double force = phase < 0.8 ? _currentBreakForce * phase / 0.8 : _currentBreakForce * Math.Max(0, 1 - (phase - 0.8) * 8);
                    SetLive(force, 2.0 * Math.Min(phase, 0.8) / 0.8);
                }
                else
                {
                    SetLive(0, 0);
                }
            }

            UpdateStatusBits(running, complete, aborted);
        }
    }

    private bool HasFault => (_alarmBits & FaultMask) != 0;

    /// <summary>Writes the next result element, then increments the counter (same order as the real PLC).</summary>
    private bool CompletePellet(out bool complete)
    {
        int n = S7Codec.GetInt(_db10, PlcAddresses.ActPelletCounter) + 1;
        int target = Math.Clamp((int)S7Codec.GetInt(_db10, PlcAddresses.SetPelletsToTest), 1, PlcAddresses.MaxPellets);

        int off = PlcAddresses.PelletOffset(n);
        S7Codec.SetReal(_db11, off + PlcAddresses.Pellet_Strength, (float)_currentBreakForce);
        S7Codec.SetReal(_db11, off + PlcAddresses.Pellet_Diameter, (float)(10.0 + _random.NextDouble() * 2.5));
        S7Codec.SetReal(_db11, off + PlcAddresses.Pellet_Deformation, (float)(0.2 + _random.NextDouble() * 0.8));
        S7Codec.SetInt(_db10, PlcAddresses.ActPelletCounter, (short)n);

        _currentBreakForce = NextStrength();
        complete = n >= target;
        return !complete;
    }

    /// <summary>Strength ~ Normal(320, 80) daN clamped to 50..700.</summary>
    private double NextStrength()
    {
        double u1 = 1.0 - _random.NextDouble();
        double u2 = _random.NextDouble();
        double z = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        return Math.Clamp(320 + 80 * z, 50, 700);
    }

    private void SetLive(double force, double position)
    {
        bool running = GetStatus(PlcAddresses.Bit_StsRunning);
        ushort inputs = (ushort)((running ? 1 << 4 : 1 << 3) | (force > 1 ? 1 << 2 : 0) | (1 << 7)); // test/feeding pos, contact, fail safe OK
        ushort outputs = (ushort)(running ? (force > 1 ? 1 << 3 : (1 << 0) | (1 << 2)) : 0);
        S7Codec.SetWord(_db10, PlcAddresses.InputWord, inputs);
        S7Codec.SetWord(_db10, PlcAddresses.OutputWord, outputs);
        S7Codec.SetInt(_db10, PlcAddresses.RawForce, (short)Math.Clamp(force / 0.583658 * 0.980665, 0, 32000));
        S7Codec.SetInt(_db10, PlcAddresses.RawDiameter, (short)(160 + (position * 40)));
        S7Codec.SetReal(_db10, PlcAddresses.ActForce, (float)force);
        S7Codec.SetReal(_db10, PlcAddresses.ActPosition, (float)position);
        S7Codec.SetReal(_db10, PlcAddresses.ActPressure, (float)(force * 0.35)); // arbitrary cylinder ratio
    }

    private void ApplyAlarms()
    {
        S7Codec.SetWord(_db10, PlcAddresses.AlarmWord1, (ushort)(_alarmBits & 0xFFFF));
        S7Codec.SetWord(_db10, PlcAddresses.AlarmWord2, (ushort)(_alarmBits >> 16));
        SetStatus(PlcAddresses.Bit_StsAlarmActive, _alarmBits != 0);
        SetStatus(PlcAddresses.Bit_StsReady, !GetStatus(PlcAddresses.Bit_StsRunning) && !HasFault);
    }

    private void UpdateStatusBits(bool running, bool complete, bool aborted)
    {
        SetStatus(PlcAddresses.Bit_StsRunning, running);
        SetStatus(PlcAddresses.Bit_StsComplete, complete);
        SetStatus(PlcAddresses.Bit_StsAborted, aborted);
        SetStatus(PlcAddresses.Bit_StsAutoMode, true);
        SetStatus(PlcAddresses.Bit_StsPumpOn, !HasFault);
        ApplyAlarms();
    }

    private bool TakeCommand(int bit)
    {
        bool set = (_db10[PlcAddresses.CommandByte] & (1 << bit)) != 0;
        if (set) _db10[PlcAddresses.CommandByte] &= (byte)~(1 << bit);
        return set;
    }

    private bool GetStatus(int bit) => (_db10[PlcAddresses.StatusByte] & (1 << bit)) != 0;

    private void SetStatus(int bit, bool value)
    {
        if (value) _db10[PlcAddresses.StatusByte] |= (byte)(1 << bit);
        else _db10[PlcAddresses.StatusByte] &= (byte)~(1 << bit);
    }

    private byte[] Block(int db) => db switch
    {
        PlcAddresses.Db10 => _db10,
        PlcAddresses.Db11 => _db11,
        PlcAddresses.MemoryArea => _memory,
        _ => throw new ArgumentException($"DB{db} does not exist in the simulator.", nameof(db)),
    };

    private void ThrowIfFailing()
    {
        if (SimulateCommunicationFailure)
            throw new IOException("Simulated communication failure.");
    }

    private void ThrowIfNotConnected()
    {
        ThrowIfFailing();
        if (!_connected)
            throw new InvalidOperationException("Simulator is not connected.");
    }

    private async Task RunLoopAsync(CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        double last = 0;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(10, ct).ConfigureAwait(false);
                double now = sw.Elapsed.TotalSeconds;
                Step(now - last);
                last = now;
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        try
        {
            _loop?.Wait(1000);
        }
        catch (AggregateException)
        {
        }
        _cts.Dispose();
    }
}
