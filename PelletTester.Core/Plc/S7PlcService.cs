using S7.Net;
using S7Plc = S7.Net.Plc;
using Serilog;

namespace PelletTester.Core.Plc;

/// <summary>Real Siemens S7-1200 access via S7netplus (ISO-on-TCP, port 102).</summary>
public sealed class S7PlcService : IPlcService
{
    private static readonly ILogger Logger = Log.ForContext<S7PlcService>();

    private readonly string _ip;
    private readonly short _rack;
    private readonly short _slot;
    private readonly int _timeoutMs;

    // S7 connections are request/response: serialize all calls (poller + UI commands).
    private readonly SemaphoreSlim _gate = new(1, 1);
    private S7Plc? _plc;

    public S7PlcService(string ip, short rack = 0, short slot = 1, int timeoutMs = 2000)
    {
        _ip = ip;
        _rack = rack;
        _slot = slot;
        _timeoutMs = timeoutMs;
    }

    public string Description => _ip;
    public bool IsSimulation => false;
    public bool IsConnected => _plc?.IsConnected == true;

    public async Task ConnectAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            CloseNoLock();
            var plc = new S7Plc(CpuType.S71200, _ip, _rack, _slot)
            {
                ReadTimeout = _timeoutMs,
                WriteTimeout = _timeoutMs,
            };

            // OpenAsync has no own connect timeout: bound it so an unplugged cable does not hang for ~20 s.
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(_timeoutMs * 2);
            try
            {
                await plc.OpenAsync(cts.Token).ConfigureAwait(false);
            }
            catch
            {
                plc.Close();
                throw;
            }
            _plc = plc;
            Logger.Information("Connected to PLC {Ip} (rack {Rack}, slot {Slot})", _ip, _rack, _slot);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Disconnect()
    {
        _gate.Wait();
        try
        {
            CloseNoLock();
        }
        finally
        {
            _gate.Release();
        }
    }

    private void CloseNoLock()
    {
        if (_plc is null) return;
        try
        {
            _plc.Close();
        }
        catch (Exception ex)
        {
            Logger.Debug(ex, "Error while closing PLC connection");
        }
        _plc = null;
    }

    public async Task<byte[]> ReadBytesAsync(int db, int startByte, int count, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await Connected().ReadBytesAsync(Area(db), db, startByte, count, ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task WriteBytesAsync(int db, int startByte, byte[] data, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await Connected().WriteBytesAsync(Area(db), db, startByte, data, ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task WriteBitAsync(int db, int startByte, int bit, bool value, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await Connected().WriteBitAsync(Area(db), db, startByte, bit, value, ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Data block number 0 = merker area (%M).</summary>
    private static DataType Area(int db) => db == PlcAddresses.MemoryArea ? DataType.Memory : DataType.DataBlock;

    private S7Plc Connected() =>
        _plc is { IsConnected: true } p ? p : throw new InvalidOperationException($"PLC {_ip} is not connected.");

    public void Dispose()
    {
        Disconnect();
        _gate.Dispose();
    }
}
