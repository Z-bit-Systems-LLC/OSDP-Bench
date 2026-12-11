using System.Globalization;
using System.IO;
using OSDP.Net.Connections;
using OSDPBench.Core.Models;

namespace OSDPBench.Windows.Services;

/// <summary>
/// Connects to an FTDI adapter through FTDI's D2XX library rather than its virtual COM port, so the
/// adapter runs with a 1 ms latency timer for as long as the connection has it.
/// </summary>
/// <remarks>
/// <para>
/// An FTDI adapter holds the bytes it receives until its buffer fills or its latency timer expires.
/// The COM port driver applies the timer from the adapter's settings in Device Manager each time
/// the port opens, and only an administrator can change those, so most PCs run at the 16 ms
/// default. D2XX can set the timer without elevation, but the COM port driver puts the Device
/// Manager value back when the port next opens, and the two can't have the adapter open at once.
/// Running at 1 ms therefore means doing all the reading and writing through D2XX.
/// </para>
/// <para>
/// Measured on an FT232R at 115200 baud, a byte took up to 16 ms to arrive through the COM port,
/// and at most about 2 ms through this connection.
/// </para>
/// <para>
/// The connection behaves as <see cref="SerialPortOsdpConnection"/> does wherever a caller could
/// tell the difference: the same line settings and control lines, the same buffer discarding, and
/// a read that times out with a <see cref="TimeoutException"/>.
/// </para>
/// </remarks>
internal sealed class FtdiDirectConnection : OsdpConnection, IRetunableOsdpConnection
{
    /// <summary>The latency timer the connection runs the adapter with, in milliseconds.</summary>
    private const byte LatencyTimerMs = 1;

    private static readonly TimeSpan OpenRetryTimeout = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan OpenRetryInterval = TimeSpan.FromMilliseconds(25);

    /// <summary>
    /// How long a read may block. Reads only ever ask for bytes already received, so this is a
    /// backstop rather than something a read waits out.
    /// </summary>
    private const uint ReadTimeoutMs = 100;

    /// <summary>
    /// How long a write may block. Long enough for the largest OSDP message at 9600 baud.
    /// </summary>
    private const uint WriteTimeoutMs = 5000;

    private readonly string _portName;
    private readonly int _portNumber;
    private readonly IReadOnlyList<string> _serialNumbers;
    private FtdiHandle? _handle;

    /// <summary>
    /// Initializes a connection to the FTDI adapter on a port.
    /// </summary>
    /// <param name="portName">The COM port the adapter has, such as COM7.</param>
    /// <param name="serialNumbers">The serial numbers D2XX may list the adapter under.</param>
    /// <param name="baudRate">The baud rate to open at.</param>
    public FtdiDirectConnection(string portName, IReadOnlyList<string> serialNumbers, int baudRate) :
        base(baudRate)
    {
        _portName = portName ?? throw new ArgumentNullException(nameof(portName));
        _serialNumbers = serialNumbers ?? throw new ArgumentNullException(nameof(serialNumbers));
        _portNumber = portName.StartsWith("COM", StringComparison.OrdinalIgnoreCase) &&
                      int.TryParse(portName.AsSpan(3), NumberStyles.None, CultureInfo.InvariantCulture,
                          out int number)
            ? number
            : -1;
    }

    /// <summary>
    /// Works out whether the adapter on a port can be reached through D2XX, and if not, why not.
    /// </summary>
    /// <param name="portName">The name of the serial port.</param>
    /// <returns>What a connection on the port can do about the adapter's latency timer.</returns>
    public static FtdiDirectAccess Assess(string portName)
    {
        var adapter = FtdiAdapterSettings.FindAdapter(portName);
        if (adapter == null) return new FtdiDirectAccess(AdapterLatencyTimer.NotAdjustable, []);

        // Where D2XX can't be used the COM port is, and its timer is whatever Device Manager says.
        AdapterLatencyTimer ThroughComPort(AdapterLatencyTimer reason) =>
            adapter.IsLatencyTimerLowered ? AdapterLatencyTimer.LoweredInDriverSettings : reason;

        var candidates = adapter.SerialNumberCandidates;
        if (candidates.Count == 0)
        {
            return new FtdiDirectAccess(ThroughComPort(AdapterLatencyTimer.AdapterNotReachable), []);
        }

        try
        {
            if (!FtdiLibrary.IsAvailable())
            {
                return new FtdiDirectAccess(ThroughComPort(AdapterLatencyTimer.DriverLibraryUnavailable), []);
            }

            var devices = FtdiLibrary.ListDevices();
            var listed = candidates
                .Where(serialNumber => devices.Any(device => device.SerialNumber == serialNumber))
                .ToList();
            if (listed.Count > 0) return new FtdiDirectAccess(AdapterLatencyTimer.LoweredByApplication, listed);

            // D2XX lists an adapter something has open without its serial number, and it may be
            // this one: the application's own connection is shut down before the port is used, so
            // plan to reach it, and let opening it say so if it turns out to be another program's.
            if (devices.Any(device => device is { IsOpen: true, SerialNumber.Length: 0 }))
            {
                return new FtdiDirectAccess(AdapterLatencyTimer.LoweredByApplication, candidates);
            }

            return new FtdiDirectAccess(ThroughComPort(AdapterLatencyTimer.AdapterNotReachable), []);
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException
                                              or BadImageFormatException)
        {
            return new FtdiDirectAccess(ThroughComPort(AdapterLatencyTimer.DriverLibraryUnavailable), []);
        }
    }

