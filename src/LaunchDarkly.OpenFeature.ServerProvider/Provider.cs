using System;
using System.Threading;
using System.Threading.Tasks;
using LaunchDarkly.Logging;
using LaunchDarkly.Sdk;
using LaunchDarkly.Sdk.Server;
using LaunchDarkly.Sdk.Server.Interfaces;
using OpenFeature;
using OpenFeature.Constant;
using OpenFeature.Model;

namespace LaunchDarkly.OpenFeature.ServerProvider
{
    /// <summary>
    /// An OpenFeature <see cref="FeatureProvider"/> which enables the use of the LaunchDarkly Server-Side SDK for .NET
    /// with OpenFeature.
    /// </summary>
    /// <example>
    ///     var provider = new Provider(Configuration.Builder("my-sdk-key").Build());
    ///
    ///     OpenFeature.Api.Instance.SetProvider(provider);
    ///
    ///     var client = OpenFeature.Api.Instance.GetClient();
    /// </example>
    public sealed partial class Provider : FeatureProvider
    {
        private const string NameSpace = "OpenFeature.ServerProvider";
        private readonly Metadata _metadata = new Metadata($"LaunchDarkly.{NameSpace}");
        private readonly ILdClient _client;
        private readonly EvalContextConverter _contextConverter;
        private readonly StatusProvider _statusProvider;

        // Guards recording a status together with the matching initialization outcome, so a concurrent data source
        // status change cannot be interleaved between the two.
        private readonly object _completionLock = new object();
        private readonly CancellationTokenSource _shutdown = new CancellationTokenSource();
        private bool _initializeCalled;
        private readonly bool _waitIndefinitely;
        private readonly bool _useLegacyInitialization;

        // There is no support for void task completion, so we use bool as a dummy result type.
        private readonly TaskCompletionSource<bool> _initCompletion =
            new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Logger _logger;

        private const string ProviderShutdownMessage =
            "the provider has encountered a permanent error or been shutdown";

        private const string ProviderNotReadyMessage =
            "the LaunchDarkly client did not become ready within the start wait time";

        internal Provider(ILdClient client, bool waitIndefinitely, bool useLegacyInitialization = false)
        {
            _client = client;
            _waitIndefinitely = waitIndefinitely;
            _useLegacyInitialization = useLegacyInitialization;
            _logger = _client.GetLogger().SubLogger(NameSpace);
            _statusProvider = new StatusProvider(EventChannel, _metadata.Name, _logger,
                () => _initCompletion.Task.IsCompleted, _shutdown.Token);
            _contextConverter = new EvalContextConverter(_logger);
            // A canceled caller can stop awaiting initialization before it faults.
            _ = _initCompletion.Task.ContinueWith(task => { _ = task.Exception; }, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }

        /// <summary>
        ///  Construct a new instance of the provider with the given configuration.
        /// </summary>
        /// <remarks>
        /// The configured start wait applies only to LaunchDarkly client construction. If the client is still
        /// starting, <see cref="InitializeAsync"/> continues waiting for readiness or permanent failure.
        /// </remarks>
        /// <param name="config">A client configuration object.</param>
        /// <exception cref="ArgumentNullException"><paramref name="config"/> is null.</exception>
        public Provider(Configuration config)
            : this(new LdClient(WrapConfig(config)), waitIndefinitely: true, useLegacyInitialization: true)
        {
        }

        /// <summary>
        ///  Construct a new instance of the provider with the given configuration and start wait time.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The start wait time replaces the one configured with <c>StartWaitTime</c> and bounds the whole of
        /// initialization: the LaunchDarkly client waits for up to that long while it is constructed, and
        /// <see cref="InitializeAsync"/> then reports whether it became ready.
        /// </para>
        /// <para>
        /// <see cref="TimeSpan.Zero"/> waits nowhere, so initialization fails unless the client is already ready and
        /// the application learns when it becomes usable from provider events.
        /// <see cref="Timeout.InfiniteTimeSpan"/> waits indefinitely: nothing is waited for during construction, and
        /// initialization waits until the data source becomes valid, fails permanently, or the provider is shut down.
        /// A caller can cancel its wait by passing a cancellation token to <see cref="InitializeAsync"/>.
        /// </para>
        /// </remarks>
        /// <param name="config">A client configuration object</param>
        /// <param name="startWait">How long to wait for the client to become ready, from zero to
        /// <see cref="int.MaxValue"/> milliseconds, or <see cref="Timeout.InfiniteTimeSpan"/> to wait indefinitely.</param>
        /// <exception cref="ArgumentNullException"><paramref name="config"/> is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="startWait"/> is outside the allowed range.</exception>
        public Provider(Configuration config, TimeSpan startWait)
            : this(new LdClient(WrapConfig(config, startWait)), waitIndefinitely: startWait == Timeout.InfiniteTimeSpan)
        {
        }

        /// <summary>
        ///  Construct a new instance of the provider with the given SDK key.
        /// </summary>
        /// <param name="sdkKey">The SDK key</param>
        public Provider(string sdkKey) : this(Configuration.Builder(sdkKey).Build())
        {
        }

        /// <summary>
        /// <para>
        /// Get the underlying client instance.
        /// </para>
        /// <para>
        /// If the initialization/shutdown features of OpenFeature are being used, then the returned client instance
        /// may be shutdown if the provider has been removed from the OpenFeature API instance.
        /// </para>
        /// <para>
        /// This client instance can be used to take advantage of features which are not part of OpenFeature.
        /// For instance using migration flags.
        /// </para>
        /// </summary>
        /// <returns>The LaunchDarkly client instance</returns>
        public ILdClient GetClient()
        {
            return _client;
        }

        private static Configuration WrapConfig(Configuration config, TimeSpan? startWait = null)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            var builder = Configuration.Builder(config)
                .WrapperInfo(Components.WrapperInfo().Name("open-feature-dotnet-server")
                    .Version(typeof(Provider).Assembly.GetName().Version.ToString()));
            if (startWait.HasValue)
            {
                if (startWait == Timeout.InfiniteTimeSpan)
                {
                    startWait = TimeSpan.Zero;
                }
                else if (startWait < TimeSpan.Zero || startWait > TimeSpan.FromMilliseconds(int.MaxValue))
                {
                    throw new ArgumentOutOfRangeException(nameof(startWait), startWait,
                        "Start wait must be between zero and int.MaxValue milliseconds, or Timeout.InfiniteTimeSpan.");
                }

                builder.StartWaitTime(startWait.Value);
            }

            return builder.Build();
        }

