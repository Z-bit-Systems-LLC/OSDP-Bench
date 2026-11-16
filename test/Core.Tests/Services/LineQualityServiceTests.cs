using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Moq;
using NUnit.Framework;
using OSDP.Net.Connections;
using OSDP.Net.LineQuality;
using OSDP.Net.Tracing;
using OSDPBench.Core.Services;
using OSDPBench.Core.Tests.Helpers;

namespace OSDPBench.Core.Tests.Services
{
    [TestFixture]
    public class LineQualityServiceTests
    {
        private const string PortName = "COM1";
        private const int BaselineBaudRate = 9600;
        private static readonly TimeSpan EventWait = TimeSpan.FromSeconds(5);

        private Mock<ISerialPortConnectionService> _connectionServiceMock = null!;
        private LineQualityService _service = null!;
        private int _busyChangedCount;

        [SetUp]
        public void Setup()
        {
            _connectionServiceMock = new Mock<ISerialPortConnectionService>();
            _service = CreateService(_connectionServiceMock.Object);

            _busyChangedCount = 0;
            _service.BusyChanged += (_, _) => Interlocked.Increment(ref _busyChangedCount);
        }

        /// <summary>
        /// Creates a service that captures the given context, or none.
        /// </summary>
        /// <remarks>
        /// The service posts events to the context it was created on, and NUnit runs tests under a
        /// context that queues posted callbacks. Created there, an event would arrive at some later
        /// await rather than when it was raised, and an assertion straight after the call would be
        /// timing-dependent. Without a context the service raises events inline.
        /// </remarks>
        private static LineQualityService CreateService(ISerialPortConnectionService connectionService,
            SynchronizationContext context = null)
        {
            var previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(context);
            try
            {
                return new LineQualityService(connectionService);
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previous);
            }
        }

        [TearDown]
        public async Task TearDown()
        {
            // A test that fails part way must not leave a responder loop running into the next one.
            await _service.StopResponderAsync();
        }

        private void ProvideConnection(IRetunableOsdpConnection connection) =>
            _connectionServiceMock
                .Setup(service => service.GetRetunableConnection(PortName, BaselineBaudRate))
                .Returns(connection);

        private static LineQualityOptions NoBaudRates() => new() { BaudRates = [] };

        [Test]
        public void Constructor_RefusesANullConnectionService()
        {
            Assert.Throws<ArgumentNullException>(() => _ = new LineQualityService(null!));
        }

        [Test]
        public void InitialState_IsIdle()
        {
            Assert.Multiple(() =>
            {
                Assert.That(_service.IsTestRunning, Is.False);
                Assert.That(_service.IsResponderRunning, Is.False);
                Assert.That(_service.IsBusy, Is.False);
                Assert.That(_service.ResponderBaudRate, Is.Zero);
            });
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("   ")]
        public void IsSupported_IsFalseWithoutAPortName(string portName)
        {
            Assert.Multiple(() =>
            {
                Assert.That(_service.IsSupported(portName!), Is.False);
                _connectionServiceMock.Verify(
                    service => service.GetRetunableConnection(It.IsAny<string>(), It.IsAny<int>()), Times.Never,
                    "There is no port to ask about.");
            });
        }

        [Test]
        public void IsSupported_IsFalseWhenThePlatformCannotRetune()
        {
            ProvideConnection(null);

            Assert.That(_service.IsSupported(PortName), Is.False);
        }

        [Test]
        public void IsSupported_IsTrueAndReleasesTheConnectionItAskedFor()
        {
            var connectionMock = new Mock<IRetunableOsdpConnection>();
            ProvideConnection(connectionMock.Object);

            Assert.Multiple(() =>
            {
                Assert.That(_service.IsSupported(PortName), Is.True);
                connectionMock.Verify(connection => connection.Dispose(), Times.Once,
                    "Asking whether the port is supported must not leave it held.");
            });
        }

        [Test]
        public async Task RunTestAsync_RefusesNullOptions()
        {
            await Assert.ThrowsAsync<ArgumentNullException>(() =>
                _service.RunTestAsync(PortName, null!, CancellationToken.None));
        }

