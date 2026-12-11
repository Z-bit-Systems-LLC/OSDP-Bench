using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace OSDPBench.Windows.Services;

/// <summary>
/// Calls into FTDI's D2XX library, which reaches an FTDI adapter directly rather than through the
/// virtual COM port the same driver package provides.
/// </summary>
/// <remarks>
/// FTDI's driver package installs the library in the system folder, so it is only ever loaded from
/// there and never from beside the application.
/// </remarks>
internal static class FtdiLibrary
{
    private const string Library = "ftd2xx.dll";

    private const uint OpenBySerialNumberFlag = 1;
    private const uint DeviceOpenedFlag = 1;

    /// <summary>Discards what the adapter has received.</summary>
    public const uint PurgeReceive = 1;

    /// <summary>Discards what the adapter has yet to send.</summary>
    public const uint PurgeTransmit = 2;

    /// <summary>Signals the notification event when the adapter receives data.</summary>
    public const uint ReceivedCharacterEvent = 1;

    /// <summary>Eight data bits.</summary>
    public const byte DataBits8 = 8;

    /// <summary>One stop bit.</summary>
    public const byte StopBits1 = 0;

    /// <summary>No parity.</summary>
    public const byte NoParity = 0;

    /// <summary>No flow control.</summary>
    public const ushort NoFlowControl = 0;

    /// <summary>The result every D2XX function returns; the values the application acts on.</summary>
    public enum Status : uint
    {
        /// <summary>The call succeeded.</summary>
        Ok = 0,

        /// <summary>No adapter matches, which is also how an adapter another program has open looks.</summary>
        DeviceNotFound = 2,

        /// <summary>The adapter couldn't be opened, normally because another program has it.</summary>
        DeviceNotOpened = 3
    }

    /// <summary>An adapter as D2XX lists it.</summary>
    /// <param name="IsOpen">Whether a program has the adapter open.</param>
    /// <param name="SerialNumber">
    /// The adapter's serial number, which D2XX leaves blank for an adapter another program has open.
    /// </param>
    public readonly record struct Device(bool IsOpen, string SerialNumber);

    private static bool _isLoaded;

    /// <summary>
    /// Gets whether the library can be loaded, which it can't when FTDI's driver package didn't
    /// install it or installed one for another processor architecture.
    /// </summary>
    public static bool IsAvailable()
    {
        // A failure isn't remembered, so a driver installed while the application runs is found.
        if (!_isLoaded)
        {
            _isLoaded = NativeLibrary.TryLoad(Library, typeof(FtdiLibrary).Assembly, DllImportSearchPath.System32, out _);
        }

        return _isLoaded;
    }

    /// <summary>
    /// Lists the FTDI adapters plugged in.
    /// </summary>
    public static IReadOnlyList<Device> ListDevices()
    {
        if (CreateDeviceInfoList(out uint count) != Status.Ok) return [];

        var devices = new List<Device>((int)count);
        var serialNumber = new byte[16];
        var description = new byte[64];
        for (uint index = 0; index < count; index++)
        {
            Array.Clear(serialNumber);
            if (GetDeviceInfoDetail(index, out uint flags, out _, out _, out _, serialNumber, description, out _) !=
                Status.Ok)
            {
                continue;
            }

            devices.Add(new Device((flags & DeviceOpenedFlag) != 0, ReadString(serialNumber)));
        }

        return devices;
    }

    /// <summary>
    /// Opens the adapter with a serial number.
    /// </summary>
    /// <param name="serialNumber">The serial number as D2XX lists it.</param>
    /// <param name="handle">The open adapter, or an invalid handle when the call fails.</param>
    /// <returns>The status of the call.</returns>
    public static Status OpenBySerialNumber(string serialNumber, out FtdiHandle handle) =>
        OpenEx(Encoding.ASCII.GetBytes(serialNumber + '\0'), OpenBySerialNumberFlag, out handle);

    /// <summary>
    /// Gets the number of the COM port the adapter's virtual COM port driver gives it.
    /// </summary>
    /// <returns>The port number, or -1 when the adapter has no COM port or the call fails.</returns>
    public static int GetComPortNumber(FtdiHandle handle) =>
        GetComPortNumber(handle, out int portNumber) == Status.Ok ? portNumber : -1;

    /// <summary>
    /// Describes a status for an error message.
    /// </summary>
    public static string Describe(Status status) => Enum.IsDefined(status)
        ? status.ToString()
        : $"D2XX status {(uint)status}";

    private static string ReadString(byte[] buffer)
    {
        // The library writes a terminated string and leaves whatever was there after it.
        int length = Array.IndexOf(buffer, (byte)0);
        return Encoding.ASCII.GetString(buffer, 0, length < 0 ? buffer.Length : length);
    }

