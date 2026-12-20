using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Shared.Models
{
    public sealed class PairingCodeDto
    {
        public string Code { get; set; } = string.Empty;
        public string MachineName { get; set; } = string.Empty;
    }
}