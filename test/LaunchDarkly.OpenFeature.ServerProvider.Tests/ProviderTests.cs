using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using LaunchDarkly.Logging;
using LaunchDarkly.Sdk;
using LaunchDarkly.Sdk.Server;
using LaunchDarkly.Sdk.Server.Interfaces;
using Moq;
using OpenFeature.Constant;
using OpenFeature.Model;
using Xunit;
using LaunchDarkly.Sdk.Server.Integrations;
using LaunchDarkly.Sdk.Server.Subsystems;
using Xunit.Abstractions;
using Timer = System.Timers.Timer;

namespace LaunchDarkly.OpenFeature.ServerProvider.Tests
{
    public class ProviderTests
    {
        private readonly EvalContextConverter _converter =
            new EvalContextConverter(Components.NoLogging.Build(null).LogAdapter.Logger("test"));

        private ITestOutputHelper _outHelper;

        public ProviderTests(ITestOutputHelper outHelper)
        {
            _outHelper = outHelper;
        }

        [Fact(Timeout = 5000)]
        public void ItCanProvideMetaData()
        {
            var provider = new Provider(Configuration.Builder("").Offline(true).Build());

            Assert.Equal("LaunchDarkly.OpenFeature.ServerProvider", provider.GetMetadata().Name);
        }

        [Fact]
        public void ItRejectsNullConfiguration()
        {
            Assert.Throws<ArgumentNullException>("config", () => new Provider((Configuration)null));
            Assert.Throws<ArgumentNullException>("config", () => new Provider(null, TimeSpan.Zero));
        }

        [Fact(Timeout = 5000)]
        public async Task ItHandlesValidInitializationWhenClientIsImmediatelyReady()
        {
            var provider = new Provider(Configuration.Builder("").Offline(true).Build());

            await provider.InitializeAsync(EvaluationContext.Builder().Set("key", "test").Build());
        }

        [Fact(Timeout = 5000)]
        public async Task ItHandlesMultipleCallsToInitialize()
        {
            var provider = new Provider(Configuration.Builder("").Offline(true).Build());

            await provider.InitializeAsync(EvaluationContext.Builder().Set("key", "test").Build());
            await provider.InitializeAsync(EvaluationContext.Builder().Set("key", "test").Build());
        }

        [Fact(Timeout = 5000)]
        public async Task ItHandlesValidInitializationWhenClientIsReadyAfterADelay()
        {
            var mockClient = new Mock<ILdClient>();
            mockClient.Setup(l => l.GetLogger())
                .Returns(Components.NoLogging.Build(null).LogAdapter.Logger(null));

            var mockDataSourceStatus = new Mock<IDataSourceStatusProvider>();
            mockDataSourceStatus.Setup(l => l.Status).Returns(new DataSourceStatus
            {
                State = DataSourceState.Initializing
            });
            mockClient.Setup(l => l.DataSourceStatusProvider).Returns(mockDataSourceStatus.Object);

            var mockFlagTracker = new Mock<IFlagTracker>();
            mockClient.Setup(l => l.FlagTracker).Returns(mockFlagTracker.Object);

            var provider = new Provider(mockClient.Object, waitIndefinitely: true);

            // Setup a timer to indicate that the client has initialized after some amount of time.
            var completionTimer = new Timer(100);
            completionTimer.AutoReset = false;
            completionTimer.Elapsed += (sender, args) =>
            {
                mockDataSourceStatus.Raise(e => e.StatusChanged += null,
                    mockDataSourceStatus.Object,
                    new DataSourceStatus {State = DataSourceState.Valid});
            };
            completionTimer.Start();

            await provider.InitializeAsync(EvaluationContext.Empty);
        }

        [Fact(Timeout = 5000)]
        public async Task ItDoesNotWaitAgainWithAStartWaitTime()
        {
            var provider = new Provider(MakeNotReadyClient().Object, false);

            var exception =
                await Record.ExceptionAsync(async () => await provider.InitializeAsync(EvaluationContext.Empty));
            Assert.NotNull(exception);
            Assert.Equal("the LaunchDarkly client did not become ready within the start wait time",
                exception.Message);
        }

        [Fact(Timeout = 5000)]
        public async Task ItWaitsIndefinitelyWithAnInfiniteStartWaitTime()
        {
            var mockDataSourceStatus = new Mock<IDataSourceStatusProvider>();
            var provider = new Provider(MakeNotReadyClient(mockDataSourceStatus).Object, true);
            var initialization = provider.InitializeAsync(EvaluationContext.Empty);

            Assert.False(initialization.IsCompleted);

            mockDataSourceStatus.Raise(e => e.StatusChanged += null,
                mockDataSourceStatus.Object,
                new DataSourceStatus {State = DataSourceState.Valid});

            await initialization;

            mockDataSourceStatus.Raise(e => e.StatusChanged += null,
                mockDataSourceStatus.Object, new DataSourceStatus { State = DataSourceState.Interrupted });
            var payload = await provider.GetEventChannel().Reader.ReadAsync() as ProviderEventPayload;
            Assert.Equal(ProviderEventTypes.ProviderStale, payload?.Type);
        }