    [DllImport(Library, EntryPoint = "FT_CreateDeviceInfoList", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern Status CreateDeviceInfoList(out uint count);

    [DllImport(Library, EntryPoint = "FT_GetDeviceInfoDetail", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern Status GetDeviceInfoDetail(uint index, out uint flags, out uint type, out uint id,
        out uint locationId, byte[] serialNumber, byte[] description, out IntPtr handle);

    [DllImport(Library, EntryPoint = "FT_OpenEx", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern Status OpenEx(byte[] serialNumber, uint flags, out FtdiHandle handle);

    /// <summary>Closes an adapter. Called only by <see cref="FtdiHandle"/>.</summary>
    [DllImport(Library, EntryPoint = "FT_Close", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern Status Close(IntPtr handle);

    [DllImport(Library, EntryPoint = "FT_GetComPortNumber", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern Status GetComPortNumber(FtdiHandle handle, out int portNumber);

    /// <summary>Sets the line rate.</summary>
    [DllImport(Library, EntryPoint = "FT_SetBaudRate", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern Status SetBaudRate(FtdiHandle handle, uint baudRate);

    /// <summary>Sets the data bits, stop bits and parity.</summary>
    [DllImport(Library, EntryPoint = "FT_SetDataCharacteristics", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern Status SetDataCharacteristics(FtdiHandle handle, byte dataBits, byte stopBits,
        byte parity);

    /// <summary>Sets the flow control.</summary>
    [DllImport(Library, EntryPoint = "FT_SetFlowControl", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern Status SetFlowControl(FtdiHandle handle, ushort flowControl, byte xon, byte xoff);

    /// <summary>Sets the event and error characters, and whether each is in use.</summary>
    [DllImport(Library, EntryPoint = "FT_SetChars", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern Status SetChars(FtdiHandle handle, byte eventCharacter, byte eventCharacterEnabled,
        byte errorCharacter, byte errorCharacterEnabled);

    /// <summary>Deasserts the DTR line.</summary>
    [DllImport(Library, EntryPoint = "FT_ClrDtr", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern Status ClearDtr(FtdiHandle handle);

    /// <summary>Deasserts the RTS line.</summary>
    [DllImport(Library, EntryPoint = "FT_ClrRts", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern Status ClearRts(FtdiHandle handle);

    /// <summary>Sets how long a read and a write may block, in milliseconds.</summary>
    [DllImport(Library, EntryPoint = "FT_SetTimeouts", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern Status SetTimeouts(FtdiHandle handle, uint readTimeout, uint writeTimeout);

    /// <summary>Sets how long the adapter holds received bytes before passing them on.</summary>
    [DllImport(Library, EntryPoint = "FT_SetLatencyTimer", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern Status SetLatencyTimer(FtdiHandle handle, byte milliseconds);

    /// <summary>Discards buffered data in the directions the mask names.</summary>
    [DllImport(Library, EntryPoint = "FT_Purge", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern Status Purge(FtdiHandle handle, uint mask);

    /// <summary>Sets the event the library signals for the conditions the mask names.</summary>
    [DllImport(Library, EntryPoint = "FT_SetEventNotification", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern Status SetEventNotification(FtdiHandle handle, uint mask, SafeWaitHandle notification);

    /// <summary>Gets how many received bytes are waiting to be read.</summary>
    [DllImport(Library, EntryPoint = "FT_GetQueueStatus", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern Status GetQueueStatus(FtdiHandle handle, out uint receivedBytes);

    /// <summary>Gets how many bytes are waiting in each direction.</summary>
    [DllImport(Library, EntryPoint = "FT_GetStatus", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern Status GetStatus(FtdiHandle handle, out uint receivedBytes, out uint transmitBytes,
        out uint events);

    /// <summary>Reads received bytes, blocking until they arrive or the read timeout passes.</summary>
    [DllImport(Library, EntryPoint = "FT_Read", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern Status Read(FtdiHandle handle, byte[] buffer, uint bytesToRead, out uint bytesRead);

    /// <summary>Writes bytes, blocking until the adapter takes them or the write timeout passes.</summary>
    [DllImport(Library, EntryPoint = "FT_Write", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern Status Write(FtdiHandle handle, byte[] buffer, uint bytesToWrite, out uint bytesWritten);
}

/// <summary>
/// An adapter opened through D2XX, closed when the last call using it has returned.
/// </summary>
/// <remarks>
/// A safe handle, rather than a bare pointer, because a connection can be closed while a read or a
/// write is still in the library on another thread, and closing the adapter underneath that call
/// would leave the library using a handle it has freed.
/// </remarks>
internal sealed class FtdiHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    private AutoResetEvent? _received;

    /// <summary>
    /// Initializes an invalid handle, for the library to fill in.
    /// </summary>
    public FtdiHandle() : base(ownsHandle: true)
    {
    }

    /// <summary>
    /// Gets the event the library signals when the adapter receives data.
    /// </summary>
    /// <remarks>
    /// Owned by the handle because the library keeps signalling it until the adapter is closed, so
    /// it must outlive every call that could still be using the adapter.
    /// </remarks>
    public AutoResetEvent Received => _received ??= new AutoResetEvent(false);

    /// <inheritdoc />
    protected override bool ReleaseHandle()
    {
        var status = FtdiLibrary.Close(handle);
        _received?.Dispose();
        return status == FtdiLibrary.Status.Ok;
    }
}
