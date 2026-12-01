namespace PelletTester.Core.Plc;

/// <summary>
/// Low-level access to the PLC data blocks. Implemented by <see cref="S7PlcService"/> (real S7-1200)
/// and <see cref="SimulatedPlcService"/> (fake machine, used by the unit tests only). All other PLC access is built on top of this
/// in <see cref="PlcServiceExtensions"/>. Implementations must be safe to call from several threads.
/// </summary>
public interface IPlcService : IDisposable
{
    /// <summary>Text for the status bar, e.g. "192.168.0.1" or "Simulator".</summary>
    string Description { get; }

    bool IsSimulation { get; }

    bool IsConnected { get; }

    Task ConnectAsync(CancellationToken ct);

    void Disconnect();

    Task<byte[]> ReadBytesAsync(int db, int startByte, int count, CancellationToken ct);

    Task WriteBytesAsync(int db, int startByte, byte[] data, CancellationToken ct);

    /// <summary>
    /// Writes a single bit (never the whole byte - the PLC owns the other bits).
    /// <paramref name="db"/> = <see cref="PlcAddresses.MemoryArea"/> (0) writes a merker (%M).
    /// </summary>
    Task WriteBitAsync(int db, int startByte, int bit, bool value, CancellationToken ct);
}
