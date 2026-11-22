using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using System;
using System.IO;

namespace Client.Infrastructure
{
    public static class ClientIdentityStore
    {
        public static Guid LoadOrCreate()
        {
            string folder = Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData),
                "PBL4");

            string filePath = Path.Combine(folder, "client-id.txt");

            if (File.Exists(filePath))
            {
                string text = File.ReadAllText(filePath).Trim();

                if (Guid.TryParse(text, out Guid savedId) &&
                    savedId != Guid.Empty)
                {
                    return savedId;
                }

                throw new InvalidDataException(
                    "File client-id.txt chứa mã Client không hợp lệ.");
            }

            Directory.CreateDirectory(folder);

            Guid newId = Guid.NewGuid();
            File.WriteAllText(filePath, newId.ToString("D"));

            return newId;
        }
    }
}
