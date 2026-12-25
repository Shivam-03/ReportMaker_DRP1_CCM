using Serilog;

namespace PelletTester.Core.Plc;

/// <summary>
/// Outputs switched by hand in Diagnostics > Inputs and Outputs (site merker program, %M3.1 .. %M4.0).
/// A ticked output is HELD: written TRUE and re-written TRUE on every <see cref="RefreshAsync"/> (the window calls it
/// about 4x per second), so it stays ON continuously until it is unticked (written FALSE once and released).
/// <see cref="ReleaseAllAsync"/> switches every held output OFF (window closed, test started).
/// Uses one PLC connection for the lifetime of the window.
/// </summary>
public sealed class ManualOutputs : IAsyncDisposable
{
    private static readonly ILogger Logger = Log.ForContext<ManualOutputs>();
    private readonly Func<IPlcService> _connect;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly HashSet<int> _held = [];
    private IPlcService? _plc;

    /// <param name="connect">Creates the PLC connection (not yet connected).</param>
    public ManualOutputs(Func<IPlcService> connect)
    {
        _connect = connect;
    }

    /// <summary>Output indexes (0 = first output) currently held ON.</summary>
    public IReadOnlyCollection<int> HeldOn
    {
        get
        {
            lock (_held) return _held.ToArray();
        }
    }

    public bool IsHeld(int index)
    {
        lock (_held) return _held.Contains(index);
    }

    public static PlcBitAddress AddressOf(int index)
    {
        if (index < 0 || index >= PlcAddresses.OutputNames.Length) throw new ArgumentOutOfRangeException(nameof(index));
        int absolute = PlcAddresses.M_OutputsFirstBit + index;
        return new PlcBitAddress(PlcAddresses.MemoryArea, absolute / 8, absolute % 8);
    }

    /// <summary>ON: hold the output (continuous). OFF: release it and write FALSE once.</summary>
    public async Task SetAsync(int index, bool on, CancellationToken ct = default)
    {
        var a = AddressOf(index);
        await WriteAsync(a, on, ct).ConfigureAwait(false);
        lock (_held)
        {
            if (on) _held.Add(index);
            else _held.Remove(index);
        }
    }

    /// <summary>Re-writes TRUE to every held output (keeps them ON even if the PLC program resets them).</summary>
    public async Task RefreshAsync(CancellationToken ct = default)
    {
        foreach (var index in HeldOn)
            await WriteAsync(AddressOf(index), true, ct).ConfigureAwait(false);
    }

    /// <summary>Switches every held output OFF and releases it.</summary>
    public async Task ReleaseAllAsync()
    {
        foreach (var index in HeldOn)
        {
            try
            {
                await SetAsync(index, false).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Logger.Warning(ex, "Could not switch {Output} OFF", AddressOf(index));
            }
        }
        lock (_held) _held.Clear();
    }

    private async Task WriteAsync(PlcBitAddress a, bool value, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_plc is null || !_plc.IsConnected)
            {
                _plc?.Dispose();
                _plc = _connect();
                await _plc.ConnectAsync(ct).ConfigureAwait(false);
            }
            await _plc.WriteBitAsync(a.Db, a.Byte, a.Bit, value, ct).ConfigureAwait(false);
        }
        catch
        {
            _plc?.Dispose(); // reconnect on the next write
            _plc = null;
            throw;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await ReleaseAllAsync().ConfigureAwait(false);
        _plc?.Dispose();
        _plc = null;
        _gate.Dispose();
    }
}
