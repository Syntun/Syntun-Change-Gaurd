using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SyntunChangeGuard
{
    internal sealed class ReleaseUpdate : Form
    {
        private const string Api = "https://api.github.com/repos/Syntun/Syntun-Change-Gaurd/releases/";
        private const string Releases = "https://github.com/Syntun/Syntun-Change-Gaurd/releases/latest";
        private readonly TextBox token = new TextBox { UseSystemPasswordChar = true, Width = 430 };
        private readonly Label status = new Label { Width = 430, Height = 55 };
        private readonly Button check = new Button { Text = "بررسی نسخه", AutoSize = true };
        private readonly Button install = new Button { Text = "دانلود و نصب", AutoSize = true, Enabled = false };
        private readonly ProgressBar progress = new ProgressBar { Width = 430 };
        private Asset candidate;
        private string target;
        private bool busy;

        public sealed class Release
        {
            public string tag_name { get; set; }
            public Asset[] assets { get; set; }
        }
        public sealed class Asset
        {
            public long id { get; set; }
            public string name { get; set; }
            public string digest { get; set; }
            public long size { get; set; }
        }

        internal ReleaseUpdate()
        {
            Text = "به‌روزرسانی سینتون";
            ClientSize = new Size(480, 300);
            StartPosition = FormStartPosition.CenterParent;
            RightToLeft = RightToLeft.Yes;
            BackColor = Color.FromArgb(16, 24, 36);
            ForeColor = Color.WhiteSmoke;
            Font = new Font("Tahoma", 10);
            var layout = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
                Padding = new Padding(14), WrapContents = false };
            var open = new Button { Text = "صفحهٔ انتشار", AutoSize = true };
            var buttons = new FlowLayoutPanel { Width = 440, Height = 48 };
            foreach (var b in new[] { check, install, open })
            {
                b.BackColor = Color.FromArgb(29, 55, 74);
                b.Height = 36;
                buttons.Controls.Add(b);
            }
            layout.Controls.Add(new Label { Text = "نسخهٔ فعلی  " + Application.ProductVersion, AutoSize = true });
            layout.Controls.Add(new Label { Text = "توکن خواندن مخزن خصوصی، فقط برای این جلسه", AutoSize = true });
            layout.Controls.Add(token);
            layout.Controls.Add(buttons);
            layout.Controls.Add(progress);
            layout.Controls.Add(status);
            Controls.Add(layout);
            Shown += delegate { check.PerformClick(); };
            token.TextChanged += delegate { candidate = null; install.Enabled = false; status.Text = ""; };
            open.Click += delegate { Process.Start(new ProcessStartInfo(Releases) { UseShellExecute = true }); };
            check.Click += async delegate { await Run(false); };
            install.Click += async delegate { await Run(true); };
            FormClosing += delegate(object sender, FormClosingEventArgs e) { e.Cancel = busy; };
        }

        private async Task Run(bool download)
        {
            if (busy || (download && candidate == null)) return;
            if (download && MessageBox.Show(this, "نسخهٔ " + target + " دانلود و نصب شود؟ پس از بررسی فایل، برنامه بسته و دوباره باز می‌شود. چک‌لیست باز را ابتدا ذخیره کنید.",
                "نصب به‌روزرسانی", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            busy = true;
            check.Enabled = install.Enabled = token.Enabled = false;
            progress.Value = 0;
            string work = null;
            bool launched = false;
            try
            {
                using (var client = new WebClient())
                {
                    client.Headers["User-Agent"] = "SyntunChangeGuard";
                    if (token.Text.Trim().Length > 0) client.Headers["Authorization"] = "Bearer " + token.Text.Trim();
                    if (!download)
                    {
                        candidate = null;
                        status.Text = "در حال بررسی آخرین انتشار…";
                        var release = Json.Read<Release>(await client.DownloadStringTaskAsync(Api + "latest"));
                        if (release == null || !Regex.IsMatch(release.tag_name ?? "", @"^v\d+\.\d+\.\d+$") || release.assets == null)
                            throw new InvalidDataException();
                        target = release.tag_name.Substring(1);
                        if (new Version(target) <= typeof(ReleaseUpdate).Assembly.GetName().Version)
                        {
                            status.Text = "نسخهٔ نصب‌شده به‌روز است.";
                            return;
                        }
                        var file = Array.Find(release.assets, a => a.name == "SyntunChangeGuard-" + target + "-win-x64.zip");
                        if (file == null || file.id <= 0 || file.size <= 0 || !Regex.IsMatch(file.digest ?? "", "^sha256:[0-9a-f]{64}$"))
                            throw new InvalidDataException();
                        candidate = file;
                        status.Text = "نسخهٔ جدید " + target + " آماده است. حجم دانلود " + (file.size / 1000000) + " مگابایت";
                        return;
                    }
                    var root = Path.GetDirectoryName(Application.ExecutablePath);
                    var runtime = Path.Combine(root, "runtime");
                    var helper = Path.Combine(root, "backend", "install_update.py");
                    if (!File.Exists(helper) || !File.Exists(Path.Combine(runtime, "pythonw.exe")))
                    {
                        status.Text = "برای نصب از داخل برنامه، نسخهٔ کامل ZIP ویندوز را از صفحهٔ انتشار دریافت کنید.";
                        return;
                    }
                    foreach (string folder in Directory.GetDirectories(root, ".syntun-update-*"))
                    {
                        if (!Regex.IsMatch(Path.GetFileName(folder), @"^\.syntun-update-[0-9a-f]{32}$") ||
                            (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0 || !File.Exists(Path.Combine(folder, "complete")) || Directory.GetDirectories(folder).Length > 1)
                            continue;
                        try
                        {
                            foreach (string path in Directory.GetFiles(runtime))
                                File.Delete(Path.Combine(folder, Path.GetFileName(path)));
                            File.Delete(Path.Combine(folder, "install_update.py"));
                            File.Delete(Path.Combine(folder, "complete"));
                            var empty = Path.Combine(folder, "SyntunChangeGuard");
                            if (Directory.Exists(empty)) Directory.Delete(empty);
                            Directory.Delete(folder);
                        }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                    work = Path.Combine(root, ".syntun-update-" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(work);
                    status.Text = "در حال دانلود…";
                    client.Headers["Accept"] = "application/octet-stream";
                    client.DownloadProgressChanged += delegate(object sender, DownloadProgressChangedEventArgs e)
                    { progress.Value = Math.Min(100, (int)(100L * e.BytesReceived / candidate.size)); };
                    await client.DownloadFileTaskAsync(Api + "assets/" + candidate.id, Path.Combine(work, "release.zip"));
                    status.Text = "در حال کنترل صحت فایل و آماده‌سازی نصب…";
                    foreach (var path in Directory.GetFiles(runtime))
                        File.Copy(path, Path.Combine(work, Path.GetFileName(path)));
                    File.Copy(helper, Path.Combine(work, "install_update.py"));
                    File.WriteAllText(Path.Combine(work,"python312._pth"), "python312.zip\r\n.\r\n");
                    var args = "install_update.py prepare " + candidate.digest.Substring(7);
                    using (var proc = Process.Start(new ProcessStartInfo(Path.Combine(work, "pythonw.exe"), args)
                        { UseShellExecute = false, WorkingDirectory = work }))
                    {
                        await Task.Run(() => proc.WaitForExit());
                        if (proc.ExitCode != 0) throw new InvalidDataException();
                    }
                    string stagedExe = Path.Combine(work, "SyntunChangeGuard", "SyntunChangeGuard.exe");
                    var staged = System.Reflection.AssemblyName.GetAssemblyName(stagedExe);
                    if (staged.Name != "SyntunChangeGuard" || staged.Version.ToString(3) != target)
                        throw new InvalidDataException();
                    Process.Start(new ProcessStartInfo(Path.Combine(work, "pythonw.exe"),
                        "install_update.py install " + Process.GetCurrentProcess().Id)
                        { UseShellExecute = false, WorkingDirectory = work });
                    launched = true;
                }
            }
            catch (WebException) { status.Text = "دانلود یا بررسی انجام نشد. اینترنت و دسترسی خواندن مخزن را بررسی کنید."; }
            catch (InvalidDataException) { status.Text = "بستهٔ معتبر برای این نسخه پیدا نشد یا بررسی فایل ناموفق بود."; }
            catch (Exception ex) { status.Text = "آماده‌سازی انجام نشد. دسترسی نوشتن و فضای آزاد را بررسی کنید. " + ex.Message; }
            finally
            {
                if (!launched && work != null)
                {
                    try { Directory.Delete(work, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
                busy = false;
                token.Enabled = check.Enabled = true;
                install.Enabled = candidate != null;
            }
            if (launched) Application.Exit();
        }
    }
}