        [TestCase("")]
        [TestCase("   ")]
        public async Task RunTestAsync_RefusesAMissingPortName(string portName)
        {
            await Assert.ThrowsAsync<ArgumentException>(() =>
                _service.RunTestAsync(portName, NoBaudRates(), CancellationToken.None));

            Assert.That(_service.IsBusy, Is.False);
        }

        [Test]
        public async Task RunTestAsync_ThrowsAndStaysIdleWhenThePlatformCannotRetune()
        {
            ProvideConnection(null);

            await Assert.ThrowsAsync<PlatformNotSupportedException>(() =>
                _service.RunTestAsync(PortName, NoBaudRates(), CancellationToken.None));

            Assert.Multiple(() =>
            {
                Assert.That(_service.IsBusy, Is.False);
                Assert.That(_busyChangedCount, Is.Zero, "Nothing started, so nothing should report busy.");
            });
        }

        [Test]
        public async Task RunTestAsync_ReleasesThePortWhenTheRunFails()
        {
            var connectionMock = new Mock<IRetunableOsdpConnection>();
            ProvideConnection(connectionMock.Object);

            await Assert.ThrowsAsync<LineQualityException>(() =>
                _service.RunTestAsync(PortName, NoBaudRates(), CancellationToken.None));

            Assert.Multiple(() =>
            {
                Assert.That(_service.IsTestRunning, Is.False);
                Assert.That(_busyChangedCount, Is.EqualTo(2), "Busy on the way in, idle on the way out.");
                connectionMock.Verify(connection => connection.Close(), Times.Once);
                connectionMock.Verify(connection => connection.Dispose(), Times.Once);
            });
        }

        [Test]
        public async Task RunTestAsync_AFailureToCloseDoesNotMaskTheResultOfTheRun()
        {
            var connectionMock = new Mock<IRetunableOsdpConnection>();
            connectionMock.Setup(connection => connection.Close()).ThrowsAsync(new IOException("Port vanished"));
            ProvideConnection(connectionMock.Object);

            await Assert.ThrowsAsync<LineQualityException>(() =>
                _service.RunTestAsync(PortName, NoBaudRates(), CancellationToken.None));

            Assert.Multiple(() =>
            {
                connectionMock.Verify(connection => connection.Dispose(), Times.Once,
                    "The connection must still be disposed when closing it failed.");
                Assert.That(_service.IsTestRunning, Is.False);
            });
        }

