namespace OSDPBench.Core.Models;

/// <summary>
/// What a connection on a port can do about the latency timer of the USB serial adapter behind
/// it.
/// </summary>
/// <remarks>
/// A USB serial adapter holds the bytes it receives until its buffer fills or its latency timer
/// expires, 16 ms by default on FTDI adapters, and that wait is part of every response time the
/// line quality test measures. Some adapters can be driven so the timer is short; others can't,
/// and the reasons differ in what the technician can do about them.
/// </remarks>
public enum AdapterLatencyTimer
{
    /// <summary>The platform can't tell what adapter is behind the port.</summary>
    Unknown,

    /// <summary>
    /// The application drives the adapter directly and runs it with a 1 ms latency timer while
    /// it has the port.
    /// </summary>
    LoweredByApplication,

    /// <summary>
    /// The application can't lower the timer, but it is already set below the adapter's default
    /// in the adapter's driver settings.
    /// </summary>
    LoweredInDriverSettings,

    /// <summary>
    /// The adapter isn't one whose latency timer the application can lower.
    /// </summary>
    NotAdjustable,

    /// <summary>
    /// The adapter's timer is at its default, and the vendor library the application drives it
    /// through can't be loaded.
    /// </summary>
    DriverLibraryUnavailable,

    /// <summary>
    /// The adapter's timer is at its default, and the vendor library the application drives it
    /// through doesn't list the adapter.
    /// </summary>
    AdapterNotReachable
}
