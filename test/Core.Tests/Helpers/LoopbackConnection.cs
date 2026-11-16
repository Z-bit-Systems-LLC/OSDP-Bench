using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using OSDP.Net.Connections;

namespace OSDPBench.Core.Tests.Helpers;

/// <summary>
/// An in-memory stand-in for a pair of serial ports wired together, so a line quality controller
/// and responder can be driven against each other without hardware.
/// </summary>
/// <remarks>
/// Modelled on the loopback in OSDP.Net's own line quality tests. Baud rate changes are recorded
/// but have no effect on delivery, so this covers protocol and state, not timing or signal
/// integrity. A read timeout surfaces as <see cref="TimeoutException"/>, as it does on
/// <see cref="SerialPortOsdpConnection"/>, the connection used in the field.
/// </remarks>
internal sealed class LoopbackConnection : IRetunableOsdpConnection
{
    private readonly string _name;
    private readonly ConcurrentQueue<byte> _inbound;
    private readonly SemaphoreSlim _inboundSignal;
    private readonly ConcurrentQueue<byte> _outbound;
    private readonly SemaphoreSlim _outboundSignal;

    private LoopbackConnection(string name, ConcurrentQueue<byte> inbound, SemaphoreSlim inboundSignal,
        ConcurrentQueue<byte> outbound, SemaphoreSlim outboundSignal)
    {
        _name = name;
        _inbound = inbound;
        _inboundSignal = inboundSignal;
        _outbound = outbound;
        _outboundSignal = outboundSignal;
    }

    /// <summary>
    /// Creates two connections wired to each other, both closed and at 9600 baud.
    /// </summary>
    public static (LoopbackConnection Controller, LoopbackConnection Responder) CreatePair()
    {
        var controllerToResponder = new ConcurrentQueue<byte>();
        var controllerToResponderSignal = new SemaphoreSlim(0);
        var responderToController = new ConcurrentQueue<byte>();
        var responderToControllerSignal = new SemaphoreSlim(0);

        var controller = new LoopbackConnection("Controller loopback",
            responderToController, responderToControllerSignal,
            controllerToResponder, controllerToResponderSignal);

        var responder = new LoopbackConnection("Responder loopback",
            controllerToResponder, controllerToResponderSignal,
            responderToController, responderToControllerSignal);

        return (controller, responder);
    }

    /// <summary>Gets or sets an exception that <see cref="Open"/> fails with.</summary>
    public Exception OpenFailure { get; set; }

    /// <summary>Gets how many times the connection has been closed.</summary>
    public int CloseCount { get; private set; }

    /// <summary>Gets a value indicating whether the connection has been disposed.</summary>
    public bool IsDisposed { get; private set; }

    /// <inheritdoc />
    public int BaudRate { get; private set; } = 9600;

    /// <inheritdoc />
    public bool IsOpen { get; private set; }

    /// <inheritdoc />
    public TimeSpan ReplyTimeout { get; set; } = TimeSpan.FromMilliseconds(200);

    /// <inheritdoc />
    public bool DiscardBuffersBeforeWrite { get; set; } = true;

    /// <inheritdoc />
    public void SetBaudRate(int baudRate) => BaudRate = baudRate;

    /// <inheritdoc />
    public Task WaitForTransmitCompleteAsync(int frameByteCount, CancellationToken token = default) =>
        Task.CompletedTask;

    /// <inheritdoc />
    public Task Open()
    {
        if (OpenFailure != null) return Task.FromException(OpenFailure);

        IsOpen = true;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task Close()
    {
        CloseCount++;
        IsOpen = false;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task WriteAsync(byte[] buffer)
    {
        if (DiscardBuffersBeforeWrite)
        {
            while (_inboundSignal.Wait(0))
            {
                _inbound.TryDequeue(out _);
            }
        }

        foreach (byte value in buffer)
        {
            _outbound.Enqueue(value);
            _outboundSignal.Release();
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<int> ReadAsync(byte[] buffer, CancellationToken token)
    {
        try
        {
            await _inboundSignal.WaitAsync(token);
        }
        catch (OperationCanceledException)
        {
            throw new TimeoutException();
        }

        int count = 0;
        if (_inbound.TryDequeue(out byte first))
        {
            buffer[count++] = first;
        }

        // Take whatever else is already queued, up to the caller's buffer size.
        while (count < buffer.Length && _inboundSignal.Wait(0))
        {
            if (_inbound.TryDequeue(out byte next))
            {
                buffer[count++] = next;
            }
            else
            {
                _inboundSignal.Release();
                break;
            }
        }

        return count;
    }

    /// <inheritdoc />
    public void Dispose() => IsDisposed = true;

    /// <inheritdoc />
    public override string ToString() => _name;
}
