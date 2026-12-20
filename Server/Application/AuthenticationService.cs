using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using System.Text.Json;
using Server.Infrastructure;
using Shared.Models;

namespace Server.Application
{
    public sealed class AuthenticationService : IAuthenticationService
    {
        public async Task<string?> RequestPairingCodeAsync(
            IClientSession session,
            CancellationToken cancellationToken)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(5));

            Command command = Command.Create(CommandType.REGISTER_PAIRING);
            Response response = await session.SendCommandAsync(command, deadline.Token);

            deadline.Token.ThrowIfCancellationRequested();

            if (!response.Success || string.IsNullOrWhiteSpace(response.Data))
            {
                return null;
            }

            try
            {
                var dto = JsonSerializer.Deserialize<PairingCodeDto>(
                    response.Data,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

                if (dto != null &&
                    !string.IsNullOrWhiteSpace(dto.Code) &&
                    dto.Code.Length == 6 &&
                    dto.Code.All(char.IsDigit))
                {
                    return dto.Code;
                }
            }
            catch (JsonException)
            {
            }

            return null;
        }
    }
}