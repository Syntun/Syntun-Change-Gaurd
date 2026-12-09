using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace SyntunChangeGuard
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            bool created;
            using (Mutex instance = new Mutex(true, "Local\\BaharChangeGuard-v1", out created))
            {
                if (!created) { MessageBox.Show("برنامه از قبل باز است."); return; }
                string dataPath = StorageProfile.DataDirectory(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
                try
                {
                    string root = AppDomain.CurrentDomain.BaseDirectory;
                    // Also supports running from Visual Studio bin/Debug/net48.
                    DirectoryInfo location = new DirectoryInfo(root);
                    while (location != null && !File.Exists(Path.Combine(location.FullName, "backend", "worker.py"))) location = location.Parent;
                    if (location == null) throw new FileNotFoundException("پوشهٔ backend پیدا نشد. کل فایل ZIP را استخراج کن و exe را از پوشهٔ خودش اجرا کن.");
                    root = location.FullName;
                    string seed = Path.Combine(root, "seed_topics.json");
                    var profile = StorageProfile.Read(dataPath);
                    var store = new CatalogStore(dataPath, profile);
                    Catalog catalog;
                    try { catalog = store.Load(seed); }
                    catch (Exception ex)
                    {
                        if (!profile.IsShared) throw;
                        if (MessageBox.Show("بانک مشترک در دسترس نیست.\n" + ex.Message +
                            "\n\nبرای این جلسه فایل شخصی همین سیستم باز شود؟ تغییرهای شخصی خودکار به شبکه منتقل نمی‌شوند. تنظیم اتصال شبکه برای اجرای بعد باقی می‌ماند.",
                            "اتصال به شبکه", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                        store = new CatalogStore(dataPath); catalog = store.Load(seed);
                    }
                    Application.Run(new MainForm(root, store, catalog));
                }
                catch (Exception ex)
                {
                    MessageBox.Show("برنامه باز نشد.\n" + ex.Message + "\n\nمحل اطلاعات: " + dataPath +
                        "\nاگر topics.json خراب شده، پیش از هر تغییری از آن کپی بگیر و نسخهٔ topics.json.bak را بررسی کن. اطلاعات موجود خودکار پاک نمی‌شود.",
                        "یادآور اثر تغییرات", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                finally { instance.ReleaseMutex(); }
            }
        }
    }
}
