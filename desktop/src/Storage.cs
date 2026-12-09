using System;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace SyntunChangeGuard
{
    public sealed class StorageProfile
    {
        public string Mode { get; set; }
        public string Server { get; set; }
        public string Database { get; set; }
        internal const string DefaultDatabase = "SyntunChangeGuard";
        internal static string DataDirectory(string appData)
        {
            string current = Path.Combine(appData, DefaultDatabase);
            string previous = Path.Combine(appData, "BaharChangeGuard");
            // Reuse an existing installation without copying credentials or splitting its catalog.
            if (!File.Exists(Path.Combine(current, "storage.json")) && !File.Exists(Path.Combine(current, "topics.json")) &&
                (File.Exists(Path.Combine(previous, "storage.json")) || File.Exists(Path.Combine(previous, "topics.json")))) return previous;
            return current;
        }
        public bool WindowsLogin { get; set; }
        public string User { get; set; }
        public string ProtectedPassword { get; set; }
        public bool TrustCertificate { get; set; }
        public StorageProfile() { Mode = "local"; WindowsLogin = true; }
        internal bool IsShared { get { return Mode == "sql"; } }
        internal string Summary { get { return IsShared ? "مشترک در شبکه  •  " + Server : "شخصی روی این سیستم"; } }
        internal static StorageProfile Read(string directory)
        {
            string path = Path.Combine(directory, "storage.json");
            if (!File.Exists(path)) return new StorageProfile();
            StorageProfile profile = Json.Read<StorageProfile>(File.ReadAllText(path, Encoding.UTF8));
            if (profile == null || (profile.Mode != "local" && profile.Mode != "sql"))
                throw new InvalidDataException("تنظیمات محل ذخیره معتبر نیست.");
            // Older profiles used a fixed database name and did not store it in JSON.
            if (profile.IsShared && String.IsNullOrWhiteSpace(profile.Database)) profile.Database = "BaharChangeGuard";
            return profile;
        }
        internal void Write(string directory)
        {
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "storage.json");
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, Json.Write(this), new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        internal void SetPassword(string value)
        {
            ProtectedPassword = Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser));
        }
        internal string ConnectionString()
        {
            if (String.IsNullOrWhiteSpace(Server)) throw new InvalidDataException("نام یا نشانی سرور را وارد کن.");
            var builder = new SqlConnectionStringBuilder { DataSource = Server.Trim(), InitialCatalog = String.IsNullOrWhiteSpace(Database) ? DefaultDatabase : Database.Trim(),
                IntegratedSecurity = WindowsLogin, Encrypt = true, TrustServerCertificate = TrustCertificate,
                ConnectTimeout = 5, ApplicationName = "SyntunChangeGuard", PersistSecurityInfo = false };
            if (!WindowsLogin)
            {
                if (String.IsNullOrWhiteSpace(User) || String.IsNullOrEmpty(ProtectedPassword))
                    throw new InvalidDataException("نام کاربری و رمز SQL Server را وارد کن.");
                builder.UserID = User.Trim();
                builder.Password = Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(ProtectedPassword), null, DataProtectionScope.CurrentUser));
            }
            return builder.ConnectionString;
        }
    }
    internal sealed class CatalogConflict : InvalidOperationException
    {
        internal CatalogConflict() : base("همکارت بعد از آخرین دریافت، بانک را تغییر داده است. تغییر تو ذخیره نشد. در «موضوع‌ها و هشدارها» گزینهٔ «دریافت از سرور» را بزن و دوباره ویرایش کن.") { }
    }
    internal sealed class SharedCatalog
    {
        private readonly StorageProfile profile;
        private Guid? stamp;
        internal SharedCatalog(StorageProfile settings) { profile = settings; }
        internal Catalog Read()
        {
            using (var connection = new SqlConnection(profile.ConnectionString()))
            using (var command = new SqlCommand("dbo.ChangeGuardRead", connection))
            {
                command.CommandType = CommandType.StoredProcedure; command.CommandTimeout = 8; connection.Open();
                using (var reader = command.ExecuteReader(CommandBehavior.SingleRow))
                {
                    if (!reader.Read()) throw new InvalidDataException("ردیف اصلی بانک وجود ندارد. اسکریپت راه‌اندازی را بررسی کن.");
                    Guid newStamp = reader.GetGuid(0);
                    Catalog result = null;
                    if (!reader.IsDBNull(1))
                    {
                        result = Json.Read<Catalog>(reader.GetString(1));
                        CatalogStore.Validate(result);
                    }
                    stamp = newStamp; return result;
                }
            }
        }
        internal void Save(Catalog catalog)
        {
            CatalogStore.Validate(catalog);
            if (!stamp.HasValue) throw new CatalogConflict();
            using (var connection = new SqlConnection(profile.ConnectionString()))
            using (var command = new SqlCommand("dbo.ChangeGuardSave", connection))
            {
                command.CommandType = CommandType.StoredProcedure; command.CommandTimeout = 8;
                command.Parameters.Add("@Expected", SqlDbType.UniqueIdentifier).Value = stamp.Value;
                command.Parameters.Add("@Payload", SqlDbType.NVarChar, -1).Value = Json.Write(catalog);
                try { connection.Open(); stamp = (Guid)command.ExecuteScalar(); }
                catch (SqlException ex) { if (ex.Number == 51001) throw new CatalogConflict(); throw; }
            }
        }
    }
}
