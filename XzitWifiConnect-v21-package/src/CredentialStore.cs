using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace XzitWifiConnect
{
    internal static class CredentialStore
    {
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("XzitWifiConnect.credentials.v2");

        private static string StorePath
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "XzitWifiConnect", "credentials.bin");
            }
        }

        public static bool TryLoad(out string studentId, out string password, out Carrier carrier)
        {
            studentId = "";
            password = "";
            carrier = Carrier.ChinaMobile;
            try
            {
                if (!File.Exists(StorePath)) return false;
                byte[] encrypted = File.ReadAllBytes(StorePath);
                byte[] clear = ProtectedData.Unprotect(encrypted, Entropy, DataProtectionScope.CurrentUser);
                string[] fields = Encoding.UTF8.GetString(clear).Split(new[] { '\n' }, 3);
                if (fields.Length != 3) return false;
                int carrierValue;
                if (!Int32.TryParse(fields[2], out carrierValue) ||
                    carrierValue < (int)Carrier.ChinaMobile || carrierValue > (int)Carrier.ChinaTelecom)
                    return false;
                studentId = fields[0];
                password = fields[1];
                carrier = (Carrier)carrierValue;
                return studentId.Length > 0 && password.Length > 0;
            }
            catch { return false; }
        }

        public static bool TrySave(string studentId, string password, Carrier carrier)
        {
            try
            {
                string path = StorePath;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string value = studentId.Trim() + "\n" + password + "\n" + ((int)carrier).ToString();
                byte[] encrypted = ProtectedData.Protect(Encoding.UTF8.GetBytes(value), Entropy, DataProtectionScope.CurrentUser);
                File.WriteAllBytes(path, encrypted);
                return true;
            }
            catch { return false; }
        }

        public static bool TryClear()
        {
            try
            {
                if (File.Exists(StorePath)) File.Delete(StorePath);
                string legacyPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "XzitWifiConnect", "student.txt");
                if (File.Exists(legacyPath)) File.Delete(legacyPath);
                return true;
            }
            catch { return false; }
        }
    }
}
