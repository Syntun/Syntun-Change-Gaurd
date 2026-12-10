using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SyntunChangeGuard
{
    internal sealed class StorageDialog : Form
    {
        private readonly CatalogStore current;
        private readonly string seedPath;
        private readonly RadioButton local = new RadioButton { Text = "شخصی و آفلاین روی این سیستم", AutoSize = true };
        private readonly RadioButton shared = new RadioButton { Text = "بانک مشترک شبکه (SQL Server)", AutoSize = true };
        private readonly TextBox server = new TextBox();
        private readonly TextBox database = new TextBox { MaxLength = 128 };
        private readonly CheckBox windows = new CheckBox { Text = "ورود با حساب ویندوز", AutoSize = true };
        private readonly TextBox user = new TextBox();
        private readonly TextBox password = new TextBox { UseSystemPasswordChar = true };
        private readonly CheckBox trust = new CheckBox { Text = "به گواهی این سرور داخلی اعتماد دارم", AutoSize = true };
        private readonly Label info = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleRight };
        private readonly Label report = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleRight };
        private readonly Button test = new Button { Text = "آزمایش اتصال", AutoSize = true };
        private readonly Button apply = new Button { Text = "استفاده از این محل", AutoSize = true };
        private readonly Button cancel = new Button { Text = "انصراف", DialogResult = DialogResult.Cancel, AutoSize = true };
        private readonly Panel network = new Panel { Dock = DockStyle.Fill };
        private readonly Button setup = new Button {Text="راه‌اندازی بانک", AutoSize=true};
        private bool working;
        internal CatalogStore NewStore { get; private set; }
        internal Catalog NewCatalog { get; private set; }
        internal StorageDialog(CatalogStore store, string seed)
        {
            current = store; seedPath = seed;
            Text = "محل ذخیرهٔ موضوع‌ها و هشدارها"; StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Tahoma", 10F); RightToLeft = RightToLeft.Yes; AutoScaleMode = AutoScaleMode.Dpi;
            Size = new Size(640, 590); MinimumSize = new Size(560, 530);
            MinimizeBox = false; MaximizeBox = false;
            var body = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18), ColumnCount = 1, RowCount = 6 };
            foreach (int height in new[] { 40, 40, 244, 65 }) body.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); body.RowStyles.Add(new RowStyle(SizeType.Absolute, 55));
            body.Controls.Add(local,0,0); body.Controls.Add(shared,0,1); body.Controls.Add(network,0,2);
            var fields = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 6 };
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 125)); fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for(int i=0;i<6;i++) fields.RowStyles.Add(new RowStyle(SizeType.Percent, 100F/6));
            AddField(fields, "سرور یا IP و پورت", server, 0); fields.Controls.Add(windows,1,1);
            AddField(fields,"نام کاربری SQL",user,2); AddField(fields,"رمز عبور SQL",password,3);
            fields.Controls.Add(trust,1,4); AddField(fields,"نام بانک",database,5); network.Controls.Add(fields);
            body.Controls.Add(info,0,3); body.Controls.Add(report,0,4);
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
            foreach(var b in new[]{apply,test,setup,cancel}) { b.Height = 36; buttons.Controls.Add(b); }
            body.Controls.Add(buttons,0,5); Controls.Add(body); CancelButton = cancel;
            var p = current.Profile; server.Text = p.Server; database.Text = String.IsNullOrWhiteSpace(p.Database) ? StorageProfile.DefaultDatabase : p.Database; user.Text = p.User;
            windows.Checked = p.WindowsLogin; trust.Checked = p.TrustCertificate;
            shared.Checked = p.IsShared; local.Checked = !p.IsShared;
            local.CheckedChanged += delegate { UpdateInputs(); }; shared.CheckedChanged += delegate { UpdateInputs(); };
            windows.CheckedChanged += delegate { UpdateInputs(); };
            database.TextChanged += delegate { report.Text = ""; };
            server.TextChanged += delegate { report.Text = ""; }; user.TextChanged += delegate { report.Text = ""; };
            password.TextChanged += delegate { report.Text = ""; }; trust.CheckedChanged += delegate { report.Text = ""; };
            setup.Click += async delegate {
                using(var wizard=new Form {Text="راه‌اندازی بانک مشترک",Size=new Size(490,210),StartPosition=FormStartPosition.CenterParent,RightToLeft=RightToLeft.Yes}) {
                    var box=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,Padding=new Padding(12)};var member=new TextBox{Width=420,MaxLength=128};var ok=new Button{Text="آماده‌سازی",DialogResult=DialogResult.OK,AutoSize=true};
                    box.Controls.Add(new Label{Text="بانک و ساختار لازم آماده می‌شوند. نام Login موجود همکار (اختیاری):",AutoSize=true});box.Controls.Add(member);box.Controls.Add(ok);wizard.Controls.Add(box);if(wizard.ShowDialog(this)!=DialogResult.OK)return;
                    try { working=true;UpdateInputs();var profile=InputProfile();var login=member.Text.Trim();await Task.Run(()=>DatabaseSetup.Prepare(profile,Path.GetDirectoryName(seedPath),login)); }
                    catch(Exception ex){report.Text=ex.Message;return;}finally{working=false;UpdateInputs();}
                }
                await Connect(true);
            };
            test.Click += async delegate { await Connect(false); }; apply.Click += async delegate { await Connect(true); };
            FormClosing += delegate(object sender, FormClosingEventArgs e) { if (working) e.Cancel = true; };
            UpdateInputs();
        }
        private static void AddField(TableLayoutPanel t, string label, TextBox field, int row)
        {
            t.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Right },0,row);
            field.RightToLeft = RightToLeft.No; field.Dock = DockStyle.Top; t.Controls.Add(field,1,row);
        }
        private void UpdateInputs()
        {
            bool net = shared.Checked; network.Enabled = net && !working; setup.Enabled = test.Enabled = net && !working;
            user.Enabled = password.Enabled = !windows.Checked;
            local.Enabled = shared.Enabled = apply.Enabled = cancel.Enabled = !working;
            info.Text = net ? "راه‌اندازی اولیه را مدیر سرور انجام می‌دهد. برای نمونه نشانی را به شکل SERVER,1433 بنویس."
                : "موضوع‌ها و هشدارها از فایل شخصی همین کاربر ویندوز خوانده می‌شوند.";
            if (net && !windows.Checked && current.Profile.IsShared && !String.IsNullOrEmpty(current.Profile.ProtectedPassword))
                info.Text += " برای همان سرور و کاربر، خالی گذاشتن رمز یعنی استفاده از رمز قبلی.";
        }
        private StorageProfile InputProfile()
        {
            if (local.Checked) return new StorageProfile();
            var profile = new StorageProfile { Mode = "sql", Server = server.Text.Trim(), WindowsLogin = windows.Checked,
                Database = database.Text.Trim(), User = user.Text.Trim(), TrustCertificate = trust.Checked };
            if (!profile.WindowsLogin)
            {
                if (password.TextLength > 0) profile.SetPassword(password.Text);
                else if (String.Equals(current.Profile.Server,profile.Server,StringComparison.OrdinalIgnoreCase) && current.Profile.User == profile.User)
                    profile.ProtectedPassword = current.Profile.ProtectedPassword;
            }
            return profile;
        }
        private async Task Connect(bool activate)
        {
            if (working) return;
            working = true; UpdateInputs(); report.Text = "در حال بررسی محل ذخیره…";
            try
            {
                var profile = InputProfile();
                var candidate = new CatalogStore(current.DirectoryPath,profile);
                Catalog loaded = await Task.Run(() => candidate.ReadForSwitch(seedPath));
                if (!activate)
                {
                    report.Text = loaded == null ? "اتصال برقرار شد. بانک آمادهٔ اولین راه‌اندازی است." : "اتصال برقرار شد. تعداد موضوع‌های مشترک: " + loaded.topics.Count;
                    return;
                }
                if (loaded == null)
                {
                    DialogResult choice = MessageBox.Show(this,
                        "این بانک هنوز راه‌اندازی نشده است.\nبله: موضوع‌ها و هشدارهای فایل شخصی این سیستم در بانک قرار بگیرند.\nخیر: با فهرست خالی شروع کن.\nانصراف: بدون تغییر برگرد.",
                        "اولین راه‌اندازی بانک مشترک",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button3);
                    if (choice == DialogResult.Cancel) { report.Text = "راه‌اندازی لغو شد."; return; }
                    Catalog first = choice == DialogResult.Yes ? new CatalogStore(current.DirectoryPath).Load(seedPath) : new Catalog();
                    await Task.Run(() => candidate.Save(first)); loaded = first;
                }
                profile.Write(current.DirectoryPath);
                NewStore = candidate; NewCatalog = loaded; working = false; DialogResult = DialogResult.OK; Close();
            }
            catch (Exception ex) { report.Text = "اتصال یا فعال‌سازی انجام نشد.";
                MessageBox.Show(this, ex.Message,"محل ذخیره",MessageBoxButtons.OK,MessageBoxIcon.Warning); }
            finally { working = false; if (!IsDisposed) UpdateInputs(); }
        }
    }
}