        #region FeatureProvider Implementation

        /// <inheritdoc />
        public override Metadata GetMetadata() => _metadata;

        /// <inheritdoc />
        public override Task<ResolutionDetails<bool>> ResolveBooleanValueAsync(string flagKey, bool defaultValue,
            EvaluationContext context = null, CancellationToken cancellationToken = default) => Task.FromResult(_client
            .BoolVariationDetail(flagKey, _contextConverter.ToLdContext(context), defaultValue)
            .ToResolutionDetails(flagKey));

        /// <inheritdoc />
        public override Task<ResolutionDetails<string>> ResolveStringValueAsync(string flagKey, string defaultValue,
            EvaluationContext context = null, CancellationToken cancellationToken = default) => Task.FromResult(_client
            .StringVariationDetail(flagKey, _contextConverter.ToLdContext(context), defaultValue)
            .ToResolutionDetails(flagKey));

        /// <inheritdoc />
        public override Task<ResolutionDetails<int>> ResolveIntegerValueAsync(string flagKey, int defaultValue,
            EvaluationContext context = null, CancellationToken cancellationToken = default) => Task.FromResult(_client
            .IntVariationDetail(flagKey, _contextConverter.ToLdContext(context), defaultValue)
            .ToResolutionDetails(flagKey));

        /// <inheritdoc />
        public override Task<ResolutionDetails<double>> ResolveDoubleValueAsync(string flagKey, double defaultValue,
            EvaluationContext context = null, CancellationToken cancellationToken = default) => Task.FromResult(_client
            .DoubleVariationDetail(flagKey, _contextConverter.ToLdContext(context), defaultValue)
            .ToResolutionDetails(flagKey));

        /// <inheritdoc />
        public override Task<ResolutionDetails<Value>> ResolveStructureValueAsync(string flagKey, Value defaultValue,
            EvaluationContext context = null, CancellationToken cancellationToken = default) => Task.FromResult(_client
            .JsonVariationDetail(flagKey, _contextConverter.ToLdContext(context), LdValue.Null)
            .ToValueDetail(defaultValue).ToResolutionDetails(flagKey));

        /// <inheritdoc />
        public override Task InitializeAsync(EvaluationContext context, CancellationToken cancellationToken = default)
        {
            lock (_completionLock)
            {
                if (_shutdown.IsCancellationRequested)
                {
                    return Task.FromException(new LaunchDarklyProviderInitException(ProviderShutdownMessage));
                }

                if (!_initializeCalled)
                {
                    _initializeCalled = true;
                    _client.FlagTracker.FlagChanged += FlagChangeHandler;
                    _client.DataSourceStatusProvider.StatusChanged += StatusChangeHandler;

                    // Subscribe before reading the status so that we do not miss a transition.
                    if (_useLegacyInitialization && _client.Initialized)
                    {
                        CompleteInitialization();
                    }

                    var dataSourceStatus = _client.DataSourceStatusProvider.Status;
                    if (dataSourceStatus.State == DataSourceState.Off)
                    {
                        HandleStatusChange(dataSourceStatus);
                    }
                    else if (!_useLegacyInitialization &&
                        (_client.Initialized || dataSourceStatus.State == DataSourceState.Valid))
                    {
                        CompleteInitialization();
                    }
                    else if (!_waitIndefinitely)
                    {
                        var message = DescribeLastError(dataSourceStatus, ProviderNotReadyMessage);
                        _initCompletion.TrySetException(new LaunchDarklyProviderInitException(message));
                    }
                }
            }

            return WaitForInitializationAsync(cancellationToken);
        }