        [Test]
        public async Task RunTestAsync_HoldsThePortUntilTheRunEnds()
        {
            // Holding Open() pending keeps the run in progress for as long as the test needs.
            var open = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var connectionMock = new Mock<IRetunableOsdpConnection>();
            connectionMock.Setup(connection => connection.Open()).Returns(open.Task);
            ProvideConnection(connectionMock.Object);

            var run = _service.RunTestAsync(PortName, new LineQualityOptions { BaudRates = [BaselineBaudRate] },
                CancellationToken.None);

            Assert.Multiple(() =>
            {
                Assert.That(_service.IsTestRunning, Is.True);
                Assert.That(_service.IsBusy, Is.True);
                Assert.That(_service.IsResponderRunning, Is.False);
            });
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                _service.RunTestAsync(PortName, NoBaudRates(), CancellationToken.None));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                _service.StartResponderAsync(PortName, LineQualityProtocol.TestAddress));

            open.SetException(new IOException("Port in use"));

            await Assert.ThrowsAsync<IOException>(() => run);
            Assert.Multiple(() =>
            {
                Assert.That(_service.IsBusy, Is.False);
                Assert.That(_busyChangedCount, Is.EqualTo(2));
            });

            // Once released, the port can be used again.
            ProvideConnection(LoopbackConnection.CreatePair().Responder);
            await _service.StartResponderAsync(PortName, LineQualityProtocol.TestAddress);
            Assert.That(_service.IsResponderRunning, Is.True);
        }

        [Test]
        public async Task StartResponderAsync_ThrowsAndStaysIdleWhenThePlatformCannotRetune()
        {
            ProvideConnection(null);

            await Assert.ThrowsAsync<PlatformNotSupportedException>(() =>
                _service.StartResponderAsync(PortName, LineQualityProtocol.TestAddress));

            Assert.That(_service.IsBusy, Is.False);
        }

        [Test]
        public async Task StopResponderAsync_DoesNothingWhenNoResponderIsRunning()
        {
            var stopped = 0;
            _service.ResponderStopped += (_, _) => stopped++;

            await _service.StopResponderAsync();

            Assert.Multiple(() =>
            {
                Assert.That(stopped, Is.Zero);
                Assert.That(_busyChangedCount, Is.Zero);
            });
        }

        [Test]
        public async Task Responder_HoldsThePortUntilStopped()
        {
            var connection = LoopbackConnection.CreatePair().Responder;
            ProvideConnection(connection);

            var stoppedWith = new List<Exception>();
            _service.ResponderStopped += (_, exception) => stoppedWith.Add(exception);

            await _service.StartResponderAsync(PortName, LineQualityProtocol.TestAddress);

            Assert.Multiple(() =>
            {
                Assert.That(_service.IsResponderRunning, Is.True);
                Assert.That(_service.IsBusy, Is.True);
                Assert.That(_service.IsTestRunning, Is.False);
                Assert.That(_service.ResponderBaudRate, Is.EqualTo(BaselineBaudRate));
                Assert.That(connection.IsOpen, Is.True, "The responder opens the port it was given.");
            });
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                _service.StartResponderAsync(PortName, LineQualityProtocol.TestAddress));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                _service.RunTestAsync(PortName, NoBaudRates(), CancellationToken.None));

            await _service.StopResponderAsync();

            Assert.Multiple(() =>
            {
                Assert.That(_service.IsResponderRunning, Is.False);
                Assert.That(_service.IsBusy, Is.False);
                Assert.That(_service.ResponderBaudRate, Is.Zero);
                Assert.That(stoppedWith, Is.EqualTo(new Exception[] { null }),
                    "A requested stop is reported once, without a failure.");
                Assert.That(connection.CloseCount, Is.EqualTo(1));
                Assert.That(connection.IsDisposed, Is.True);
                Assert.That(_busyChangedCount, Is.EqualTo(2));
            });
        }

        [Test]
        public async Task StopResponderAsync_CalledTwiceAtOnceStopsTheResponderOnce()
        {
            var connection = LoopbackConnection.CreatePair().Responder;
            ProvideConnection(connection);

            var stopped = 0;
            _service.ResponderStopped += (_, _) => Interlocked.Increment(ref stopped);

            await _service.StartResponderAsync(PortName, LineQualityProtocol.TestAddress);
            await Task.WhenAll(_service.StopResponderAsync(), _service.StopResponderAsync());

            Assert.Multiple(() =>
            {
                Assert.That(stopped, Is.EqualTo(1));
                Assert.That(connection.CloseCount, Is.EqualTo(1));
                Assert.That(_service.IsResponderRunning, Is.False);
            });
        }

        [Test]
        public async Task Responder_ReportsAFailureAndReleasesThePort()
        {
            var failure = new IOException("Access to the port is denied");
            var connection = LoopbackConnection.CreatePair().Responder;
            connection.OpenFailure = failure;
            ProvideConnection(connection);

            var stopped = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
            _service.ResponderStopped += (_, exception) => stopped.TrySetResult(exception);

            await _service.StartResponderAsync(PortName, LineQualityProtocol.TestAddress);

            Assert.That(await stopped.Task.WaitAsync(EventWait), Is.SameAs(failure));
            Assert.Multiple(() =>
            {
                Assert.That(_service.IsResponderRunning, Is.False,
                    "A responder that failed on its own must not keep the port claimed.");
                Assert.That(connection.IsDisposed, Is.True);
            });

            await Assert.DoesNotThrowAsync(() => _service.StopResponderAsync(),
                "Stopping a responder that already failed is harmless.");
        }

        [Test]
        public async Task RunTestAsync_AgainstAResponderOnTheOtherEnd_PassesAndReportsBothSides()
        {
            var (controllerConnection, responderConnection) = LoopbackConnection.CreatePair();

            var controllerPortMock = new Mock<ISerialPortConnectionService>();
            controllerPortMock
                .Setup(service => service.GetRetunableConnection(PortName, BaselineBaudRate))
                .Returns(controllerConnection);
            var controller = CreateService(controllerPortMock.Object);

            const string responderPortName = "COM2";
            _connectionServiceMock
                .Setup(service => service.GetRetunableConnection(responderPortName, BaselineBaudRate))
                .Returns(responderConnection);

            var traffic = new ConcurrentQueue<TraceDirection>();
            controller.TrafficObserved += (_, direction) => traffic.Enqueue(direction);

            var exchanges = 0;
            var responderBaudRates = new ConcurrentQueue<int>();
            _service.ResponderExchangeCompleted += (_, _) => Interlocked.Increment(ref exchanges);
            _service.ResponderBaudRateChanged += (_, args) => responderBaudRates.Enqueue(args.BaudRate);

            await _service.StartResponderAsync(responderPortName, LineQualityProtocol.TestAddress);

            var report = await controller.RunTestAsync(PortName,
                new LineQualityOptions
                {
                    Profile = TestProfile.Screening,
                    BaudRates = [BaselineBaudRate, 19200],
                    BaudRateSettleDelay = TimeSpan.FromMilliseconds(10)
                },
                CancellationToken.None);

            // The responder retunes back to the baseline a settle delay after acknowledging it,
            // which can be after the controller has already finished.
            await WaitUntil(() => responderBaudRates.Count >= 2);

            Assert.Multiple(() =>
            {
                Assert.That(report.OverallVerdict, Is.EqualTo(LineQualityVerdict.Pass));
                Assert.That(report.BaudRates.Select(result => result.BaudRate),
                    Is.EqualTo(new[] { BaselineBaudRate, 19200 }));
                Assert.That(report.BaudRates.All(result => result.PacketsReceived == result.PacketsSent),
                    Is.True, "A loopback loses nothing.");
                Assert.That(exchanges, Is.GreaterThanOrEqualTo(report.BaudRates.Sum(result => result.PacketsSent)),
                    "Every echo the controller sent should reach the responder's subscribers.");
                Assert.That(responderBaudRates, Is.EqualTo(new[] { 19200, BaselineBaudRate }),
                    "The responder follows the sweep up and is returned to the baseline at the end.");
                Assert.That(traffic, Does.Contain(TraceDirection.Output).And.Contain(TraceDirection.Input));
                Assert.That(controller.IsTestRunning, Is.False);
                Assert.That(controllerConnection.IsDisposed, Is.True);
                Assert.That(_service.IsResponderRunning, Is.True, "The controller finishing does not stop the responder.");
                Assert.That(_service.ResponderBaudRate, Is.EqualTo(BaselineBaudRate));
            });
        }

        [Test]
        public async Task Events_AreDeliveredOnTheContextThatCreatedTheService()
        {
            var context = new QueueingSynchronizationContext();
            var service = CreateService(_connectionServiceMock.Object, context);

            var busyChanged = 0;
            service.BusyChanged += (_, _) => busyChanged++;
            ProvideConnection(new Mock<IRetunableOsdpConnection>().Object);

            await Assert.ThrowsAsync<LineQualityException>(() =>
                service.RunTestAsync(PortName, NoBaudRates(), CancellationToken.None));

            Assert.That(busyChanged, Is.Zero, "Events must be posted to the context, not raised inline.");

            context.RunPending();

            Assert.That(busyChanged, Is.EqualTo(2));
        }

        private static async Task WaitUntil(Func<bool> condition)
        {
            var deadline = DateTime.UtcNow + EventWait;
            while (!condition() && DateTime.UtcNow < deadline)
            {
                await Task.Delay(20);
            }
        }

        /// <summary>
        /// Holds posted callbacks until the test runs them, so it can tell posted from inline.
        /// </summary>
        private sealed class QueueingSynchronizationContext : SynchronizationContext
        {
            private readonly ConcurrentQueue<(SendOrPostCallback Callback, object State)> _pending = new();

            public override void Post(SendOrPostCallback d, object state) => _pending.Enqueue((d, state));

            public void RunPending()
            {
                while (_pending.TryDequeue(out var item))
                {
                    item.Callback(item.State);
                }
            }
        }
    }
}
