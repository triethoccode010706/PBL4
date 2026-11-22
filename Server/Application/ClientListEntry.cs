using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Server.Domain;

namespace Server.Application
{
    public sealed record ClientListEntry(
        string RowKey,
        string? ActiveSessionId,
        ClientSystemInfo Info);
}