    /// <inheritdoc />
    public bool DiscardBuffersBeforeWrite { get; set; } = true;

    /// <inheritdoc />
    /// <remarks>
    /// Retried for up to a second when the adapter isn't free, as the COM port connection is: the
    /// application's own connection on the port is shut down just before the line quality test
    /// opens it, and the driver can take a moment to let go.
    /// </remarks>
    public override async Task Open()
    {
        if (_handle != null) return;

        var deadline = DateTime.UtcNow + OpenRetryTimeout;
        while (true)
        {
            var handle = TryOpenAdapter(out var status);
            if (handle != null)
            {
                try
                {
                    Configure(handle);
                }
                catch
                {
                    handle.Dispose();
                    throw;
                }

                _handle = handle;
                IsOpen = true;
                return;
            }

            // D2XX can't name an adapter something else has open, so it reports one as missing as
            // often as it reports it busy. Anything else won't change by waiting.
            bool mayBeInUse = status is FtdiLibrary.Status.DeviceNotFound or FtdiLibrary.Status.DeviceNotOpened;
            if (!mayBeInUse)
            {
                throw new IOException(
                    $"Couldn't open the FTDI adapter on {_portName} ({FtdiLibrary.Describe(status)}).");
            }

            if (DateTime.UtcNow >= deadline)
            {
                throw new UnauthorizedAccessException(
                    $"The FTDI adapter on {_portName} couldn't be opened ({FtdiLibrary.Describe(status)}). " +
                    "Another program may be using it.");
            }

            await Task.Delay(OpenRetryInterval).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public override Task Close()
    {
        var handle = Interlocked.Exchange(ref _handle, null);
        if (handle != null)
        {
            // Wakes a read waiting for data, so it finds the connection closed rather than waiting
            // out its timeout. The event outlives this: the handle owns it until the adapter closes.
            handle.Received.Set();
            handle.Dispose();
        }

        IsOpen = false;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task WriteAsync(byte[] buffer)
    {
        var handle = OpenHandle();

        if (DiscardBuffersBeforeWrite)
        {
            Check(FtdiLibrary.Purge(handle, FtdiLibrary.PurgeReceive | FtdiLibrary.PurgeTransmit), "discard the buffers of");
        }

        // A write blocks until the adapter has taken every byte, which for a long message at a low
        // rate is as long as the message takes to send.
        return Task.Run(() =>
        {
            Check(FtdiLibrary.Write(handle, buffer, (uint)buffer.Length, out uint written), "write to");
            if (written < buffer.Length)
            {
                throw new TimeoutException($"Timed out writing to the FTDI adapter on {_portName}.");
            }
        });
    }

    /// <inheritdoc />
    /// <remarks>
    /// Returns as soon as any bytes are waiting, as a COM port read does, and waits on the event the
    /// library signals when bytes arrive rather than polling for them.
    /// </remarks>
    public override async Task<int> ReadAsync(byte[] buffer, CancellationToken token)
    {
        while (true)
        {
            var handle = OpenHandle();

            int count = ReadReceived(handle, buffer);
            if (count > 0) return count;

            try
            {
                await WaitForDataAsync(handle.Received, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // How the COM port connection reports a read that ran out of time.
                throw new TimeoutException();
            }
        }
    }

    /// <inheritdoc />
    public void SetBaudRate(int baudRate)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(baudRate);

        BaudRate = baudRate;

        if (_handle is { } handle)
        {
            Check(FtdiLibrary.SetBaudRate(handle, (uint)baudRate), "set the baud rate of");
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// A write has already handed every byte to the adapter when it returns, so this mostly waits
    /// out the time the frame takes on the wire, which covers the adapter's own transmit buffer.
    /// </remarks>
    public async Task WaitForTransmitCompleteAsync(int frameByteCount, CancellationToken token = default)
    {
        if (_handle is not { } handle) return;

        while (!token.IsCancellationRequested &&
               FtdiLibrary.GetStatus(handle, out _, out uint pending, out _) == FtdiLibrary.Status.Ok && pending > 0)
        {
            await Task.Delay(1, token).ConfigureAwait(false);
        }

        if (frameByteCount <= 0) return;

        var wireTime = TimeSpan.FromSeconds(frameByteCount * 10.0 / BaudRate);
        await Task.Delay(wireTime, token).ConfigureAwait(false);
    }

    /// <summary>
    /// Returns the name of the port, which OSDP.Net uses to name the connection in its messages.
    /// </summary>
    public override string ToString() => _portName;

    private FtdiHandle OpenHandle() =>
        _handle ?? throw new InvalidOperationException($"The connection to {_portName} isn't open.");

    /// <summary>
    /// Opens the adapter under whichever of its serial numbers D2XX knows it by.
    /// </summary>
    /// <param name="status">The status of the last attempt, for an error message.</param>
    /// <returns>The open adapter, or null when none of the serial numbers could be opened.</returns>
    /// <exception cref="IOException">The serial number belongs to an adapter on another port.</exception>
    private FtdiHandle? TryOpenAdapter(out FtdiLibrary.Status status)
    {
        status = FtdiLibrary.Status.DeviceNotFound;
        foreach (string serialNumber in _serialNumbers)
        {
            status = FtdiLibrary.OpenBySerialNumber(serialNumber, out var handle);
            if (status != FtdiLibrary.Status.Ok)
            {
                handle.Dispose();
                continue;
            }

            int portNumber = FtdiLibrary.GetComPortNumber(handle);
            if (portNumber == _portNumber) return handle;

            handle.Dispose();
            throw new IOException(
                $"The FTDI adapter with serial number {serialNumber} is on COM{portNumber}, not {_portName}.");
        }

        return null;
    }

    private void Configure(FtdiHandle handle)
    {
        Check(FtdiLibrary.SetBaudRate(handle, (uint)BaudRate), "set the baud rate of");
        Check(FtdiLibrary.SetDataCharacteristics(handle, FtdiLibrary.DataBits8, FtdiLibrary.StopBits1, FtdiLibrary.NoParity),
            "set the framing of");
        Check(FtdiLibrary.SetFlowControl(handle, FtdiLibrary.NoFlowControl, 0, 0), "turn off flow control on");

        // Both control lines deasserted, as the COM port leaves them, so an adapter that uses one to
        // drive the bus sees the same thing either way.
        Check(FtdiLibrary.ClearDtr(handle), "deassert DTR on");
        Check(FtdiLibrary.ClearRts(handle), "deassert RTS on");

        // An event character makes the adapter pass on what it holds early, which would make the
        // timing depend on what the bytes happen to be; whatever an earlier program set is cleared.
        Check(FtdiLibrary.SetChars(handle, 0, 0, 0, 0), "turn off the event character of");

        Check(FtdiLibrary.SetTimeouts(handle, ReadTimeoutMs, WriteTimeoutMs), "set the timeouts of");
        Check(FtdiLibrary.SetLatencyTimer(handle, LatencyTimerMs), "set the latency timer of");
        Check(FtdiLibrary.Purge(handle, FtdiLibrary.PurgeReceive | FtdiLibrary.PurgeTransmit), "discard the buffers of");
        Check(FtdiLibrary.SetEventNotification(handle, FtdiLibrary.ReceivedCharacterEvent, handle.Received.SafeWaitHandle),
            "watch for data on");
    }

    private int ReadReceived(FtdiHandle handle, byte[] buffer)
    {
        Check(FtdiLibrary.GetQueueStatus(handle, out uint received), "read from");
        if (received == 0) return 0;

        Check(FtdiLibrary.Read(handle, buffer, Math.Min(received, (uint)buffer.Length), out uint read), "read from");
        return (int)read;
    }

    /// <summary>
    /// Waits for the library to signal that data has arrived.
    /// </summary>
    /// <remarks>
    /// The event resets as the wait ends, and data can arrive between checking for it and waiting,
    /// so a wait can end without new data, or for data already read. The read loop checks again
    /// either way.
    /// </remarks>
    private static async Task WaitForDataAsync(WaitHandle received, CancellationToken token)
    {
        var signalled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var registration = ThreadPool.RegisterWaitForSingleObject(received,
            (state, _) => ((TaskCompletionSource)state!).TrySetResult(), signalled,
            Timeout.Infinite, executeOnlyOnce: true);
        try
        {
            await using (token.Register(() => signalled.TrySetCanceled(token)))
            {
                await signalled.Task.ConfigureAwait(false);
            }
        }
        finally
        {
            registration.Unregister(null);
        }
    }

    private void Check(FtdiLibrary.Status status, string action)
    {
        if (status != FtdiLibrary.Status.Ok)
        {
            throw new IOException(
                $"Couldn't {action} the FTDI adapter on {_portName} ({FtdiLibrary.Describe(status)}).");
        }
    }
}

/// <summary>
/// What a connection on a port can do about the adapter's latency timer, and the serial numbers to
/// reach the adapter through D2XX by when it can.
/// </summary>
/// <param name="LatencyTimer">What the connection can do about the latency timer.</param>
/// <param name="SerialNumbers">
/// The serial numbers D2XX may list the adapter under, or none when the COM port has to be used.
/// </param>
internal sealed record FtdiDirectAccess(AdapterLatencyTimer LatencyTimer, IReadOnlyList<string> SerialNumbers)
{
    /// <summary>Gets whether the adapter can be reached through D2XX.</summary>
    public bool CanConnect => LatencyTimer == AdapterLatencyTimer.LoweredByApplication;
}
