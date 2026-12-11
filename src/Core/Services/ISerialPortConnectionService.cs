using OSDP.Net.Connections;
using OSDPBench.Core.Models;

namespace OSDPBench.Core.Services;

/// <summary>
/// Represents a service that provides serial port connections for OSDP devices.
/// </summary>
public interface ISerialPortConnectionService : IOsdpConnection
{
    /// <summary>
    /// Available the serial ports
    /// </summary>
    /// <returns></returns>
    Task<IEnumerable<AvailableSerialPort>> FindAvailableSerialPorts();

    /// <summary>
    /// Retrieves a collection of serial port connections for OSDP discovery.
    /// </summary>
    /// <param name="portName">The name of the serial port to retrieve connections for.</param>
    /// <param name="rates">Optional array of baud rates to filter the connections by. If null, all baud rates will be included.</param>
    /// <returns>A collection of ISerialPortConnectionService objects representing the available connections for OSDP devices.</returns>
    IEnumerable<ISerialPortConnectionService> GetConnectionsForDiscovery(string portName, int[]? rates = null);

    /// <summary>
    /// Retrieves a serial port connection for the specified port name and baud rate.
    /// </summary>
    /// <param name="portName">The name of the serial port.</param>
    /// <param name="baudRate">The baud rate for the serial port.</param>
    /// <returns>An ISerialPortConnectionService object representing the serial port connection.</returns>
    ISerialPortConnectionService GetConnection(string portName, int baudRate);

    /// <summary>
    /// Retrieves a connection whose baud rate can be changed while it stays open, or null when
    /// the platform's serial implementation cannot do that.
    /// </summary>
    /// <param name="portName">The name of the serial port.</param>
    /// <param name="baudRate">The baud rate to open the port at.</param>
    /// <returns>A retunable connection, or null when the platform does not support retuning.</returns>
    /// <remarks>
    /// The line quality test sweeps baud rates and must retune the port in place; closing and
    /// reopening between rates is slow, can leave the handle briefly unavailable, and toggles the
    /// control lines in a way that disturbs the bus. Platforms whose connection cannot do this
    /// return null and the caller reports the feature as unavailable rather than failing later.
    /// </remarks>
    IRetunableOsdpConnection? GetRetunableConnection(string portName, int baudRate) =>
        // Implementations derive from OSDP.Net's SerialPortOsdpConnection, which is retunable, and most of them
        // live in the platform apps outside this solution, so the analyzer can't see a type that has both
        // ReSharper disable once SuspiciousTypeConversion.Global
        GetConnection(portName, baudRate) as IRetunableOsdpConnection;

    /// <summary>
    /// Gets what the connection <see cref="GetRetunableConnection"/> returns for a port can do
    /// about the latency timer of the USB serial adapter behind it.
    /// </summary>
    /// <param name="portName">The name of the serial port.</param>
    /// <returns>
    /// Whether the timer will be short while the connection has the port, and if not, why not.
    /// </returns>
    /// <remarks>
    /// A USB serial adapter holds the bytes it receives until its buffer fills or its latency
    /// timer expires, 16 ms by default on FTDI adapters, and that wait is part of every response
    /// time the line quality test measures. The page warns when the timer can't be lowered, and
    /// the report records whether it was, so the times can be read for what they are. Platforms
    /// that cannot find out leave it to this default, and the report shows a blank for the
    /// technician to fill in.
    /// </remarks>
    AdapterLatencyTimer GetAdapterLatencyTimer(string portName) => AdapterLatencyTimer.Unknown;
}
