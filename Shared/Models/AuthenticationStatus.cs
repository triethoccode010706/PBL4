using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Shared.Models
{
    public enum AuthenticationStatus
    {
        NotAuthenticated,
        PendingPairing,
        Authenticated,
        Failed
    }
}