        [Fact(Timeout = 5000)]
        public async Task ItDoesNotRunInitializationContinuationsOnTheStatusCallback()
        {
            var dataSourceStatus = new Mock<IDataSourceStatusProvider>();
            var provider = new Provider(MakeNotReadyClient(dataSourceStatus).Object, waitIndefinitely: true);
            var initialization = provider.InitializeAsync(EvaluationContext.Empty);
            var enteredContinuation = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (var releaseContinuation = new ManualResetEventSlim())
            {
                var continuation = initialization.ContinueWith(_ =>
                {
                    enteredContinuation.SetResult(true);
                    releaseContinuation.Wait();
                }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                var dispatch = Task.Run(() => dataSourceStatus.Raise(e => e.StatusChanged += null,
                    dataSourceStatus.Object, new DataSourceStatus { State = DataSourceState.Valid }));
                try
                {
                    await enteredContinuation.Task;
                    Assert.Same(dispatch, await Task.WhenAny(dispatch, Task.Delay(1000)));
                }
                finally
                {
                    releaseContinuation.Set();
                    await continuation;
                }
            }
        }

        [Fact(Timeout = 5000)]
        public async Task ItReportsBecomingReadyAfterInitializationFailed()
        {
            var mockDataSourceStatus = new Mock<IDataSourceStatusProvider>();
            var provider = new Provider(MakeNotReadyClient(mockDataSourceStatus).Object, false);

            await Record.ExceptionAsync(async () => await provider.InitializeAsync(EvaluationContext.Empty));

            mockDataSourceStatus.Raise(e => e.StatusChanged += null,
                mockDataSourceStatus.Object,
                new DataSourceStatus {State = DataSourceState.Valid});

            var payload = await provider.GetEventChannel().Reader.ReadAsync() as ProviderEventPayload;
            Assert.Equal(ProviderEventTypes.ProviderReady, payload?.Type);
        }

        [Fact(Timeout = 5000)]
        public async Task ItReportsAPermanentFailureAfterTheStartWaitExpires()
        {
            var dataSourceStatus = new Mock<IDataSourceStatusProvider>();
            var provider = new Provider(MakeNotReadyClient(dataSourceStatus).Object, waitIndefinitely: false);
            var lastError = new DataSourceStatus.ErrorInfo
            {
                Kind = DataSourceStatus.ErrorKind.ErrorResponse,
                StatusCode = 401
            };
            dataSourceStatus.SetupGet(s => s.Status).Returns(new DataSourceStatus
            {
                State = DataSourceState.Initializing,
                LastError = lastError
            });

            var exception = await Assert.ThrowsAsync<LaunchDarklyProviderInitException>(
                () => provider.InitializeAsync(EvaluationContext.Empty));
            Assert.Equal(lastError.ToString(), exception.Message);

            dataSourceStatus.Raise(e => e.StatusChanged += null, dataSourceStatus.Object, new DataSourceStatus
            {
                State = DataSourceState.Off,
                LastError = new DataSourceStatus.ErrorInfo
                {
                    Kind = DataSourceStatus.ErrorKind.Unknown,
                    Message = "permanent failure"
                }
            });

            var payload = await provider.GetEventChannel().Reader.ReadAsync() as ProviderEventPayload;
            Assert.Equal(ProviderEventTypes.ProviderError, payload?.Type);
            Assert.Equal("permanent failure", payload?.Message);
        }

        [Theory(Timeout = 5000)]
        [InlineData(50)]
        [InlineData(0)]
        public async Task ItAppliesAStartWaitTimeToTheClientConfiguration(int milliseconds)
        {
            var logCapture = new LogCapture();
            var start = new TaskCompletionSource<bool>();
            var provider = new Provider(MakePendingConfiguration(logCapture, start.Task), TimeSpan.FromMilliseconds(milliseconds));
            try
            {
                Assert.NotNull(provider.GetClient());
                Assert.Contains(logCapture.GetMessageStrings(), message =>
                    message.Contains($"Waiting up to {milliseconds} milliseconds"));
                await Assert.ThrowsAsync<LaunchDarklyProviderInitException>(
                    () => provider.InitializeAsync(EvaluationContext.Empty));
            }
            finally
            {
                await provider.ShutdownAsync();
            }
        }

        [Fact(Timeout = 5000)]
        public async Task ItAppliesAnInfiniteStartWaitWithoutBlockingConstruction()
        {
            var logCapture = new LogCapture();
            var start = new TaskCompletionSource<bool>();
            var config = MakePendingConfiguration(logCapture, start.Task);
            var construction = Task.Run(() => new Provider(config, Timeout.InfiniteTimeSpan));
            try
            {
                Assert.Same(construction, await Task.WhenAny(construction, Task.Delay(2000)));
                var provider = await construction;
                Assert.Contains(logCapture.GetMessageStrings(), message =>
                    message.Contains("Waiting up to 0 milliseconds"));

                var initialization = provider.InitializeAsync(EvaluationContext.Empty);
                Assert.False(initialization.IsCompleted);
                await provider.ShutdownAsync();
                await Assert.ThrowsAsync<LaunchDarklyProviderInitException>(() => initialization);
            }
            finally
            {
                start.TrySetResult(true);
            }
        }

        [Theory(Timeout = 5000)]
        [InlineData(50)]
        [InlineData(0)]
        public async Task ItKeepsWaitingForReadinessAfterTheConfiguredStartWait(int milliseconds)
        {
            var logs = new LogCapture();
            var start = new TaskCompletionSource<bool>();
            IDataSourceUpdates updates = null;
            var config = MakePendingConfiguration(logs, start.Task, TimeSpan.FromMilliseconds(milliseconds),
                context => updates = context.DataSourceUpdates);
            var provider = new Provider(config);
            try
            {
                Assert.Contains(logs.GetMessageStrings(), message =>
                    message.Contains($"Waiting up to {milliseconds} milliseconds"));
                var initialization = provider.InitializeAsync(EvaluationContext.Empty);
                Assert.False(initialization.IsCompleted);

                updates.UpdateStatus(DataSourceState.Valid, null);
                await initialization;
            }
            finally
            {
                await provider.ShutdownAsync();
            }
        }

        [Fact(Timeout = 5000)]
        public async Task ItInitializesWhenTheDataSourceBecameValidBeforeTheClientReportedInitialized()
        {
            var start = new TaskCompletionSource<bool>();
            var config = MakePendingConfiguration(new LogCapture(), start.Task, TimeSpan.Zero,
                onBuild: context => Assert.True(context.DataSourceUpdates.Init(
                    DataStoreTypes.FullDataSet<DataStoreTypes.ItemDescriptor>.Empty())));
            var provider = new Provider(config);
            try
            {
                Assert.False(provider.GetClient().Initialized);
                Assert.Equal(DataSourceState.Valid, provider.GetClient().DataSourceStatusProvider.Status.State);

                var initialization = provider.InitializeAsync(EvaluationContext.Empty);
                Assert.True(initialization.IsCompleted);
                await initialization;
                Assert.False(provider.GetEventChannel().Reader.TryRead(out _));
            }
            finally
            {
                await provider.ShutdownAsync();
            }
        }

        [Fact(Timeout = 5000)]
        public async Task ItPassesTheConfiguredInfiniteStartWaitThroughToTheClient()
        {
            var logs = new LogCapture();
            var provider = new Provider(MakePendingConfiguration(logs, Task.FromResult(true), Timeout.InfiniteTimeSpan));
            try
            {
                Assert.Contains(logs.GetMessageStrings(), message => message.Contains("Waiting up to -1 milliseconds"));
            }
            finally
            {
                await provider.ShutdownAsync();
            }
        }

        [Theory(Timeout = 5000)]
        [InlineData(-5 * TimeSpan.TicksPerSecond)]
        [InlineData(-15000L)]
        [InlineData(-1L)]
        [InlineData((long)int.MaxValue * TimeSpan.TicksPerMillisecond + 1)]
        [InlineData(long.MaxValue)]
        public void ItRejectsAnInvalidStartWaitBeforeBuildingTheDataSource(long ticks)
        {
            var factory = new Mock<IComponentConfigurer<IDataSource>>(MockBehavior.Strict);
            var startWait = TimeSpan.FromTicks(ticks);
            var config = Configuration.Builder("").DataSource(factory.Object).StartWaitTime(startWait)
                .Events(Components.NoEvents).Build();

            Assert.Throws<ArgumentOutOfRangeException>("startWait", () => new Provider(config, startWait));
        }

        private static Configuration MakePendingConfiguration(LogCapture logs, Task<bool> start,
            TimeSpan? startWait = null, Action<LdClientContext> onBuild = null, bool initialized = false)
        {
            var source = new Mock<IDataSource>();
            source.Setup(s => s.Start()).Returns(start);
            source.SetupGet(s => s.Initialized).Returns(initialized);
            var factory = new Mock<IComponentConfigurer<IDataSource>>();
            factory.Setup(f => f.Build(It.IsAny<LdClientContext>()))
                .Callback<LdClientContext>(context => onBuild?.Invoke(context))
                .Returns(source.Object);
            return Configuration.Builder("")
                .DataSource(factory.Object)
                .Events(Components.NoEvents)
                .StartWaitTime(startWait ?? TimeSpan.FromSeconds(10))
                .Logging(Components.Logging().Adapter(logs))
                .Build();
        }

        private static Mock<ILdClient> MakeNotReadyClient(Mock<IDataSourceStatusProvider> mockDataSourceStatus = null)
        {
            var mockClient = new Mock<ILdClient>();
            mockClient.Setup(l => l.GetLogger())
                .Returns(Components.NoLogging.Build(null).LogAdapter.Logger(null));

            mockDataSourceStatus = mockDataSourceStatus ?? new Mock<IDataSourceStatusProvider>();
            mockDataSourceStatus.Setup(l => l.Status).Returns(new DataSourceStatus
            {
                State = DataSourceState.Initializing
            });
            mockClient.Setup(l => l.DataSourceStatusProvider).Returns(mockDataSourceStatus.Object);
            mockClient.Setup(l => l.FlagTracker).Returns(new Mock<IFlagTracker>().Object);

            return mockClient;
        }

        [Fact(Timeout = 5000)]
        public async Task ItStopsWaitingForInitializationWhenTheTokenIsCanceled()
        {
            var mockClient = new Mock<ILdClient>();
            mockClient.Setup(l => l.GetLogger())
                .Returns(Components.NoLogging.Build(null).LogAdapter.Logger(null));

            var mockDataSourceStatus = new Mock<IDataSourceStatusProvider>();
            mockDataSourceStatus.Setup(l => l.Status).Returns(new DataSourceStatus
            {
                State = DataSourceState.Initializing
            });
            mockClient.Setup(l => l.DataSourceStatusProvider).Returns(mockDataSourceStatus.Object);

            var mockFlagTracker = new Mock<IFlagTracker>();
            mockClient.Setup(l => l.FlagTracker).Returns(mockFlagTracker.Object);

            var provider = new Provider(mockClient.Object, waitIndefinitely: true);

            using (var cancellation = new System.Threading.CancellationTokenSource(100))
            {
                await Assert.ThrowsAnyAsync<OperationCanceledException>(
                    () => provider.InitializeAsync(EvaluationContext.Empty, cancellation.Token));
            }
        }

        [Fact(Timeout = 5000)]
        public async Task ItStopsWaitingForAnInProgressInitializationWhenTheTokenIsCanceled()
        {
            var mockClient = new Mock<ILdClient>();
            mockClient.Setup(l => l.GetLogger())
                .Returns(Components.NoLogging.Build(null).LogAdapter.Logger(null));

            var mockDataSourceStatus = new Mock<IDataSourceStatusProvider>();
            mockDataSourceStatus.Setup(l => l.Status).Returns(new DataSourceStatus
            {
                State = DataSourceState.Initializing
            });
            mockClient.Setup(l => l.DataSourceStatusProvider).Returns(mockDataSourceStatus.Object);

            var mockFlagTracker = new Mock<IFlagTracker>();
            mockClient.Setup(l => l.FlagTracker).Returns(mockFlagTracker.Object);

            var provider = new Provider(mockClient.Object, waitIndefinitely: true);

            var firstInitialization = provider.InitializeAsync(EvaluationContext.Empty);

            using (var cancellation = new System.Threading.CancellationTokenSource(100))
            {
                await Assert.ThrowsAnyAsync<OperationCanceledException>(
                    () => provider.InitializeAsync(EvaluationContext.Empty, cancellation.Token));
            }

            Assert.False(firstInitialization.IsCompleted);
        }

        [Fact(Timeout = 5000)]
        public async Task ItEmitsAReadyEventAfterACanceledInitializationWait()
        {
            var mockClient = new Mock<ILdClient>();
            mockClient.Setup(l => l.GetLogger())
                .Returns(Components.NoLogging.Build(null).LogAdapter.Logger(null));

            var mockDataSourceStatus = new Mock<IDataSourceStatusProvider>();
            mockDataSourceStatus.Setup(l => l.Status).Returns(new DataSourceStatus
            {
                State = DataSourceState.Initializing
            });
            mockClient.Setup(l => l.DataSourceStatusProvider).Returns(mockDataSourceStatus.Object);

            var mockFlagTracker = new Mock<IFlagTracker>();
            mockClient.Setup(l => l.FlagTracker).Returns(mockFlagTracker.Object);

            var provider = new Provider(mockClient.Object, waitIndefinitely: true);

            using (var cancellation = new System.Threading.CancellationTokenSource(100))
            {
                await Assert.ThrowsAnyAsync<OperationCanceledException>(
                    () => provider.InitializeAsync(EvaluationContext.Empty, cancellation.Token));
            }

            mockDataSourceStatus.Raise(e => e.StatusChanged += null,
                mockDataSourceStatus.Object,
                new DataSourceStatus {State = DataSourceState.Valid});

            var readyEvent = await provider.GetEventChannel().Reader.ReadAsync() as ProviderEventPayload;
            Assert.Equal(ProviderEventTypes.ProviderReady, readyEvent?.Type);
        }

        [Fact(Timeout = 5000)]
        public async Task ItCanBeShutdown()
        {
            var provider = new Provider(Configuration.Builder("").Offline(true).Build());

            await provider.InitializeAsync(EvaluationContext.Builder().Set("key", "test").Build());

            await provider.ShutdownAsync();
        }

        [Fact(Timeout = 5000)]
        public async Task ItDoesNotPublishPendingEventsAfterShutdown()
        {
            var dataSourceStatus = new Mock<IDataSourceStatusProvider>();
            var client = MakeNotReadyClient(dataSourceStatus);
            var provider = new Provider(client.Object, waitIndefinitely: true);
            var initialization = provider.InitializeAsync(EvaluationContext.Empty);
            dataSourceStatus.Raise(s => s.StatusChanged += null, dataSourceStatus.Object,
                new DataSourceStatus { State = DataSourceState.Valid });
            await initialization;

            dataSourceStatus.Raise(s => s.StatusChanged += null, dataSourceStatus.Object,
                new DataSourceStatus { State = DataSourceState.Interrupted });
            var flagTracker = Mock.Get(client.Object.FlagTracker);
            flagTracker.Raise(f => f.FlagChanged += null, flagTracker.Object, new FlagChangeEvent("flag"));

            await provider.ShutdownAsync();

            var reader = provider.GetEventChannel().Reader;
            var buffered = await reader.ReadAsync() as ProviderEventPayload;
            Assert.Equal(ProviderEventTypes.ProviderStale, buffered?.Type);
            Assert.False(reader.TryRead(out _));
        }

        [Fact(Timeout = 5000)]
        public async Task ItFailsInitializationIfTheDataSourceIsAlreadyOff()
        {
            var dataSourceStatus = new Mock<IDataSourceStatusProvider>();
            var client = MakeNotReadyClient(dataSourceStatus);
            client.SetupGet(c => c.Initialized).Returns(true);
            dataSourceStatus.SetupGet(s => s.Status).Returns(new DataSourceStatus
            {
                State = DataSourceState.Off,
                LastError = new DataSourceStatus.ErrorInfo
                {
                    Kind = DataSourceStatus.ErrorKind.Unknown,
                    Message = "already off"
                }
            });
            var provider = new Provider(client.Object, waitIndefinitely: false);

            var exception = await Assert.ThrowsAsync<LaunchDarklyProviderInitException>(
                () => provider.InitializeAsync(EvaluationContext.Empty));
            Assert.Equal("already off", exception.Message);
            Assert.False(provider.GetEventChannel().Reader.TryRead(out _));
        }

        [Fact(Timeout = 5000)]
        public async Task ItSucceedsAndReportsAnErrorForAnAlreadyInitializedLegacyClientThatIsOff()
        {
            var error = new DataSourceStatus.ErrorInfo
            {
                Kind = DataSourceStatus.ErrorKind.Unknown,
                Message = "already off"
            };
            var config = MakePendingConfiguration(new LogCapture(), Task.FromResult(true),
                onBuild: context => context.DataSourceUpdates.UpdateStatus(DataSourceState.Off, error),
                initialized: true);
            var provider = new Provider(config);
            try
            {
                await provider.InitializeAsync(EvaluationContext.Empty);

                var payload = await provider.GetEventChannel().Reader.ReadAsync() as ProviderEventPayload;
                Assert.Equal(ProviderEventTypes.ProviderError, payload?.Type);
                Assert.Equal(error.Message, payload?.Message);
            }
            finally
            {
                await provider.ShutdownAsync();
            }
        }

        [Fact(Timeout = 5000)]
        public async Task ItHandlesFailedInitialization()
        {
            var mockClient = new Mock<ILdClient>();
            mockClient.Setup(l => l.GetLogger())
                .Returns(Components.NoLogging.Build(null).LogAdapter.Logger(null));

            var mockDataSourceStatus = new Mock<IDataSourceStatusProvider>();
            mockDataSourceStatus.Setup(l => l.Status).Returns(new DataSourceStatus
            {
                State = DataSourceState.Initializing
            });
            mockClient.Setup(l => l.DataSourceStatusProvider).Returns(mockDataSourceStatus.Object);

            var mockFlagTracker = new Mock<IFlagTracker>();
            mockClient.Setup(l => l.FlagTracker).Returns(mockFlagTracker.Object);

            var provider = new Provider(mockClient.Object, waitIndefinitely: true);

            // Setup a timer to indicate that the client has initialized after some amount of time.
            var completionTimer = new Timer(100);
            completionTimer.AutoReset = false;
            completionTimer.Elapsed += (sender, args) =>
            {
                mockDataSourceStatus.Raise(e => e.StatusChanged += null,
                    mockDataSourceStatus.Object,
                    new DataSourceStatus {State = DataSourceState.Off});
            };
            completionTimer.Start();

            var exception =
                await Record.ExceptionAsync(async () => await provider.InitializeAsync(EvaluationContext.Empty));
            Assert.NotNull(exception);
            Assert.Equal("the provider has encountered a permanent error or been shutdown", exception.Message);
        }

        [Fact(Timeout = 5000)]
        public void ItCanBeConstructedWithLoggingConfiguration()
        {
            var logCapture = new LogCapture();
            var provider = new Provider(Configuration.Builder("").Offline(true)
                .Logging(Components.Logging().Adapter(logCapture)).Build());

            // This context is malformed and will cause a log.
            var evaluationContext = EvaluationContext.Builder()
                .Set("targetingKey", "the-key")
                .Set("key", "the-key")
                .Build();

            provider.ResolveBooleanValueAsync("the-flag", false, evaluationContext);
            Assert.True(logCapture.HasMessageWithText(LogLevel.Warn,
                "The EvaluationContext contained both a 'targetingKey' and a 'key' attribute. The 'key'" +
                " attribute will be discarded."));

            var exception = Record.Exception(() => logCapture.GetMessages()
                .Find(message => message.LoggerName == "LaunchDarkly.Sdk.OpenFeature.ServerProvider"));
            Assert.Null(exception);
        }

        [Fact(Timeout = 5000)]
        public void ItCanDoABooleanEvaluation()
        {
            var evaluationContext = EvaluationContext.Builder()
                .Set("targetingKey", "the-key")
                .Build();
            var mock = new Mock<ILdClient>();
            mock.Setup(l => l.GetLogger())
                .Returns(Components.NoLogging.Build(null).LogAdapter.Logger(null));
            mock.Setup(l => l.BoolVariationDetail("flag-key",
                    _converter.ToLdContext(evaluationContext), false))
                .Returns(new EvaluationDetail<bool>(true, 10, EvaluationReason.FallthroughReason));
            var provider = new Provider(mock.Object, waitIndefinitely: false);

            var res = provider.ResolveBooleanValueAsync("flag-key", false, evaluationContext).Result;
            Assert.True(res.Value);
        }

        [Fact(Timeout = 5000)]
        public void ItCanDoAStringEvaluation()
        {
            var evaluationContext = EvaluationContext.Builder()
                .Set("targetingKey", "the-key")
                .Build();
            var mock = new Mock<ILdClient>();
            mock.Setup(l => l.GetLogger())
                .Returns(Components.NoLogging.Build(null).LogAdapter.Logger(null));
            mock.Setup(l => l.StringVariationDetail("flag-key",
                    _converter.ToLdContext(evaluationContext), "default"))
                .Returns(new EvaluationDetail<string>("notDefault", 10, EvaluationReason.FallthroughReason));
            var provider = new Provider(mock.Object, waitIndefinitely: false);

            var res = provider.ResolveStringValueAsync("flag-key", "default", evaluationContext).Result;
            Assert.Equal("notDefault", res.Value);
        }

        [Fact(Timeout = 5000)]
        public void ItCanDoAnIntegerEvaluation()
        {
            var evaluationContext = EvaluationContext.Builder()
                .Set("targetingKey", "the-key")
                .Build();
            var mock = new Mock<ILdClient>();
            mock.Setup(l => l.GetLogger())
                .Returns(Components.NoLogging.Build(null).LogAdapter.Logger(null));
            mock.Setup(l => l.IntVariationDetail("flag-key",
                    _converter.ToLdContext(evaluationContext), 0))
                .Returns(new EvaluationDetail<int>(1, 10, EvaluationReason.FallthroughReason));
            var provider = new Provider(mock.Object, waitIndefinitely: false);

            var res = provider.ResolveIntegerValueAsync("flag-key", 0, evaluationContext).Result;
            Assert.Equal(1, res.Value);
        }

        [Fact(Timeout = 5000)]
        public void ItCanDoADoubleEvaluation()
        {
            var evaluationContext = EvaluationContext.Builder()
                .Set("targetingKey", "the-key")
                .Build();
            var mock = new Mock<ILdClient>();
            mock.Setup(l => l.GetLogger())
                .Returns(Components.NoLogging.Build(null).LogAdapter.Logger(null));
            mock.Setup(l => l.DoubleVariationDetail("flag-key",
                    _converter.ToLdContext(evaluationContext), 0))
                .Returns(new EvaluationDetail<double>(1.7, 10, EvaluationReason.FallthroughReason));
            var provider = new Provider(mock.Object, waitIndefinitely: false);

            var res = provider.ResolveDoubleValueAsync("flag-key", 0, evaluationContext).Result;
            Assert.Equal(1.7, res.Value);
        }

        [Fact(Timeout = 5000)]
        public void ItCanDoAValueEvaluation()
        {
            var evaluationContext = EvaluationContext.Builder()
                .Set("targetingKey", "the-key")
                .Build();
            var mock = new Mock<ILdClient>();
            mock.Setup(l => l.GetLogger())
                .Returns(Components.NoLogging.Build(null).LogAdapter.Logger(null));
            mock.Setup(l => l.JsonVariationDetail("flag-key",
                    It.IsAny<Context>(), It.IsAny<LdValue>()))
                .Returns(new EvaluationDetail<LdValue>(LdValue.Of("true"), 10, EvaluationReason.FallthroughReason));
            var provider = new Provider(mock.Object, waitIndefinitely: false);

            var res = provider.ResolveStructureValueAsync("flag-key", new Value("false"), evaluationContext).Result;
            Assert.Equal("true", res.Value.AsString);
        }

        [Fact(Timeout = 5000)]
        public async Task ItEmitsConfigurationChangedEvents()
        {
            var testData = TestData.DataSource();
            var config = Configuration.Builder("")
                .DataSource(testData)
                .Events(Components.NoEvents)
                .Build();

            var provider = new Provider(config);
            await provider.InitializeAsync(EvaluationContext.Empty);

            testData.Update(testData.Flag("test-flag-a").BooleanFlag().On(true));
            testData.Update(testData.Flag("test-flag-b").BooleanFlag().On(true));

            // The ordering of the subsequent events is not going to be deterministic.
            var eventA = await provider.GetEventChannel().Reader.ReadAsync();
            var eventPayloadA = eventA as ProviderEventPayload;
            _outHelper.WriteLine($"Payload A change {eventPayloadA?.FlagsChanged[0]}");
            Assert.True("test-flag-a" == eventPayloadA?.FlagsChanged[0] || "test-flag-b" == eventPayloadA?.FlagsChanged[0]);

            Assert.Single(eventPayloadA?.FlagsChanged ?? new List<string>());

            var eventB = await provider.GetEventChannel().Reader.ReadAsync();
            var eventPayloadB = eventB as ProviderEventPayload;
            _outHelper.WriteLine($"Payload B change {eventPayloadB?.FlagsChanged[0]}");
            Assert.True("test-flag-a" == eventPayloadB?.FlagsChanged[0] || "test-flag-b" == eventPayloadB?.FlagsChanged[0]);
            Assert.Single(eventPayloadB?.FlagsChanged ?? new List<string>());
            Assert.NotEqual(eventPayloadA?.FlagsChanged[0], eventPayloadB?.FlagsChanged[0]);
        }

        private static async Task<ProviderEventPayload> EmitStatusAndReadEvent(DataSourceStatus status)
        {
            var mockClient = new Mock<ILdClient>();
            mockClient.Setup(l => l.GetLogger())
                .Returns(Components.NoLogging.Build(null).LogAdapter.Logger(null));
            mockClient.Setup(l => l.Initialized).Returns(true);

            var mockDataSourceStatus = new Mock<IDataSourceStatusProvider>();
            mockDataSourceStatus.Setup(l => l.Status).Returns(new DataSourceStatus
            {
                State = DataSourceState.Valid
            });
            mockClient.Setup(l => l.DataSourceStatusProvider).Returns(mockDataSourceStatus.Object);

            var mockFlagTracker = new Mock<IFlagTracker>();
            mockClient.Setup(l => l.FlagTracker).Returns(mockFlagTracker.Object);

            var provider = new Provider(mockClient.Object, waitIndefinitely: false);
            await provider.InitializeAsync(EvaluationContext.Empty);

            mockDataSourceStatus.Raise(e => e.StatusChanged += null, mockDataSourceStatus.Object, status);

            return await provider.GetEventChannel().Reader.ReadAsync() as ProviderEventPayload;
        }

        [Fact(Timeout = 5000)]
        public async Task ItIncludesTheLastErrorMessageInErrorEvents()
        {
            var errorEvent = await EmitStatusAndReadEvent(new DataSourceStatus
            {
                State = DataSourceState.Off,
                LastError = new DataSourceStatus.ErrorInfo
                {
                    Kind = DataSourceStatus.ErrorKind.Unknown,
                    Message = "the key was invalid"
                }
            });
            Assert.Equal(ProviderEventTypes.ProviderError, errorEvent?.Type);
            Assert.Equal("the key was invalid", errorEvent?.Message);
        }

        [Fact(Timeout = 5000)]
        public async Task ItDescribesHttpErrorsWithoutAMessageInErrorEvents()
        {
            var lastError = new DataSourceStatus.ErrorInfo
            {
                Kind = DataSourceStatus.ErrorKind.ErrorResponse,
                StatusCode = 401
            };
            var errorEvent = await EmitStatusAndReadEvent(new DataSourceStatus
            {
                State = DataSourceState.Off,
                LastError = lastError
            });
            Assert.Equal(ProviderEventTypes.ProviderError, errorEvent?.Type);
            Assert.Equal(lastError.ToString(), errorEvent?.Message);
            Assert.Contains("401", errorEvent?.Message);
        }

        [Fact(Timeout = 5000)]
        public async Task ItUsesADefaultMessageInErrorEventsWithoutALastError()
        {
            var errorEvent = await EmitStatusAndReadEvent(new DataSourceStatus { State = DataSourceState.Off });
            Assert.Equal(ProviderEventTypes.ProviderError, errorEvent?.Type);
            Assert.Equal("the provider has encountered a permanent error or been shutdown", errorEvent?.Message);
        }

        [Fact(Timeout = 5000)]
        public async Task ItDescribesHttpErrorsWithoutAMessageInStaleEvents()
        {
            var lastError = new DataSourceStatus.ErrorInfo
            {
                Kind = DataSourceStatus.ErrorKind.ErrorResponse,
                StatusCode = 503
            };
            var staleEvent = await EmitStatusAndReadEvent(new DataSourceStatus
            {
                State = DataSourceState.Interrupted,
                LastError = lastError
            });
            Assert.Equal(ProviderEventTypes.ProviderStale, staleEvent?.Type);
            Assert.Equal(lastError.ToString(), staleEvent?.Message);
        }

        [Fact(Timeout = 5000)]
        public async Task ItIncludesAnErrorTypeInErrorEvents()
        {
            var mockClient = new Mock<ILdClient>();
            mockClient.Setup(l => l.GetLogger())
                .Returns(Components.NoLogging.Build(null).LogAdapter.Logger(null));
            mockClient.Setup(l => l.Initialized).Returns(true);

            var mockDataSourceStatus = new Mock<IDataSourceStatusProvider>();
            mockDataSourceStatus.Setup(l => l.Status).Returns(new DataSourceStatus
            {
                State = DataSourceState.Valid
            });
            mockClient.Setup(l => l.DataSourceStatusProvider).Returns(mockDataSourceStatus.Object);

            var mockFlagTracker = new Mock<IFlagTracker>();
            mockClient.Setup(l => l.FlagTracker).Returns(mockFlagTracker.Object);

            var provider = new Provider(mockClient.Object, waitIndefinitely: false);
            await provider.InitializeAsync(EvaluationContext.Empty);

            mockDataSourceStatus.Raise(e => e.StatusChanged += null,
                mockDataSourceStatus.Object,
                new DataSourceStatus { State = DataSourceState.Off });

            var errorEvent = await provider.GetEventChannel().Reader.ReadAsync() as ProviderEventPayload;
            Assert.Equal(ProviderEventTypes.ProviderError, errorEvent?.Type);
            Assert.Equal(ErrorType.General, errorEvent?.ErrorType);
        }

        [Fact(Timeout = 5000)]
        public void ItTracksCustomEvents()
        {
            var evaluationContext = EvaluationContext.Builder()
                .Set("targetingKey", "the-key")
                .Build();
            var mock = new Mock<ILdClient>();
            mock.Setup(l => l.GetLogger())
                .Returns(Components.NoLogging.Build(null).LogAdapter.Logger(null));
            mock.Setup(l => l.Track("event-key-123abc", _converter.ToLdContext(evaluationContext))).Verifiable();
            var provider = new Provider(mock.Object, waitIndefinitely: false);

            provider.Track("event-key-123abc", evaluationContext);

            mock.Verify();
        }

        [Fact(Timeout = 5000)]
        public void ItTracksCustomEventsWithValue()
        {
            var evaluationContext = EvaluationContext.Builder()
                .Set("targetingKey", "the-key")
                .Build();
            var mock = new Mock<ILdClient>();
            mock.Setup(l => l.GetLogger())
                .Returns(Components.NoLogging.Build(null).LogAdapter.Logger(null));
            mock.Setup(l => l.Track("event-key-123abc", _converter.ToLdContext(evaluationContext), LdValue.Null, 99.77)).Verifiable();
            var provider = new Provider(mock.Object, waitIndefinitely: false);

            provider.Track("event-key-123abc", evaluationContext, TrackingEventDetails.Builder().SetValue(99.77).Build());

            mock.Verify();
        }

        [Fact(Timeout = 5000)]
        public void ItTracksCustomEventsWithDetails()
        {
            var evaluationContext = EvaluationContext.Builder()
                .Set("targetingKey", "the-key")
                .Build();
            var mock = new Mock<ILdClient>();
            mock.Setup(l => l.GetLogger())
                .Returns(Components.NoLogging.Build(null).LogAdapter.Logger(null));
            mock.Setup(l => l.Track("event-key-123abc", _converter.ToLdContext(evaluationContext), LdValue.BuildObject().Set("color", "red").Build())).Verifiable();
            var provider = new Provider(mock.Object, waitIndefinitely: false);

            provider.Track("event-key-123abc", evaluationContext, TrackingEventDetails.Builder().Set("color", "red").Build());

            mock.Verify();
        }

        [Fact(Timeout = 5000)]
        public void ItTracksCustomEventsWithDetailsAndValue()
        {
            var evaluationContext = EvaluationContext.Builder()
                .Set("targetingKey", "the-key")
                .Build();
            var mock = new Mock<ILdClient>();
            mock.Setup(l => l.GetLogger())
                .Returns(Components.NoLogging.Build(null).LogAdapter.Logger(null));
            mock.Setup(l => l.Track("event-key-123abc", _converter.ToLdContext(evaluationContext), LdValue.BuildObject().Set("currency", "USD").Build(), 99.77)).Verifiable();
            var provider = new Provider(mock.Object, waitIndefinitely: false);

            provider.Track("event-key-123abc", evaluationContext, TrackingEventDetails.Builder().SetValue(99.77).Set("currency", "USD").Build());

            mock.Verify();
        }
    }
}
