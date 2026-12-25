using System.Diagnostics;
using PelletTester.Core.Models;
using Serilog;

namespace PelletTester.Core.Plc;

/// <summary>
/// Background polling loop (spec 5.4): reads DB10 every poll interval, writes the PC heartbeat every second,
/// watches the PLC heartbeat and reconnects automatically. Events are raised on the polling thread -
/// UI subscribers must marshal to the UI thread.
/// </summary>
public sealed class PlcPoller : IAsyncDisposable
{
    private static readonly ILogger Logger = Log.ForContext<PlcPoller>();

    private readonly IPlcService _plc;
    private readonly List<Func<MachineStatus, CancellationToken, Task>> _statusHandlers = [];
    private CancellationTokenSource? _cts;
    private Task? _loop;
    private short _pcHeartbeat;
    private int _connectFailures;
    private bool _connectedNotVerified;

    public PlcPoller(IPlcService plc)
    {
        _plc = plc;
    }

    public IPlcService Plc => _plc;

    /// <summary>Site merker program (default) or PelletTester DB10/DB11 blocks.</summary>
    public PlcInterface Interface { get; set; } = PlcInterface.MerkerTags;

    /// <summary>Merker mode: bit that must read TRUE while the PLC program runs (%M1.2). Null = not checked.</summary>
    public PlcBitAddress? AliveBit { get; set; }

    /// <summary>Merker mode: factor applied to the PLC force values (0.980665 = PLC sends kgf, 1 = PLC sends daN).</summary>
    public double ForceScale { get; set; } = 1.0;

    public TimeSpan PollInterval { get; set; } = TimeSpan.FromMilliseconds(200);
    public TimeSpan HeartbeatInterval { get; set; } = TimeSpan.FromSeconds(1);
    public TimeSpan HeartbeatTimeout { get; set; } = TimeSpan.FromSeconds(5);
    public TimeSpan ReconnectInterval { get; set; } = TimeSpan.FromSeconds(3);

    public PlcConnectionState State { get; private set; } = PlcConnectionState.Disconnected;

    /// <summary>Last decoded status, null when offline.</summary>
    public MachineStatus? LastStatus { get; private set; }

    public bool IsOnline => State == PlcConnectionState.Online;

    /// <summary>Raised after every successful poll.</summary>
    public event EventHandler<MachineStatus>? StatusUpdated;

    /// <summary>Raised when the connection state changes. The string is a human readable reason.</summary>
    public event EventHandler<(PlcConnectionState State, string Message)>? ConnectionChanged;

    /// <summary>
    /// Adds a handler awaited inside the polling loop after each read, before <see cref="StatusUpdated"/>.
    /// Used by the TestController so result reads happen in order with the status reads.
    /// </summary>
    public void AddStatusHandler(Func<MachineStatus, CancellationToken, Task> handler) => _statusHandlers.Add(handler);

    public void Start()
    {
        if (_loop is not null) return;
        _cts = new CancellationTokenSource();
        _loop = Task.Run(() => RunAsync(_cts.Token));
    }