        private void CompleteInitialization()
        {
            _statusProvider.SetStatus(ProviderStatus.Ready);
            _initCompletion.TrySetResult(true);
        }

        private async Task WaitForInitializationAsync(CancellationToken cancellationToken)
        {
            if (!cancellationToken.CanBeCanceled)
            {
                await _initCompletion.Task.ConfigureAwait(false);
                return;
            }

            var cancellation = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (cancellationToken.Register(() => cancellation.TrySetCanceled(cancellationToken)))
            {
                var completed = await Task.WhenAny(_initCompletion.Task, cancellation.Task).ConfigureAwait(false);
                if (completed != _initCompletion.Task)
                {
                    lock (_completionLock)
                    {
                        if (!_shutdown.IsCancellationRequested)
                        {
                            _statusProvider.StartupWaitCanceled();
                        }
                    }
                }

                await completed.ConfigureAwait(false);
            }
        }

        /// <inheritdoc />
        public override Task ShutdownAsync(CancellationToken cancellationToken = default)
        {
            lock (_completionLock)
            {
                if (_shutdown.IsCancellationRequested)
                {
                    return Task.CompletedTask;
                }

                _shutdown.Cancel();
                if (_initializeCalled)
                {
                    _client.DataSourceStatusProvider.StatusChanged -= StatusChangeHandler;
                    _client.FlagTracker.FlagChanged -= FlagChangeHandler;
                    _initCompletion.TrySetException(new LaunchDarklyProviderInitException(ProviderShutdownMessage));
                }
                _statusProvider.SetStatus(ProviderStatus.NotReady);
            }

            (_client as IDisposable)?.Dispose();
            return Task.CompletedTask;
        }

        #endregion

        private void FlagChangeHandler(object sender, FlagChangeEvent changeEvent)
        {
            lock (_completionLock)
            {
                if (!_shutdown.IsCancellationRequested)
                {
                    _statusProvider.EmitConfigurationChanged(changeEvent.Key);
                }
            }
        }

        private void StatusChangeHandler(object sender, DataSourceStatus status)
        {
            lock (_completionLock)
            {
                if (!_shutdown.IsCancellationRequested)
                {
                    HandleStatusChange(status);
                }
            }
        }

        private void HandleStatusChange(DataSourceStatus status)
        {
            switch (status.State)
            {
                case DataSourceState.Initializing:
                    break;
                case DataSourceState.Valid:
                    CompleteInitialization();
                    break;
                case DataSourceState.Interrupted:
                    // The "ProviderStatus.Error" state says it is unable to evaluate flags. We can always evaluate
                    // flags.
                    _statusProvider.SetStatus(ProviderStatus.Stale,
                        DescribeLastError(status, "encountered an unknown error"));
                    break;
                case DataSourceState.Off:
                default:
                    // The status is an error, and not fatal, because the LaunchDarkly client can continue to
                    // evaluate flags using the data it already has.
                    var message = DescribeLastError(status, ProviderShutdownMessage);
                    _statusProvider.SetStatus(ProviderStatus.Error, message);
                    _initCompletion.TrySetException(new LaunchDarklyProviderInitException(message));
                    break;
            }
        }

        private static string DescribeLastError(DataSourceStatus status, string fallback)
        {
            if (status.LastError is DataSourceStatus.ErrorInfo lastError)
            {
                return lastError.Message ?? lastError.ToString();
            }

            return fallback;
        }

        /// <inheritdoc />
        public override void Track(string trackingEventName, EvaluationContext evaluationContext = null, TrackingEventDetails trackingEventDetails = default)
        {
            var (value, details) = trackingEventDetails.ToLdValue();

            if (value.HasValue)
            {
                _client.Track(trackingEventName, _contextConverter.ToLdContext(evaluationContext), details, value.Value);
            }
            else if (details.Type != LdValueType.Null)
            {
                _client.Track(trackingEventName, _contextConverter.ToLdContext(evaluationContext), details);
            }
            else
            {
                _client.Track(trackingEventName, _contextConverter.ToLdContext(evaluationContext));
            }
        }
    }
}
