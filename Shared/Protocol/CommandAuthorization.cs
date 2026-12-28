using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using Shared.Models;

namespace Shared.Protocol
{
    public static class CommandAuthorization
    {
        public static bool CanExecute(
            CommandType commandType,
            AuthenticationStatus authenticationStatus)
        {
            if (commandType == CommandType.DISCONNECT)
            {
                return true;
            }

            if (commandType == CommandType.REGISTER_PAIRING)
            {
                return authenticationStatus == AuthenticationStatus.NotAuthenticated
                    || authenticationStatus == AuthenticationStatus.PendingPairing;
            }

            if (authenticationStatus == AuthenticationStatus.PendingPairing)
            {
                return commandType is CommandType.PING
                    or CommandType.GET_INFO
                    or CommandType.PAIR_APPROVED;
            }

            if (authenticationStatus != AuthenticationStatus.Authenticated)
            {
                return false;
            }

            return Enum.IsDefined(typeof(CommandType), commandType);
        }
    }
}