    public async Task StopAsync()
    {
        if (_cts is null || _loop is null) return;
        _cts.Cancel();
        try
        {
            await _loop.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        _cts.Dispose();
        _cts = null;
        _loop = null;
        try
        {
            _plc.Disconnect();
        }
        catch (Exception ex)
        {
            Logger.Warning(ex, "Error while disconnecting");
        }
        SetState(PlcConnectionState.Disconnected, "Stopped");
    }

    private async Task RunAsync(CancellationToken ct)
    {
        var heartbeatWatch = Stopwatch.StartNew();
        var pcHeartbeatWatch = Stopwatch.StartNew();
        short? lastPlcHeartbeat = null;

        while (!ct.IsCancellationRequested)
        {
            if (!IsOnline && !_connectedNotVerified)
            {
                SetState(PlcConnectionState.Connecting, $"Connecting to {_plc.Description}...");
                try
                {
                    await _plc.ConnectAsync(ct).ConfigureAwait(false);
                    lastPlcHeartbeat = null;
                    _connectFailures = 0;
                    heartbeatWatch.Restart();
                    _connectedNotVerified = true;
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    // Log the first failure and then every ~minute, not every retry.
                    if (_connectFailures++ % 20 == 0)
                        Logger.Warning("Connect to PLC {Plc} failed ({Count}x): {Message}", _plc.Description, _connectFailures, ex.Message);
                    SetState(PlcConnectionState.Disconnected, $"PLC Offline ({PlcErrors.Describe(ex)})");
                    await DelayAsync(ReconnectInterval, ct).ConfigureAwait(false);
                    continue;
                }
            }

            var cycle = Stopwatch.StartNew();
            try
            {
                MachineStatus status;
                if (Interface == PlcInterface.MerkerTags)
                {
                    // No heartbeat tag in the site program: a successful read means online,
                    // a pulled cable makes the read fail / time out.
                    status = (await _plc.ReadMerkerStatusAsync(ct).ConfigureAwait(false)).ScaleForces(ForceScale);
                    if (AliveBit is { } alive)
                    {
                        var b = await _plc.ReadBytesAsync(alive.Db, alive.Byte, 1, ct).ConfigureAwait(false);
                        if ((b[0] & (1 << alive.Bit)) == 0)
                            throw new IOException($"PLC answers but {alive} is FALSE - PLC program not running (CPU in STOP?).");
                    }
                }
                else
                {
                    status = await _plc.ReadStatusAsync(ct).ConfigureAwait(false);

                    // PLC heartbeat watchdog
                    if (lastPlcHeartbeat != status.PlcHeartbeat)
                    {
                        lastPlcHeartbeat = status.PlcHeartbeat;
                        heartbeatWatch.Restart();
                    }
                    else if (heartbeatWatch.Elapsed > HeartbeatTimeout)
                    {
                        throw new TimeoutException($"PLC heartbeat has not changed for {HeartbeatTimeout.TotalSeconds:0} s.");
                    }
                }

                // PC heartbeat (DB10 only)
                if (Interface == PlcInterface.DataBlocks && pcHeartbeatWatch.Elapsed >= HeartbeatInterval)
                {
                    pcHeartbeatWatch.Restart();
                    _pcHeartbeat = unchecked((short)(_pcHeartbeat + 1));
                    await _plc.WritePcHeartbeatAsync(_pcHeartbeat, ct).ConfigureAwait(false);
                }

                LastStatus = status;
                if (_connectedNotVerified)
                {
                    _connectedNotVerified = false;
                    SetState(PlcConnectionState.Online, $"PLC Online {_plc.Description}");
                }
                foreach (var handler in _statusHandlers)
                {
                    try
                    {
                        await handler(status, ct).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex) when (ex is not IOException and not TimeoutException)
                    {
                        // A bug in a handler must not take the communication down.
                        Logger.Error(ex, "Status handler failed");
                    }
                }
                StatusUpdated?.Invoke(this, status);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                Logger.Warning(ex, "PLC communication error - disconnecting");
                LastStatus = null;
                _connectedNotVerified = false;
                try
                {
                    _plc.Disconnect();
                }
                catch (Exception closeEx)
                {
                    Logger.Debug(closeEx, "Error while closing connection");
                }
                SetState(PlcConnectionState.Disconnected, $"PLC Offline ({PlcErrors.Describe(ex)})");
                await DelayAsync(ReconnectInterval, ct).ConfigureAwait(false);
                continue;
            }

            var wait = PollInterval - cycle.Elapsed;
            if (wait > TimeSpan.Zero)
                await DelayAsync(wait, ct).ConfigureAwait(false);
        }
    }

    private static async Task DelayAsync(TimeSpan delay, CancellationToken ct)
    {
        try
        {
            await Task.Delay(delay, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void SetState(PlcConnectionState state, string message)
    {
        if (State == state) return;
        // Avoid flicker "Disconnected -> Connecting -> Disconnected" every 3 s in the log.
        bool log = !(State == PlcConnectionState.Disconnected && state == PlcConnectionState.Connecting)
                   && !(State == PlcConnectionState.Connecting && state == PlcConnectionState.Disconnected);
        State = state;
        if (log || state == PlcConnectionState.Online)
            Logger.Information("PLC connection state: {State} - {Message}", state, message);
        ConnectionChanged?.Invoke(this, (state, message));
    }

    public async ValueTask DisposeAsync() => await StopAsync().ConfigureAwait(false);
}
