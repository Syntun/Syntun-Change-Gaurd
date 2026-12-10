using System;
using System.Net;
using System.Diagnostics;
using System.Windows.Forms;
using System.Drawing;

namespace SyntunChangeGuard {
    internal sealed class ReleaseUpdate : Form {
        const string Repo = "https://github.com/Syntun/Syntun-Change-Gaurd";
        public sealed class Release { public string tag_name { get; set; } public Asset[] assets {get;set;} }
        public sealed class Asset { public string name {get;set;} }
        internal ReleaseUpdate() {
            Text="بررسی به‌روزرسانی سینتون"; ClientSize=new Size(465,230);
            StartPosition=FormStartPosition.CenterParent; RightToLeft=RightToLeft.Yes;
            var layout=new FlowLayoutPanel { Dock=DockStyle.Fill, FlowDirection=FlowDirection.TopDown, Padding=new Padding(12), WrapContents=false };
            var key=new TextBox {Width=425, UseSystemPasswordChar=true};
            var status=new Label {Width=425, Height=50};
            var check=new Button {Text="بررسی نسخه",AutoSize=true};
            var open=new Button {Text="باز کردن صفحهٔ انتشار",AutoSize=true};
            layout.Controls.Add(new Label {Text="توکن خواندن مخزن خصوصی (فقط برای همین بررسی)",AutoSize=true});
            layout.Controls.Add(key);layout.Controls.Add(check);layout.Controls.Add(status);layout.Controls.Add(open);Controls.Add(layout);
            open.Click+=delegate { Process.Start(new ProcessStartInfo(Repo+"/releases/latest"){UseShellExecute=true}); };
            check.Click+=async delegate {
                check.Enabled=false;status.Text="در حال بررسی…";
                try { using(var client=new WebClient()){
                    client.Headers["User-Agent"]="SyntunChangeGuard";
                    if(key.TextLength>0)client.Headers["Authorization"]="Bearer "+key.Text.Trim();
                    var r=Json.Read<Release>(await client.DownloadStringTaskAsync("https://api.github.com/repos/Syntun/Syntun-Change-Gaurd/releases/latest"));
                    Version version;
                    if(r==null||r.tag_name==null||!Version.TryParse(r.tag_name.TrimStart('v'),out version)||r.assets==null||!Array.Exists(r.assets,a=>a.name.EndsWith("-win-x64.zip")))throw new FormatException();
                    var installed=typeof(ReleaseUpdate).Assembly.GetName().Version;
                    status.Text=version>installed?"نسخهٔ جدید آماده است: "+r.tag_name:"نسخهٔ نصب‌شده به‌روز است.";
                }} catch(WebException){status.Text="بررسی انجام نشد. اینترنت و دسترسی خواندن مخزن خصوصی را بررسی کنید.";}
                catch(Exception){status.Text="اطلاعات نسخهٔ ویندوز معتبر نیست.";}
                finally {key.Clear();check.Enabled=true;}
            };
        }
    }
}
