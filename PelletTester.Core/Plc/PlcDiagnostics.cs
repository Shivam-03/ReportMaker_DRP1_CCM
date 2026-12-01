using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace PelletTester.Core.Plc;

/// <summary>One step of the PLC connection test.</summary>
/// <param name="Name">What was tested.</param>
/// <param name="Ok">Passed or failed.</param>
/// <param name="Detail">Measured value or error message.</param>
/// <param name="Hint">What to check when the step failed.</param>
public sealed record PlcDiagnosticStep(string Name, bool Ok, string Detail, string? Hint = null);

/// <summary>
/// Step-by-step PLC connection test (Help → Test PLC connection): ping, TCP port 102, S7 connection,
/// DB10 read, DB11 read, PLC heartbeat. Stops at the first failing step and says what to check.
/// Uses its own connection, so it can run while the poller is retrying.
/// </summary>
public static class PlcDiagnostics
{
    public static async Task<List<PlcDiagnosticStep>> RunAsync(string ip, short rack, short slot,
        IProgress<PlcDiagnosticStep>? progress = null, CancellationToken ct = default, PlcInterface plcInterface = PlcInterface.DataBlocks,
        PlcBitAddress? aliveBit = null)
    {
        var steps = new List<PlcDiagnosticStep>();
        bool Add(PlcDiagnosticStep step)
        {
            steps.Add(step);
            progress?.Report(step);
            return step.Ok;
        }

        // 1. Ping (only informative: some networks block ICMP)
        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(ip, 1500).ConfigureAwait(false);
            Add(reply.Status == IPStatus.Success
                ? new PlcDiagnosticStep("Ping " + ip, true, $"reply in {reply.RoundtripTime} ms")
                : new PlcDiagnosticStep("Ping " + ip, false, reply.Status.ToString(),
                    "No reply from the PLC. Check the Ethernet cable, that the PC has an IP in the same network " +
                    "(e.g. 192.168.0.10 / 255.255.255.0) and that the PLC IP in Settings is correct."));
        }
        catch (Exception ex)
        {
            Add(new PlcDiagnosticStep("Ping " + ip, false, ex.Message, "Check the PLC IP address in Settings."));
        }

        // 2. TCP port 102 (ISO-on-TCP)
        try
        {
            using var tcp = new TcpClient();
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(3000);
            var sw = Stopwatch.StartNew();
            await tcp.ConnectAsync(ip, 102, cts.Token).ConfigureAwait(false);
            Add(new PlcDiagnosticStep("TCP port 102", true, $"open ({sw.ElapsedMilliseconds} ms)"));
        }
        catch (Exception ex)
        {
            Add(new PlcDiagnosticStep("TCP port 102", false, ex is OperationCanceledException ? "timeout" : ex.Message,
                "The PLC does not accept S7 connections. Check cable / IP addresses, that no firewall blocks port 102 " +
                "on this PC, and that the device at this IP really is the S7-1200."));
            return steps;
        }

        // 3. S7 connection (rack / slot, PUT/GET)
        using var plc = new S7PlcService(ip, rack, slot, timeoutMs: 3000);
        try
        {
            await plc.ConnectAsync(ct).ConfigureAwait(false);
            Add(new PlcDiagnosticStep($"S7 connection (rack {rack}, slot {slot})", true, "connected"));
        }
        catch (Exception ex)
        {
            Add(new PlcDiagnosticStep($"S7 connection (rack {rack}, slot {slot})", false, Message(ex),
                "Port 102 is open but the S7 connection is refused. For S7-1200 use rack 0, slot 1 (or slot 0). " +
                "In TIA Portal: CPU properties > Protection & Security > Connection mechanisms > tick " +
                "\"Permit access with PUT/GET communication from remote partner\", access level Full access, then download."));
            return steps;
        }

