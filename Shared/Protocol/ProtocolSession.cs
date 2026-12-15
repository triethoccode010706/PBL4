using System.Collections.Concurrent;
using Shared.Models;
using Shared.Network;

namespace Shared.Protocol
{
    public class ProtocolSession
    {
        private readonly IDataSender _sender;
        private readonly Stream _stream;
        private readonly IMessageFramer _framer;
        private readonly IMessageSerializer _serializer;
        private readonly IMessageValidator _validator;
        private readonly CommandDispatcher _dispatcher;
        private readonly TimeSpan _requestTimeout;
        private readonly ConcurrentDictionary<string, TaskCompletionSource<Response>> _pending = new();
        public AuthenticationStatus AuthStatus { get; private set; }= AuthenticationStatus.NotAuthenticated;
        public event Action<Command>? CommandSent;
        public event Action<Command>? CommandReceived;
        public event Action<Response>? ResponseReceived;
        public event Action<Response>? ResponseSent;
        public event Action<ScreenFrame>? ScreenFrameReceived;
        public ProtocolSession(
            IDataSender sender,
            Stream stream,
            CommandDispatcher dispatcher,
            IMessageFramer? framer = null,
            IMessageSerializer? serializer = null,
            IMessageValidator? validator = null,
            TimeSpan? requestTimeout = null)
        {
            _sender = sender;
            _stream = stream;
            _dispatcher = dispatcher;
            _framer = framer ?? new MessageFramer();
            _serializer = serializer ?? new MessageSerializer();
            _validator = validator ?? new MessageValidator();
            _requestTimeout = requestTimeout ?? TimeSpan.FromSeconds(30);
            if (_requestTimeout <= TimeSpan.Zero && _requestTimeout != Timeout.InfiniteTimeSpan)
            {
                throw new ArgumentOutOfRangeException(nameof(requestTimeout));
            }
        }

        public async Task<Response> SendCommandAsync(
            Command command,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _validator.ValidateCommand(command);

            var tcs = new TaskCompletionSource<Response>(TaskCreationOptions.RunContinuationsAsynchronously);
            if (!_pending.TryAdd(command.RequestId, tcs))
            {
                throw new InvalidOperationException($"RequestId trùng: {command.RequestId}");
            }

            try
            {
                await WriteEnvelopeAsync(new ProtocolEnvelope
                {
                    Kind = ProtocolMessageKinds.Command,
                    Command = command
                }, cancellationToken);

                CommandSent?.Invoke(command);

                if (_requestTimeout == Timeout.InfiniteTimeSpan)
                {
                    return await tcs.Task.WaitAsync(cancellationToken);
                }

                return await tcs.Task.WaitAsync(_requestTimeout, cancellationToken);
            }
            catch
            {
                if (_pending.TryRemove(command.RequestId, out TaskCompletionSource<Response>? pending))
                {
                    pending.TrySetCanceled();
                }

                throw;
            }
        }

        public async Task RunAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    byte[]? payload = await _framer.ReadPayloadAsync(_stream, cancellationToken);
                    if (payload == null)
                    {
                        break;
                    }

                    ProtocolEnvelope? parsed = null;
                    ProtocolEnvelope envelope;
                    try
                    {
                        parsed = _serializer.DeserializeEnvelope(payload);
                        _validator.ValidateEnvelope(parsed);
                        envelope = parsed;
                    }
                    catch (Exception ex)
                    {
                        string requestId = parsed?.Command?.RequestId
                            ?? parsed?.Response?.RequestId
                            ?? Guid.NewGuid().ToString();
                        if (string.IsNullOrWhiteSpace(requestId))
                        {
                            requestId = Guid.NewGuid().ToString();
                        }

                        await WriteEnvelopeAsync(new ProtocolEnvelope
                        {
                            Kind = ProtocolMessageKinds.Response,
                            Response = Response.Fail(
                                requestId,
                                ErrorCodes.InvalidMessage,
                                ex.Message)
                        }, cancellationToken);
                        continue;
                    }

                    if (envelope.Kind == ProtocolMessageKinds.Command && envelope.Command != null)
                    {
                        Command command = envelope.Command;
                        await HandleInboundCommandAsync(command, cancellationToken);
                        if (command.Type == CommandType.DISCONNECT)
                        {
                            break;
                        }
                    }
                    else if (envelope.Kind == ProtocolMessageKinds.Response && envelope.Response != null)
                    {
                        HandleInboundResponse(envelope.Response);
                    }
                    else if (envelope.Kind == ProtocolMessageKinds.ScreenFrame && envelope.ScreenFrame != null)
                    {
                        ScreenFrameReceived?.Invoke(envelope.ScreenFrame);
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (EndOfStreamException)
            {
            }
            catch (ProtocolValidationException)
            {
            }
            catch (IOException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
            finally
            {
                CancelPending();
            }
        }

        private async Task HandleInboundCommandAsync(Command command, CancellationToken cancellationToken)
        {
            CommandReceived?.Invoke(command);

            Response response = await _dispatcher.DispatchAsync(command, cancellationToken);
            await WriteEnvelopeAsync(new ProtocolEnvelope
            {
                Kind = ProtocolMessageKinds.Response,
                Response = response
            }, cancellationToken);

            ResponseSent?.Invoke(response);
        }

        private void HandleInboundResponse(Response response)
        {
            ResponseReceived?.Invoke(response);

            if (_pending.TryRemove(response.RequestId, out TaskCompletionSource<Response>? pending))
            {
                pending.TrySetResult(response);
            }
        }

        private async Task WriteEnvelopeAsync(ProtocolEnvelope envelope, CancellationToken cancellationToken)
        {
            byte[] payload = _serializer.SerializeEnvelope(envelope);
            byte[] packet = _framer.Frame(payload);
            await _sender.SendAsync(packet, cancellationToken);
        }

        private void CancelPending()
        {
            foreach (var pair in _pending)
            {
                if (_pending.TryRemove(pair.Key, out TaskCompletionSource<Response>? pending))
                {
                    pending.TrySetCanceled();
                }
            }
        }
        public void MarkPendingPairing()
        {
            if (AuthStatus != AuthenticationStatus.NotAuthenticated)
            {
                throw new InvalidOperationException(
                    "Phiên không ở trạng thái khởi tạo để chờ ghép nối.");
            }

            AuthStatus = AuthenticationStatus.PendingPairing;
        }

        public void MarkAuthenticated()
        {
            if (AuthStatus != AuthenticationStatus.NotAuthenticated &&
                AuthStatus != AuthenticationStatus.PendingPairing)
            {
                throw new InvalidOperationException(
                    "Phiên không ở trạng thái chờ xác thực hoặc chờ ghép nối.");
            }

            AuthStatus = AuthenticationStatus.Authenticated;
        }

        public void MarkAuthenticationFailed()
        {
            if (AuthStatus != AuthenticationStatus.NotAuthenticated)
            {
                return;
            }

            AuthStatus = AuthenticationStatus.Failed;
        }
        private bool CanExecuteCommand(Command command)
        {
            return CommandAuthorization.CanExecute(
                command.Type,
                AuthStatus);
        }
        public async Task SendScreenFrameAsync( ScreenFrame frame,CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var envelope = new ProtocolEnvelope
            {
                Kind = ProtocolMessageKinds.ScreenFrame,
                ScreenFrame = frame
            };

            _validator.ValidateEnvelope(envelope);

            await WriteEnvelopeAsync(
                envelope,
                cancellationToken);
        }
    }
}
