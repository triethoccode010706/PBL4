using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Text.Json;
using Shared.Models;
using Shared.Protocol;

namespace Client.Application.Handlers
{
    public sealed class RegisterPairingCommandHandler : ICommandHandler
    {
        private readonly Func<string> _pairingCodeProvider;

        public RegisterPairingCommandHandler(Func<string> pairingCodeProvider)
        {
            _pairingCodeProvider = pairingCodeProvider;
        }

        public CommandType CommandType => CommandType.REGISTER_PAIRING;

        public Task<Response> HandleAsync(Command command, CancellationToken cancellationToken = default)
        {
            var dto = new PairingCodeDto
            {
                Code = _pairingCodeProvider(),
                MachineName = Environment.MachineName
            };

            return Task.FromResult(Response.Ok(
                command.RequestId,
                "Đã gửi mã ghép nối",
                JsonSerializer.Serialize(dto)));
        }
    }

    public sealed class PairApprovedCommandHandler : ICommandHandler
    {
        private readonly Action _onPaired;

        public PairApprovedCommandHandler(Action onPaired)
        {
            _onPaired = onPaired;
        }

        public CommandType CommandType => CommandType.PAIR_APPROVED;

        public Task<Response> HandleAsync(Command command, CancellationToken cancellationToken = default)
        {
            _onPaired();
            return Task.FromResult(Response.Ok(command.RequestId, "Client đã sẵn sàng được điều khiển"));
        }
    }
}