        if (plcInterface == PlcInterface.MerkerTags)
        {
            // a) the "PLC running" bit alone (1 byte): shows whether reads are allowed at all.
            var alive = aliveBit ?? PlcBitAddress.Parse(PlcAddresses.PlcAliveBit);
            try
            {
                var b = await plc.ReadBytesAsync(alive.Db, alive.Byte, 1, ct).ConfigureAwait(false);
                bool on = (b[0] & (1 << alive.Bit)) != 0;
                if (!Add(on
                        ? new PlcDiagnosticStep($"Read {alive} (PLC running bit)", true, "TRUE - PLC program is running")
                        : new PlcDiagnosticStep($"Read {alive} (PLC running bit)", false, "FALSE",
                            $"Reading works, but {alive} is FALSE: the PLC program is not running (CPU in STOP?) or the bit is not the right one.")))
                    return steps;
            }
            catch (Exception ex)
            {
                Add(new PlcDiagnosticStep($"Read {alive} (PLC running bit)", false, Message(ex), PlcErrors.Describe(ex)));
                return steps;
            }

            // b) all site tags %MB0..%MB135 in one read.
            try
            {
                var m = await plc.ReadBytesAsync(PlcAddresses.MemoryArea, PlcAddresses.MerkerReadStart, PlcAddresses.MerkerReadLength, ct).ConfigureAwait(false);
                Add(new PlcDiagnosticStep($"Read merkers %MB0..%MB{PlcAddresses.MerkerReadLength - 1}", true, "OK"));
                var s = Models.MachineStatus.DecodeMerkers(m, DateTime.Now);
                Add(new PlcDiagnosticStep("Site tags", true,
                    $"Preconditions_ok={s.PreconditionsOk} Q_pump={s.PumpOn} Phase={s.Phase} Pellet_Target_N={s.PelletTarget} " +
                    $"Pellet_count={s.PelletCounter} Actual_weight={s.ForceDaN:0.0} Last_Crush_Value={s.LastCrushValue:0.0} " +
                    $"Batch_Complete={s.Complete} Overload_Fault={s.OverloadFault}"));
            }
            catch (Exception ex)
            {
                Add(new PlcDiagnosticStep($"Read merkers %MB0..%MB{PlcAddresses.MerkerReadLength - 1}", false, Message(ex),
                    PlcErrors.IsAccessDenied(ex) ? PlcErrors.Describe(ex)
                        : $"The single bit can be read but not %MB0..%MB{PlcAddresses.MerkerReadLength - 1}: check the merker area size of the CPU."));
            }
            return steps;
        }

        // 4. DB10 (must exist, be non-optimized and be at least Db10ReadLength bytes long)
        byte[] db10;
        try
        {
            db10 = await plc.ReadBytesAsync(PlcAddresses.Db10, 0, PlcAddresses.Db10ReadLength, ct).ConfigureAwait(false);
            Add(new PlcDiagnosticStep($"Read DB{PlcAddresses.Db10} bytes 0..{PlcAddresses.Db10ReadLength - 1}", true, "OK"));
        }
        catch (Exception ex)
        {
            Add(new PlcDiagnosticStep($"Read DB{PlcAddresses.Db10} bytes 0..{PlcAddresses.Db10ReadLength - 1}", false, Message(ex),
                $"DB{PlcAddresses.Db10} \"PC_Comm\" is missing, too short (needs at least {PlcAddresses.Db10ReadLength} bytes) " +
                "or has \"Optimized block access\" switched ON. In TIA Portal: DB properties > Attributes > untick " +
                "\"Optimized block access\", compile and download. If DB access is refused, PUT/GET is not enabled."));
            return steps;
        }

        // 5. DB11 (first pellet element)
        try
        {
            await plc.ReadBytesAsync(PlcAddresses.Db11, 0, PlcAddresses.PelletElementSize, ct).ConfigureAwait(false);
            Add(new PlcDiagnosticStep($"Read DB{PlcAddresses.Db11} (results)", true, "OK"));
        }
        catch (Exception ex)
        {
            Add(new PlcDiagnosticStep($"Read DB{PlcAddresses.Db11} (results)", false, Message(ex),
                $"DB{PlcAddresses.Db11} \"Results\" is missing or optimized. Untick \"Optimized block access\", compile and download."));
        }

        // 6. PLC heartbeat (DB10.DBW2 must change every second)
        try
        {
            short first = S7Codec.GetInt(db10, PlcAddresses.PlcHeartbeat);
            await Task.Delay(2500, ct).ConfigureAwait(false);
            var again = await plc.ReadBytesAsync(PlcAddresses.Db10, 0, PlcAddresses.Db10ReadLength, ct).ConfigureAwait(false);
            short second = S7Codec.GetInt(again, PlcAddresses.PlcHeartbeat);
            Add(first != second
                ? new PlcDiagnosticStep("PLC heartbeat DB10.DBW2", true, $"{first} -> {second}")
                : new PlcDiagnosticStep("PLC heartbeat DB10.DBW2", false, $"stays at {first}",
                    "The PLC program does not increment PLC_Heartbeat (DB10.DBW2) every second, or the CPU is in STOP. " +
                    "Without it the program goes Offline after 5 s."));

            var s = Models.MachineStatus.Decode(again, DateTime.Now);
            Add(new PlcDiagnosticStep("Machine status", true,
                $"Ready={s.Ready} Running={s.Running} Auto={s.AutoMode} Pump={s.PumpOn} AlarmBits=0x{s.AlarmBits:X8} " +
                $"Counter={s.PelletCounter} Force={s.ForceDaN:0.0} daN"));
        }
        catch (Exception ex)
        {
            Add(new PlcDiagnosticStep("PLC heartbeat DB10.DBW2", false, Message(ex)));
        }
        return steps;
    }

    private static string Message(Exception ex) =>
        ex.InnerException is null ? ex.Message : $"{ex.Message} ({ex.InnerException.Message})";
}
