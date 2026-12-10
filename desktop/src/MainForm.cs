using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SyntunChangeGuard
{
    // Drop-in replacement: .NET Framework 4.8, C# 5, no additional UI packages.
    internal sealed class MainForm : Form
    {
        private static readonly string UiFamily = Environment.OSVersion.Platform == PlatformID.Win32NT ? "Tahoma" : "DejaVu Sans";
        private static readonly Color Canvas = Color.FromArgb(15, 21, 31);
        private static readonly Color Surface = Color.FromArgb(24, 34, 49);
        private static readonly Color Field = Color.FromArgb(18, 27, 40);
        private static readonly Color Outline = Color.FromArgb(43, 58, 77);
        private static readonly Color Ink = Color.FromArgb(232, 239, 248);
        private static readonly Color Muted = Color.FromArgb(158, 177, 199);
        private static readonly Color Accent = Color.FromArgb(94, 224, 184);
        private static readonly Color Amber = Color.FromArgb(247, 201, 121);
        private static readonly Color Coral = Color.FromArgb(255, 157, 151);
        private static readonly Color Selected = Color.FromArgb(39, 62, 76);
        private CatalogStore store;
        private ActionButton storageButton, reloadButton;
        private readonly WorkerBridge worker;
        private readonly string root;
        private Catalog catalog;
        private TextBox inputBox, matchDetails, topicDetails, resultLabel, modelDetails;
        private Label status, footer, heading, subtitle, inputHint, characterCount;
        private Label topicsCount, pendingCount, completedCount, topicCounter;
        private ActionButton analyzeButton, reportButton, refreshButton, sampleButton;
        private ActionButton warningsTab, reasonsTab;
        private CheckBox semanticBox;
        private NumericUpDown thresholdBox;
        private DataGridView matchGrid, warningGrid;
        private ListBox topicList;
        private Panel managePage, settingsPage, contentHost, warningsView, reasonsView;
        private Label warningsEmpty, reasonsEmpty;
        private ProgressLine completionLine;
        private ToolTip tips;
        private readonly List<Panel> pages = new List<Panel>();
        private readonly List<ActionButton> navButtons = new List<ActionButton>();
        private AnalysisResult lastResult;
        private string lastText;
        private DateTime lastTime;
        private bool busy;
        private int currentPage;

        public MainForm(string appRoot, CatalogStore catalogStore, Catalog loaded)
        {
            root = appRoot; store = catalogStore; catalog = loaded; worker = new WorkerBridge(root);
            Text = "سینتون | یادآور اثر تغییرات";
            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
                Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Font = new Font(UiFamily, 9.5F);
            BackColor = Canvas; ForeColor = Ink;
            // Geometry is explicit LTR; every Persian text control is RTL.
            // This avoids mirroring a sidebar or a table twice in WinForms.
            RightToLeft = RightToLeft.No; RightToLeftLayout = false;
            AutoScaleMode = AutoScaleMode.Dpi; AutoScaleDimensions = new SizeF(96F, 96F);
            MinimumSize = new Size(1040, 700);
            Rectangle screen = Screen.FromPoint(Cursor.Position).WorkingArea;
            Size = new Size(Math.Min(1320, screen.Width), Math.Min(900, screen.Height));
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true; KeyPreview = true;
            tips = new ToolTip { AutoPopDelay = 18000, InitialDelay = 450, ReshowDelay = 150 };
            BuildUi(); RefreshTopics(); UpdateStorageLabels(); ShowPage(0);
            Shown += async delegate { await CheckStatus(); };
            KeyDown += async delegate(object sender, KeyEventArgs e)
            {
                if (e.Control && e.KeyCode == Keys.Enter && currentPage == 0 && !busy)
                { e.Handled = true; e.SuppressKeyPress = true; await Analyze(); }
            };
            FormClosed += delegate { worker.Dispose(); tips.Dispose(); };
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr handle, int attribute, ref int value, int size);
        private static void DarkTitle(Form form)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            try { int enabled = 1; DwmSetWindowAttribute(form.Handle, 20, ref enabled, sizeof(int)); }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); DarkTitle(this); }

        private static TableLayoutPanel Table(int columns, int rows)
        {
            var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = columns, RowCount = rows,
                Margin = Padding.Empty, Padding = Padding.Empty, BackColor = Color.Transparent,
                RightToLeft = RightToLeft.No, GrowStyle = TableLayoutPanelGrowStyle.FixedSize };
            if (rows == 1) table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            if (columns == 1) table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            return table;
        }
        private static Label TextLabel(string value, float size, Color color, bool bold)
        {
            return new Label { Text = value, Dock = DockStyle.Fill, ForeColor = color,
                Font = new Font(UiFamily, size, bold ? FontStyle.Bold : FontStyle.Regular),
                TextAlign = ContentAlignment.MiddleRight, RightToLeft = RightToLeft.Yes,
                AutoEllipsis = true, Margin = Padding.Empty, BackColor = Color.Transparent };
        }
        private static Label Label(string value) { return TextLabel(value, 9.5F, Ink, false); }
        private static ActionButton Button(string text, int width)
        { return new ActionButton { Text = text, Width = width, Height = 38 }; }
        private static TextBox ReadBox()
        {
            return new TextBox { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill,
                ScrollBars = ScrollBars.Vertical, BackColor = Surface, ForeColor = Muted,
                BorderStyle = BorderStyle.None, RightToLeft = RightToLeft.Yes, Margin = new Padding(3), TabStop = false };
        }
        private static void StyleGrid(DataGridView grid)
        {
            grid.BackgroundColor = Surface; grid.BorderStyle = BorderStyle.None;
            grid.GridColor = Outline; grid.EnableHeadersVisualStyles = false;
            grid.RowHeadersVisible = false; grid.RightToLeft = RightToLeft.Yes;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.ColumnHeadersHeight = 40;
            grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            { BackColor = Field, ForeColor = Muted, SelectionBackColor = Field, SelectionForeColor = Ink,
                Font = new Font(UiFamily, 9F, FontStyle.Bold), Alignment = DataGridViewContentAlignment.MiddleRight,
                Padding = new Padding(8, 4, 8, 4), WrapMode = DataGridViewTriState.True };
            grid.DefaultCellStyle = new DataGridViewCellStyle
            { Font = new Font(UiFamily, 9.5F), BackColor = Surface, ForeColor = Ink, SelectionBackColor = Selected, SelectionForeColor = Ink,
                Padding = new Padding(9, 10, 9, 10), WrapMode = DataGridViewTriState.True,
                Alignment = DataGridViewContentAlignment.MiddleRight };
            grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(27, 39, 55);
            grid.RowTemplate.MinimumHeight = 48;
        }
        private static DataGridView Grid()
        {
            DataGridView grid = new DataGridView { Dock = DockStyle.Fill, AutoGenerateColumns = false,
                AllowUserToAddRows = false, AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false, MultiSelect = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells, Margin = Padding.Empty };
            StyleGrid(grid);
            grid.CellPainting += delegate(object sender, DataGridViewCellPaintingEventArgs e)
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0 || !(grid.Columns[e.ColumnIndex] is DataGridViewTextBoxColumn)) return;
                e.PaintBackground(e.ClipBounds, true);
                e.Paint(e.ClipBounds, DataGridViewPaintParts.Border);
                Rectangle area = Rectangle.Inflate(e.CellBounds, -7, -3);
                if (area.Width > 0 && area.Height > 0)
                {
                    bool selected = (e.State & DataGridViewElementStates.Selected) != 0;
                    TextRenderer.DrawText(e.Graphics, Convert.ToString(e.FormattedValue), e.CellStyle.Font ?? grid.Font, area,
                        selected ? e.CellStyle.SelectionForeColor : e.CellStyle.ForeColor,
                        TextFormatFlags.WordBreak | TextFormatFlags.Right | TextFormatFlags.RightToLeft | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }
                e.Handled = true;
            };
            return grid;
        }
        private static Panel Card(int padding)
        { return new RoundedPanel { Dock = DockStyle.Fill, Padding = new Padding(padding), Margin = Padding.Empty }; }
        private Panel Page()
        { return new Panel { Dock = DockStyle.Fill, BackColor = Canvas, Visible = false, Margin = Padding.Empty }; }

        private void BuildUi()
        {
            TableLayoutPanel shell = Table(2, 1);
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 202));

            Controls.Add(shell);
            Panel main = new Panel { Dock = DockStyle.Fill, Padding = new Padding(22, 12, 22, 10), BackColor = Canvas };
            TableLayoutPanel mainLayout = Table(1, 3);

            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            main.Controls.Add(mainLayout); shell.Controls.Add(main, 0, 0);
            TableLayoutPanel header = Table(2, 1);
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 245));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Panel badge = Card(10); badge.Margin = new Padding(0, 10, 12, 17);
            status = TextLabel("در حال آماده‌سازی…", 9F, Muted, false);
            status.Cursor = Cursors.Hand; status.Click += delegate { ShowPage(2); };
            badge.Controls.Add(status); header.Controls.Add(badge, 0, 0);
            TableLayoutPanel titles = Table(1, 2);
            titles.RowStyles.Add(new RowStyle(SizeType.Absolute, 37));
            titles.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            heading = TextLabel("بررسی اثر تغییر", 19F, Ink, true);
            subtitle = TextLabel("تغییر را بنویس؛ بخش‌های نیازمند بررسی را ببین.", 9.5F, Muted, false);
            titles.Controls.Add(heading, 0, 0); titles.Controls.Add(subtitle, 0, 1);
            header.Controls.Add(titles, 1, 0); mainLayout.Controls.Add(header, 0, 0);
            contentHost = new Panel { Dock = DockStyle.Fill, BackColor = Canvas };
            mainLayout.Controls.Add(contentHost, 0, 1);
            footer = TextLabel("هشدارها از وابستگی‌هایی می‌آیند که خودت ثبت کرده‌ای.", 8.5F, Muted, false);
            mainLayout.Controls.Add(footer, 0, 2);
            Panel checkPage = Page(); managePage = Page(); settingsPage = Page(); Panel helpPage = Page();
            pages.AddRange(new[] { checkPage, managePage, settingsPage, helpPage });
            foreach (Panel page in pages) contentHost.Controls.Add(page);
            BuildCheckPage(checkPage); BuildManagePage(); BuildSettingsPage(); BuildHelpPage(helpPage);
            shell.Controls.Add(BuildSidebar(), 1, 0);
        }
        private Control BuildSidebar()
        {
            Panel sidebar = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(18, 27, 40), Padding = new Padding(14, 24, 14, 16) };
            TableLayoutPanel layout = Table(1, 9);
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
            for (int i = 0; i < 4; i++) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 51));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            Label brand = TextLabel("سینتون", 27F, Accent, true);
            layout.Controls.Add(brand, 0, 0);
            layout.Controls.Add(TextLabel("یادآور اثر تغییرات", 9.5F, Muted, false), 0, 1);
            string[] labels = { "بررسی تغییر", "موضوع‌ها و هشدارها", "تنظیمات بررسی", "راهنمای استفاده" };
            for (int index = 0; index < labels.Length; index++)
            {
                int pageIndex = index;
                ActionButton nav = Button(labels[index], 172); nav.Dock = DockStyle.Fill;
                nav.Margin = new Padding(0, 3, 0, 3); nav.Navigation = true;
                nav.Click += delegate { ShowPage(pageIndex); };
                navButtons.Add(nav); layout.Controls.Add(nav, 0, index + 2);
            }
            topicCounter = TextLabel("", 9F, Muted, false); layout.Controls.Add(topicCounter, 0, 7);
            layout.Controls.Add(TextLabel("پردازش روی همین دستگاه", 8.5F, Muted, false), 0, 8);
            sidebar.Controls.Add(layout); return sidebar;
        }
        private void ShowPage(int index)
        {
            currentPage = index;
            for (int i = 0; i < pages.Count; i++)
            { pages[i].Visible = i == index; if (i < navButtons.Count) { navButtons[i].Selected = i == index; navButtons[i].Invalidate(); } }
            pages[index].BringToFront();
            string[] names = { "بررسی اثر تغییر", "موضوع‌ها و هشدارها", "تنظیمات بررسی", "راهنمای استفاده" };
            string[] descriptions = { "تغییر را بنویس؛ بخش‌های نیازمند بررسی را ببین.",
                "برای هر بخش، عبارت‌های مرتبط و هشدارهای خودت را تعریف کن.",
                "روش تشخیص و حساسیت نتیجه را متناسب با پروژه‌ات تنظیم کن.",
                "از تعریف وابستگی تا یک چک‌لیست قابل پیگیری." };
            heading.Text = names[index]; subtitle.Text = descriptions[index];
        }
        private void BuildCheckPage(Panel page)
        {
            TableLayoutPanel layout = Table(1, 4);
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 205));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 80));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            page.Controls.Add(layout);
            Panel inputCard = Card(16); inputCard.Margin = new Padding(0, 0, 0, 10);
            TableLayoutPanel inputLayout = Table(1, 3);
            inputLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            inputLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            inputLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 49));
            inputLayout.Controls.Add(TextLabel("۱. چه چیزی را تغییر داده‌ای؟", 11F, Ink, true), 0, 0);
            Panel inputBorder = new Panel { Dock = DockStyle.Fill, BackColor = Field, Padding = new Padding(12, 9, 12, 9), Margin = Padding.Empty };
            inputBox = new TextBox { Multiline = true, Dock = DockStyle.Fill, BorderStyle = BorderStyle.None,
                BackColor = Field, ForeColor = Ink, MaxLength = 12000, ScrollBars = ScrollBars.Vertical,
                AcceptsReturn = true, RightToLeft = RightToLeft.Yes, Font = new Font(UiFamily, 10.5F), AccessibleName = "توضیح تغییر" };
            inputHint = TextLabel("مثلاً: امکان انتخاب چند بُعد برای هر ردیف سند را اضافه کردم.\nهر تغییر را در یک خط جدا بنویس.", 9.5F, Muted, false);
            inputHint.BackColor = Field; inputHint.TextAlign = ContentAlignment.TopRight;
            inputHint.Cursor = Cursors.IBeam;
            inputHint.Click += delegate { inputBox.Focus(); };
            inputBox.Enter += delegate { inputHint.Visible = false; };
            inputBox.Leave += delegate { inputHint.Visible = inputBox.TextLength == 0; };
            inputBox.TextChanged += delegate
            {
                inputHint.Visible = inputBox.TextLength == 0 && !inputBox.Focused;
                if (characterCount != null) characterCount.Text = Fa(inputBox.TextLength) + " / ۱۲٬۰۰۰ نویسه  •  Ctrl + Enter";
                if (analyzeButton != null) analyzeButton.Enabled = !busy && inputBox.Text.Trim().Length > 0;
                if (sampleButton != null) sampleButton.Enabled = !busy && inputBox.TextLength == 0;
                MarkStale();
            };
            inputBorder.Controls.Add(inputBox); inputBorder.Controls.Add(inputHint); inputHint.BringToFront();
            inputLayout.Controls.Add(inputBorder, 0, 1);
            TableLayoutPanel commands = Table(3, 1);
            commands.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            commands.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 124));
            commands.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 180));
            characterCount = TextLabel("۰ / ۱۲٬۰۰۰ نویسه  •  Ctrl + Enter", 8.5F, Muted, false);
            characterCount.TextAlign = ContentAlignment.MiddleLeft; commands.Controls.Add(characterCount, 0, 0);
            sampleButton = Button("متن نمونه", 118); sampleButton.Dock = DockStyle.Fill; sampleButton.Margin = new Padding(0, 8, 8, 0);
            sampleButton.Click += delegate { inputBox.Text = "امروز امکان انتخاب چند بُعد برای هر ردیف سند رو اضافه کردم."; inputBox.Focus(); inputBox.SelectionStart = inputBox.TextLength; };
            analyzeButton = Button("بررسی اثر تغییر", 180); analyzeButton.Primary = true;
            analyzeButton.Dock = DockStyle.Fill; analyzeButton.Margin = new Padding(0, 8, 0, 0); analyzeButton.Enabled = false;
            analyzeButton.Click += async delegate { await Analyze(); };
            commands.Controls.Add(sampleButton, 1, 0); commands.Controls.Add(analyzeButton, 2, 0);
            inputLayout.Controls.Add(commands, 0, 2); inputCard.Controls.Add(inputLayout); layout.Controls.Add(inputCard, 0, 0);
            TableLayoutPanel stats = Table(3, 1);
            for (int i = 0; i < 3; i++) stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.333F));
            stats.Controls.Add(StatCard("بررسی شده", Accent, out completedCount), 0, 0);
            stats.Controls.Add(StatCard("نیازمند بررسی", Amber, out pendingCount), 1, 0);
            stats.Controls.Add(StatCard("موضوع مرتبط", Color.FromArgb(176, 166, 255), out topicsCount), 2, 0);
            layout.Controls.Add(stats, 0, 1);
            resultLabel = ReadBox(); resultLabel.BackColor = Canvas; resultLabel.ForeColor = Muted;
            resultLabel.Text = "برای شروع، توضیح تغییر را بنویس و دکمهٔ «بررسی اثر تغییر» را بزن.";
            resultLabel.Margin = new Padding(2, 7, 2, 7); layout.Controls.Add(resultLabel, 0, 2);
            Panel results = Card(12);
            TableLayoutPanel resultLayout = Table(1, 3);
            resultLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
            resultLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            resultLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 5));
            TableLayoutPanel resultHeader = Table(3, 1);
            resultHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 156));
            resultHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            resultHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 315));
            reportButton = Button("ذخیرهٔ چک‌لیست", 150); reportButton.Dock = DockStyle.Fill;
            reportButton.Margin = new Padding(0, 0, 4, 6); reportButton.Enabled = false;
            reportButton.Click += delegate { SaveReport(); }; resultHeader.Controls.Add(reportButton, 0, 0);
            TableLayoutPanel segments = Table(2, 1);
            segments.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45)); segments.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
            reasonsTab = Button("دلیل هشدارها", 135); warningsTab = Button("۲. چک‌لیست بررسی", 174);
            reasonsTab.Dock = warningsTab.Dock = DockStyle.Fill;
            reasonsTab.Margin = new Padding(0, 0, 6, 6); warningsTab.Margin = new Padding(0, 0, 0, 6);
            reasonsTab.Click += delegate { ShowResultView(false); }; warningsTab.Click += delegate { ShowResultView(true); };
            segments.Controls.Add(reasonsTab, 0, 0); segments.Controls.Add(warningsTab, 1, 0);
            resultHeader.Controls.Add(segments, 2, 0); resultLayout.Controls.Add(resultHeader, 0, 0);
            Panel resultHost = new Panel { Dock = DockStyle.Fill, BackColor = Surface };
            warningsView = new Panel { Dock = DockStyle.Fill, BackColor = Surface };
            reasonsView = new Panel { Dock = DockStyle.Fill, BackColor = Surface, Visible = false };
            BuildWarningGrid(); warningsView.Controls.Add(warningGrid);
            warningsEmpty = EmptyLabel("هنوز بررسی انجام نشده است", "بعد از بررسی متن، هشدارهای مرتبط اینجا نمایش داده می‌شوند.");
            warningsView.Controls.Add(warningsEmpty); warningsEmpty.BringToFront();
            TableLayoutPanel reasonLayout = Table(1, 2);
            reasonLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 65)); reasonLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 35));
            matchGrid = Grid(); matchGrid.ReadOnly = true;
            matchGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "موضوع", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 35, MinimumWidth = 110 });
            matchGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "روش تشخیص", Width = 135 });
            matchGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "شباهت", Width = 75, ToolTipText = "این امتیاز احتمال خرابی یا درصد اطمینان نیست." });
            matchGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "شاهد از متن", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 65, MinimumWidth = 130 });
            matchGrid.SelectionChanged += delegate { ShowEvidence(); };
            reasonLayout.Controls.Add(matchGrid, 0, 0);
            matchDetails = ReadBox(); matchDetails.BackColor = Field; matchDetails.Margin = new Padding(0, 8, 0, 0);
            reasonLayout.Controls.Add(matchDetails, 0, 1); reasonsView.Controls.Add(reasonLayout);
            reasonsEmpty = EmptyLabel("موضوعی برای نمایش وجود ندارد", "پس از بررسی، این بخش نشان می‌دهد هر موضوع چرا انتخاب شده است.");
            reasonsView.Controls.Add(reasonsEmpty); reasonsEmpty.BringToFront();
            resultHost.Controls.Add(reasonsView); resultHost.Controls.Add(warningsView);
            resultLayout.Controls.Add(resultHost, 0, 1);
            completionLine = new ProgressLine { Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 0) };
            resultLayout.Controls.Add(completionLine, 0, 2); results.Controls.Add(resultLayout); layout.Controls.Add(results, 0, 3);
            ShowResultView(true);
        }
        private static Control StatCard(string title, Color color, out Label number)
        {
            Panel card = Card(10); card.Margin = new Padding(4, 0, 4, 8);
            TableLayoutPanel body = Table(2, 1);
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 70)); body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            number = TextLabel("—", 24F, color, true); number.TextAlign = ContentAlignment.MiddleCenter;
            body.Controls.Add(number, 0, 0); body.Controls.Add(TextLabel(title, 10F, Muted, false), 1, 0);
            card.Controls.Add(body); return card;
        }
        private static Label EmptyLabel(string title, string description)
        {
            Label label = TextLabel(title + "\n\n" + description, 10F, Muted, false);
            label.TextAlign = ContentAlignment.MiddleCenter; label.BackColor = Surface;
            label.Padding = new Padding(20); return label;
        }
        private void ShowResultView(bool warnings)
        {
            warningsView.Visible = warnings; reasonsView.Visible = !warnings;
            warningsTab.Selected = warnings; reasonsTab.Selected = !warnings;
            warningsTab.Invalidate(); reasonsTab.Invalidate();
        }
        private void BuildWarningGrid()
        {
            warningGrid = Grid();
            warningGrid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "done", HeaderText = "انجام شد", Width = 72 });
            warningGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "اهمیت", Width = 73, ReadOnly = true });
            warningGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "بخش", Width = 115, ReadOnly = true });
            warningGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "چه چیزی را بررسی کنم؟", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 70, MinimumWidth = 200, ReadOnly = true });
            warningGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "موضوع", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 30, MinimumWidth = 115, ReadOnly = true });
            warningGrid.CurrentCellDirtyStateChanged += delegate { if (warningGrid.IsCurrentCellDirty) warningGrid.CommitEdit(DataGridViewDataErrorContexts.Commit); };
            warningGrid.CellValueChanged += delegate { UpdateCount(); };
            warningGrid.CellPainting += PaintCheckCell;
            warningGrid.CellFormatting += delegate(object sender, DataGridViewCellFormattingEventArgs e)
            {
                if (e.RowIndex < 0) return;
                bool done = Convert.ToBoolean(warningGrid.Rows[e.RowIndex].Cells[0].Value);
                if (e.ColumnIndex == 1)
                {
                    string level = Convert.ToString(e.Value);
                    e.CellStyle.ForeColor = done ? Muted : level == "زیاد" ? Coral : level == "متوسط" ? Amber : Accent;
                    e.CellStyle.SelectionForeColor = e.CellStyle.ForeColor;
                }
                else if (e.ColumnIndex > 0) { e.CellStyle.ForeColor = done ? Muted : Ink; e.CellStyle.SelectionForeColor = e.CellStyle.ForeColor; }
            };
        }
        private void PaintCheckCell(object sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex != 0) return;
            e.PaintBackground(e.ClipBounds, true);
            float scale = e.Graphics.DpiX / 96F; int size = Math.Max(17, (int)(18 * scale));
            Rectangle box = new Rectangle(e.CellBounds.Left + (e.CellBounds.Width - size) / 2,
                e.CellBounds.Top + (e.CellBounds.Height - size) / 2, size, size);
            bool done = Convert.ToBoolean(e.Value);
            SmoothingMode old = e.Graphics.SmoothingMode; e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = Round(box, 4 * scale))
            using (Brush brush = new SolidBrush(done ? Accent : Field))
            using (Pen border = new Pen(done ? Accent : Muted, 1.3F * scale))
            { e.Graphics.FillPath(brush, path); e.Graphics.DrawPath(border, path); }
            if (done)
                using (Pen tick = new Pen(Canvas, 2F * scale))
                    e.Graphics.DrawLines(tick, new[] { new PointF(box.Left + size * .22F, box.Top + size * .51F),
                        new PointF(box.Left + size * .44F, box.Top + size * .72F), new PointF(box.Left + size * .80F, box.Top + size * .29F) });
            e.Graphics.SmoothingMode = old;
            e.Paint(e.ClipBounds, DataGridViewPaintParts.Border);
            e.Handled = true;
        }
        private void BuildManagePage()
        {
            TableLayoutPanel layout = Table(1, 3);
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
            managePage.Controls.Add(layout);
            FlowLayoutPanel commands = new FlowLayoutPanel { Dock = DockStyle.Fill, RightToLeft = RightToLeft.No,
                FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = Canvas };
            ActionButton add = Button("موضوع جدید", 135); add.Primary = true; add.Click += delegate { EditTopic(true); };
            ActionButton edit = Button("ویرایش موضوع", 130); edit.Click += delegate { EditTopic(false); };
            ActionButton remove = Button("حذف", 85); remove.Danger = true; remove.Click += delegate { RemoveTopic(); };
            reloadButton = Button("دریافت از سرور", 145);
            reloadButton.Click += async delegate { await RefreshShared(); };
            commands.Controls.AddRange(new Control[] { add, edit, remove, reloadButton }); layout.Controls.Add(commands, 0, 0);
            TableLayoutPanel columns = Table(2, 1);
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65)); columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
            Panel detailCard = Card(18); detailCard.Margin = new Padding(0, 0, 12, 0);
            topicDetails = ReadBox(); topicDetails.ForeColor = Ink; detailCard.Controls.Add(topicDetails);
            columns.Controls.Add(detailCard, 0, 0);
            Panel listCard = Card(12);
            TableLayoutPanel listBody = Table(1, 2);
            listBody.RowStyles.Add(new RowStyle(SizeType.Absolute, 34)); listBody.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            listBody.Controls.Add(TextLabel("موضوع‌های تعریف‌شده", 10F, Ink, true), 0, 0);
            topicList = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, BackColor = Surface,
                ForeColor = Ink, BorderStyle = BorderStyle.None, RightToLeft = RightToLeft.Yes,
                DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 50 };
            topicList.DrawItem += DrawTopic;
            topicList.SelectedIndexChanged += delegate { ShowTopic(); };
            topicList.DoubleClick += delegate { EditTopic(false); };
            listBody.Controls.Add(topicList, 0, 1); listCard.Controls.Add(listBody);
            columns.Controls.Add(listCard, 1, 0); layout.Controls.Add(columns, 0, 1);
            FlowLayoutPanel fileButtons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft,
                RightToLeft = RightToLeft.No, Padding = new Padding(0, 10, 0, 0), WrapContents = false };
            ActionButton export = Button("گرفتن پشتیبان", 135); export.Click += delegate { ExportCatalog(); };
            ActionButton import = Button("بازیابی پشتیبان", 135); import.Click += delegate { ImportCatalog(); };
            ActionButton folder = Button("پوشهٔ اطلاعات", 135);
            folder.Click += delegate { try { Process.Start("explorer.exe", "\"" + store.DirectoryPath + "\""); } catch (Exception ex) { MessageBox.Show(this, ex.Message); } };
            fileButtons.Controls.AddRange(new Control[] { export, import, folder }); layout.Controls.Add(fileButtons, 0, 2);
        }
        private void DrawTopic(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            Topic topic = topicList.Items[e.Index] as Topic; if (topic == null) return;
            bool selected = (e.State & DrawItemState.Selected) != 0;
            using (Brush background = new SolidBrush(selected ? Selected : Surface)) e.Graphics.FillRectangle(background, e.Bounds);
            Rectangle text = Rectangle.Inflate(e.Bounds, -10, -5);
            TextRenderer.DrawText(e.Graphics, topic.ToString(), topicList.Font, text, selected ? Accent : topic.enabled ? Ink : Muted,
                TextFormatFlags.Right | TextFormatFlags.RightToLeft | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if ((e.State & DrawItemState.Focus) != 0) e.DrawFocusRectangle();
        }
        private void BuildSettingsPage()
        {
            settingsPage.AutoScroll = true;
            storageButton = Button("محل ذخیره", 440);
            storageButton.Dock = DockStyle.Top; storageButton.Height = 54;
            storageButton.Click += delegate { ChooseStorage(); };
            Panel card = Card(22); card.Dock = DockStyle.Top; card.Height = 470;
            TableLayoutPanel body = Table(1, 8);
            float[] heights = { 38, 48, 46, 60, 53, 38, 90, 45 };
            foreach (float height in heights) body.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            body.Controls.Add(TextLabel("روش تشخیص متن", 12F, Ink, true), 0, 0);
            semanticBox = new CheckBox { Text = "تشخیص مفهومی در کنار عبارت‌های مستقیم فعال باشد", Checked = true,
                Dock = DockStyle.Fill, RightToLeft = RightToLeft.Yes, ForeColor = Ink, FlatStyle = FlatStyle.Flat,
                CheckAlign = ContentAlignment.MiddleRight, TextAlign = ContentAlignment.MiddleRight };
            semanticBox.CheckedChanged += delegate { MarkStale(); }; body.Controls.Add(semanticBox, 0, 1);
            TableLayoutPanel thresholdRow = Table(2, 1);
            thresholdRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            thresholdRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            thresholdBox = new NumericUpDown { Minimum = .50M, Maximum = .99M, DecimalPlaces = 2, Increment = .01M,
                Value = (decimal)catalog.threshold, Width = 105, Anchor = AnchorStyles.Left,
                BackColor = Field, ForeColor = Ink, BorderStyle = BorderStyle.FixedSingle,
                TextAlign = HorizontalAlignment.Center, Font = new Font(UiFamily, 13F) };
            thresholdBox.ValueChanged += delegate { MarkStale(); };
            thresholdRow.Controls.Add(thresholdBox, 0, 0);
            thresholdRow.Controls.Add(TextLabel("حداقل شباهت برای نمایش موضوع", 10F, Ink, true), 1, 0);
            body.Controls.Add(thresholdRow, 0, 2);
            Label explanation = TextLabel("عدد کمتر: موضوع‌های بیشتری پیشنهاد می‌شوند.\nعدد بیشتر: تطبیق سخت‌گیرانه‌تر می‌شود. مقدار شروع پیشنهادی: ۰٫۹۲", 9.5F, Muted, false);
            body.Controls.Add(explanation, 0, 3);
            FlowLayoutPanel settingsActions = new FlowLayoutPanel { Dock = DockStyle.Fill, RightToLeft = RightToLeft.No,
                FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
            ActionButton save = Button("ذخیرهٔ آستانه", 150); save.Primary = true;
            save.Click += delegate
            {
                try { Catalog updated = Json.Clone(catalog); updated.threshold = (double)thresholdBox.Value; if (!SaveCatalog(updated)) return; catalog = updated;
                    footer.Text = "آستانهٔ شباهت ذخیره شد؛ در بررسی بعدی استفاده می‌شود."; }
                catch (Exception ex) { MessageBox.Show(this, "ذخیره انجام نشد: " + ex.Message); }
            };
            var update = Button("بررسی آپدیت", 140); update.Click += delegate { using(var dialog=new ReleaseUpdate()) dialog.ShowDialog(this); };
            settingsActions.Controls.Add(update); settingsActions.Controls.Add(save); body.Controls.Add(settingsActions, 0, 4);
            body.Controls.Add(TextLabel("وضعیت موتور بررسی", 12F, Ink, true), 0, 5);
            modelDetails = ReadBox(); modelDetails.BackColor = Field;
            modelDetails.Text = "در حال آماده‌سازی مدل…"; body.Controls.Add(modelDetails, 0, 6);
            refreshButton = Button("بررسی دوبارهٔ وضعیت", 180); refreshButton.Anchor = AnchorStyles.Right;
            refreshButton.Click += async delegate { await CheckStatus(); }; body.Controls.Add(refreshButton, 0, 7);
            card.Controls.Add(body); settingsPage.Controls.Add(card); settingsPage.Controls.Add(storageButton); storageButton.BringToFront();
            settingsPage.Controls.SetChildIndex(storageButton, settingsPage.Controls.Count - 1);
        }
        private void BuildHelpPage(Panel page)
        {
            Panel card = Card(24);
            TextBox help = ReadBox(); help.ForeColor = Ink;
            help.Text = String.Join(Environment.NewLine + Environment.NewLine, new[] {
                "۱. وابستگی‌ها را تعریف کن\r\nدر «موضوع‌ها و هشدارها»، برای هر بخش نرم‌افزار یک موضوع بساز. چند عبارت مستقیم، چند جملهٔ نمونه و هشدارهای دستی همان بخش را وارد کن.",
                "۲. تغییر را توضیح بده\r\nبه «بررسی تغییر» برو. بنویس چه چیزی عوض شده است. هر تغییر را ترجیحاً در یک خط جدا وارد کن. نام جدول و متد را هم می‌توانی بنویسی.",
                "۳. چک‌لیست را مرور کن\r\nپس از بررسی متن، هشدارها در جدول ظاهر می‌شوند. هر مورد را واقعاً بررسی کن و سپس ستون «انجام شد» را تیک بزن. شمارنده‌ها نشان می‌دهند چند مورد باقی مانده است.",
                "۴. دلیل یک هشدار را ببین\r\nدر نمای «دلیل هشدارها»، موضوع تشخیص‌داده‌شده، عبارت شاهد و جملهٔ نمونهٔ مرتبط را می‌بینی. امتیاز شباهت، احتمال خرابی یا درصد اطمینان نیست.",
                "۵. نتیجه را نگه دار\r\nبا «ذخیرهٔ چک‌لیست»، متن بررسی‌شده و وضعیت تیک‌ها در فایل ذخیره می‌شوند. تیک‌ها با بررسی جدید یا بستن برنامه پاک می‌شوند؛ تاریخچهٔ خودکار ندارد.",
                "اگر هشدار مرتبط جا افتاد\r\nاول جمله‌های نمونه و عبارت‌های موضوع را کامل‌تر کن. سپس در تنظیمات بررسی، آستانه را کمی کاهش بده. برای هشدارهای نامرتبط، نمونه‌ها را دقیق‌تر کن یا آستانه را کمی بالا ببر.",
                "جمله‌های منفی و مبهم\r\nبرای جمله‌ای مثل «تفصیلی را تغییر ندادم»، علامت بازبینی نفی نمایش داده می‌شود. مدل همیشه دامنهٔ نفی را درست تشخیص نمی‌دهد؛ متن شاهد را بخوان.",
                "اطلاعات و پشتیبان\r\nدر حالت شخصی اطلاعات در فایل topics.json در پوشهٔ اطلاعات کاربر هستند. در حالت مشترک موضوع‌ها و هشدارها در SQL Server نگهداری می‌شوند. برای دیدن ویرایش‌های همکار، «دریافت از سرور» را بزن. هر بررسی تازه هم آخرین اطلاعات را می‌خواند. از «گرفتن پشتیبان» و «بازیابی پشتیبان» برای انتقالشان استفاده کن.",
                "این برنامه چه چیزی را بررسی می‌کند؟\r\nهشدارها فقط از وابستگی‌های ثبت‌شدهٔ خودت می‌آیند. برنامه سورس یا دیتابیس را اسکن نمی‌کند. نبود هشدار به معنی بی‌خطر بودن تغییر نیست.",
                "مدل در دسترس نیست؟\r\nSetup.bat را اجرا کن، سپس برنامه را ببند و باز کن. جزئیات فنی در «تنظیمات بررسی» نمایش داده می‌شوند. پس از نصب اولیه، متن‌ها روی همین دستگاه پردازش می‌شوند."
            });
            card.Controls.Add(help); page.Controls.Add(card);
        }
        private void UpdateStorageLabels()
        {
            storageButton.Text = "محل ذخیره: " + store.Profile.Summary + "    |    تغییر…";
            reloadButton.Visible = store.Profile.IsShared;
            Text = "سینتون | یادآور اثر تغییرات | " + store.Profile.Summary;
        }
        private void ChooseStorage()
        {
            if (busy) return;
            using (var dialog = new StorageDialog(store, Path.Combine(root, "seed_topics.json")))
            {
                ApplyDialogTheme(dialog);
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                store = dialog.NewStore; catalog = dialog.NewCatalog;
                lastResult = null; reportButton.Enabled = false;
                warningGrid.Rows.Clear(); matchGrid.Rows.Clear(); matchDetails.Clear();
                warningsEmpty.Text = "برای این محل ذخیره، متن را بررسی کن.";
                warningsEmpty.Visible = reasonsEmpty.Visible = true;
                topicsCount.Text = pendingCount.Text = completedCount.Text = "—";
                completionLine.Fraction = 0; completionLine.Invalidate();
                thresholdBox.Value = (decimal)catalog.threshold; RefreshTopics(); UpdateStorageLabels();
                ShowResultView(true); resultLabel.Text = "محل ذخیره تغییر کرد. متن را بررسی کن.";
                footer.Text = "محل فعال: " + store.Profile.Summary;
            }
        }
        private async Task RefreshShared()
        {
            if (busy || !store.Profile.IsShared) return;
            SetBusy(true);
            try
            {
                var selected = topicList.SelectedItem as Topic;
                Catalog fresh = await Task.Run(() => store.Load(Path.Combine(root, "seed_topics.json")));
                if (IsDisposed) return;
                catalog = fresh; thresholdBox.Value = (decimal)fresh.threshold;
                RefreshTopics(selected == null ? null : selected.id); MarkStale();
                footer.Text = "آخرین اطلاعات از سرور دریافت شد.";
            }
            catch (Exception ex) { if (!IsDisposed) MessageBox.Show(this, ex.Message, "دریافت از سرور"); }
            finally { if (!IsDisposed) SetBusy(false); }
        }
        private bool SaveCatalog(Catalog candidate)
        {
            try { store.Save(candidate); return true; }
            catch (CatalogConflict conflict)
            {
                if (MessageBox.Show(this, conflict.Message + "\n\nیک کپی JSON از پیشنهاد ذخیره‌نشدهٔ تو نگه داشته شود؟",
                    "هم‌زمانی ویرایش", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                    using (var dialog = new SaveFileDialog { Filter = "JSON (*.json)|*.json", FileName = "SyntunChangeGuard-unsaved.json" })
                        if (dialog.ShowDialog(this) == DialogResult.OK)
                            File.WriteAllText(dialog.FileName, Json.Write(candidate), new UTF8Encoding(false));
                return false;
            }
        }
        private void SetBusy(bool value)
        {
            busy = value; analyzeButton.Enabled = !value && inputBox.Text.Trim().Length > 0;
            analyzeButton.Text = value ? "در حال بررسی…" : "بررسی اثر تغییر";
            refreshButton.Enabled = !value; inputBox.ReadOnly = value;
            sampleButton.Enabled = !value && inputBox.TextLength == 0;
            semanticBox.Enabled = !value; thresholdBox.Enabled = !value;
            managePage.Enabled = !value; settingsPage.Enabled = !value;
            reportButton.Enabled = !value && lastResult != null;
            UseWaitCursor = value;
        }
        private async Task CheckStatus()
        {
            if (busy) return;
            SetBusy(true); status.Text = "در حال آماده‌سازی…"; status.ForeColor = Muted;
            try
            {
                AnalysisResult result = await worker.RequestAsync(new { op = "status" });
                if (IsDisposed) return;
                bool semantic = result.mode == "semantic";
                status.Text = semantic ? "●  تشخیص مفهومی آماده است" : "●  فقط تشخیص مستقیم";
                status.ForeColor = semantic ? Accent : Amber;
                modelDetails.Text = semantic ? "مدل آماده است. متن‌ها روی همین دستگاه بررسی می‌شوند."
                    : "مدل مفهومی آماده نیست. Setup.bat را اجرا کن و سپس برنامه را ببند و باز کن.";
                if (!String.IsNullOrEmpty(result.model_error)) modelDetails.AppendText(Environment.NewLine + result.model_error);
                tips.SetToolTip(status, modelDetails.Text + "\nبرای جزئیات کلیک کن.");
            }
            catch (Exception ex)
            {
                if (!IsDisposed) { status.Text = "●  موتور بررسی آماده نیست"; status.ForeColor = Coral;
                    modelDetails.Text = ex.Message; tips.SetToolTip(status, ex.Message); }
            }
            finally { if (!IsDisposed) SetBusy(false); }
        }
        private async Task Analyze()
        {
            if (busy) return;
            if (String.IsNullOrWhiteSpace(inputBox.Text)) { inputBox.Focus(); return; }
            SetBusy(true); resultLabel.ForeColor = Muted;
            resultLabel.Text = "در حال پیدا کردن موضوع‌های مرتبط و آماده‌سازی چک‌لیست…";
            try
            {
                if (store.Profile.IsShared)
                {
                    bool customThreshold = Math.Abs(catalog.threshold - (double)thresholdBox.Value) > .00001;
                    Catalog newest = await Task.Run(() => store.Load(Path.Combine(root, "seed_topics.json")));
                    if (IsDisposed) return;
                    catalog = newest; RefreshTopics();
                    if (!customThreshold) thresholdBox.Value = (decimal)newest.threshold;
                }
                else if (Math.Abs(catalog.threshold - (double)thresholdBox.Value) > .00001)
                { Catalog updated = Json.Clone(catalog); updated.threshold = (double)thresholdBox.Value; if (!SaveCatalog(updated)) return; catalog = updated; }
                string text = inputBox.Text;
                AnalysisResult result = await worker.RequestAsync(new { op = "analyze", text = text,
                    topics = catalog.topics, threshold = (double)thresholdBox.Value, semantic = semanticBox.Checked });
                if (IsDisposed) return;
                lastResult = result; lastText = text; lastTime = DateTime.Now;
                matchGrid.Rows.Clear(); warningGrid.Rows.Clear(); matchDetails.Clear();
                foreach (TopicMatch match in result.matches)
                {
                    string kind = match.kind == "direct" ? "عبارت مستقیم" : "شباهت مفهومی";
                    if (match.uncertain) kind += " / بازبینی نفی";
                    int row = matchGrid.Rows.Add(match.name, kind,
                        match.score.HasValue ? match.score.Value.ToString("0.000", CultureInfo.InvariantCulture) : "—", match.evidence);
                    matchGrid.Rows[row].Tag = match;
                    if (match.uncertain) { matchGrid.Rows[row].DefaultCellStyle.BackColor = Color.FromArgb(58, 48, 34);
                        matchGrid.Rows[row].DefaultCellStyle.ForeColor = Amber; }
                }
                foreach (ResultWarning warning in result.warnings)
                {
                    int row = warningGrid.Rows.Add(false, warning.severity, warning.area, warning.text,
                        String.Join("، ", warning.topics) + (warning.uncertain ? " — بازبینی نفی" : ""));
                    warningGrid.Rows[row].Tag = warning;
                }
                topicsCount.Text = Fa(result.matches.Count);
                warningsEmpty.Visible = result.warnings.Count == 0;
                warningsEmpty.Text = result.matches.Count > 0 ? "برای موضوع‌های پیدا‌شده، هشدار دستی ثبت نشده است.\n\nدر «موضوع‌ها و هشدارها» چک‌لیست این موضوع‌ها را کامل کن."
                    : "هشدار مرتبطی پیدا نشد.\n\nاین نتیجه به معنی بی‌خطر بودن تغییر نیست.";
                reasonsEmpty.Visible = result.matches.Count == 0;
                resultLabel.Text = result.warnings.Count > 0 ? "چک‌لیست آماده است. هر مورد را بررسی کن و تیک بزن. " : "بررسی پایان یافت. ";
                resultLabel.Text += String.Join(" ", result.notices);
                resultLabel.ForeColor = result.notices.Count > 0 ? Amber : Muted;
                status.Text = result.mode == "semantic" ? "●  بررسی مفهومی و مستقیم" : "●  این بررسی فقط مستقیم است";
                status.ForeColor = result.mode == "semantic" ? Accent : Amber;
                if (!String.IsNullOrEmpty(result.model_error)) modelDetails.Text = result.model_error;
                matchGrid.ClearSelection();
                if (matchGrid.Rows.Count > 0) { matchGrid.CurrentCell = matchGrid.Rows[0].Cells[0]; matchGrid.Rows[0].Selected = true; }
                ShowResultView(true); ShowEvidence(); UpdateCount();
            }
            catch (Exception ex)
            {
                if (!IsDisposed) { resultLabel.ForeColor = Coral;
                    resultLabel.Text = "بررسی انجام نشد. نتایج موجود متعلق به بررسی قبلی‌اند. " + ex.Message;
                    MessageBox.Show(this, ex.Message, "خطای بررسی", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            }
            finally { if (!IsDisposed) SetBusy(false); }
        }
        private void ShowEvidence()
        {
            if (matchDetails == null || matchGrid.CurrentRow == null) return;
            TopicMatch match = matchGrid.CurrentRow.Tag as TopicMatch; if (match == null) return;
            matchDetails.Text = "موضوع: " + match.name + Environment.NewLine + "شاهد از متن: " + match.evidence + Environment.NewLine +
                "نمونهٔ مرتبط: " + match.example + (match.uncertain ? Environment.NewLine + "نشانهٔ نفی یا ابهام دیده شد؛ ارتباط را دستی بررسی کن." : "");
        }
        private void UpdateCount()
        {
            if (warningGrid == null || footer == null || lastResult == null) return;
            int done = warningGrid.Rows.Cast<DataGridViewRow>().Count(r => Convert.ToBoolean(r.Cells[0].Value));
            int total = warningGrid.Rows.Count;
            completedCount.Text = Fa(done); pendingCount.Text = Fa(total - done);
            completionLine.Fraction = total == 0 ? 0 : (double)done / total; completionLine.Invalidate();
            footer.Text = total > 0 ? Fa(done) + " از " + Fa(total) + " مورد بررسی شده است. برای نگه‌داشتن تیک‌ها، چک‌لیست را ذخیره کن."
                : "هشدارها از وابستگی‌هایی می‌آیند که خودت ثبت کرده‌ای.";
            warningGrid.Invalidate();
        }
        private void MarkStale()
        {
            if (lastResult != null && resultLabel != null)
            { resultLabel.ForeColor = Amber; resultLabel.Text = "متن یا تنظیمات تغییر کرده است. چک‌لیست زیر مربوط به بررسی قبلی است؛ دوباره «بررسی اثر تغییر» را بزن."; }
        }
        private static string Fa(int value)
        { string text = value.ToString(CultureInfo.InvariantCulture); for (int i = 0; i < 10; i++) text = text.Replace((char)('0' + i), (char)('۰' + i)); return text; }
        private void RefreshTopics(string selectId = null)
        {
            topicList.BeginUpdate(); topicList.Items.Clear();
            foreach (Topic topic in catalog.topics) topicList.Items.Add(topic);
            if (selectId != null)
                foreach (Topic topic in topicList.Items) if (topic.id == selectId) { topicList.SelectedItem = topic; break; }
            if (topicList.SelectedIndex < 0 && topicList.Items.Count > 0) topicList.SelectedIndex = 0;
            if (topicList.Items.Count == 0) topicDetails.Text = "هنوز موضوعی تعریف نکرده‌ای.\r\n\r\nبا «موضوع جدید»، اولین موضوع و هشدارهایش را بساز.";
            topicList.EndUpdate();
            if (topicCounter != null) topicCounter.Text = Fa(catalog.topics.Count(t => t.enabled)) + " موضوع فعال\n" + Fa(catalog.topics.Count) + " موضوع ثبت‌شده";
        }
        private void ShowTopic()
        {
            Topic topic = topicList.SelectedItem as Topic; if (topic == null) return;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(topic.name); sb.AppendLine(topic.enabled ? "فعال در بررسی‌ها" : "غیرفعال");
            sb.AppendLine(); sb.AppendLine("هشدارهایی که نمایش داده می‌شوند"); sb.AppendLine();
            if (topic.warnings.Count == 0) sb.AppendLine("هنوز هشداری ثبت نشده است.");
            foreach (WarningRule warning in topic.warnings) sb.AppendLine("• [" + warning.severity + "] " + warning.area + " — " + warning.text + Environment.NewLine);
            sb.AppendLine(); sb.AppendLine("عبارت‌های مستقیم");
            sb.AppendLine(String.Join("، ", topic.aliases));
            sb.AppendLine(); sb.AppendLine("جمله‌های نمونه برای تشخیص مفهومی");
            foreach (string example in topic.examples) sb.AppendLine("• " + example);
            topicDetails.Text = sb.ToString();
        }

        private void EditTopic(bool create)
        {
            Topic selected = create ? new Topic() : topicList.SelectedItem as Topic; if (selected == null) return;
            using (TopicEditor editor = new TopicEditor(selected))
            {
                ApplyDialogTheme(editor);
                if (editor.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    Catalog updated = Json.Clone(catalog);
                    if (create) updated.topics.Add(editor.Value);
                    else updated.topics[updated.topics.FindIndex(t => t.id == selected.id)] = editor.Value;
                    if (!SaveCatalog(updated)) return; catalog = updated; RefreshTopics(editor.Value.id); MarkStale();
                }
                catch (Exception ex) { MessageBox.Show(this, "موضوع ذخیره نشد: " + ex.Message); }
            }
        }
        private void RemoveTopic()
        {
            Topic topic = topicList.SelectedItem as Topic; if (topic == null) return;
            if (MessageBox.Show(this, "موضوع «" + topic.name + "» و هشدارهای آن حذف شود؟", "حذف موضوع", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try
            {
                Catalog updated = Json.Clone(catalog); updated.topics.RemoveAll(t => t.id == topic.id);
                if (!SaveCatalog(updated)) return; catalog = updated; RefreshTopics(); MarkStale();
            }
            catch (Exception ex) { MessageBox.Show(this, "حذف ذخیره نشد: " + ex.Message); }
        }
        private void ExportCatalog()
        {
            using (SaveFileDialog dialog = new SaveFileDialog { Filter = "JSON (*.json)|*.json", FileName = "SyntunChangeGuard-topics.json" })
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    try { File.WriteAllText(dialog.FileName, Json.Write(catalog), new UTF8Encoding(false)); MessageBox.Show(this, "نسخهٔ پشتیبان ذخیره شد."); }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message); }
        }
        private void ImportCatalog()
        {
            using (OpenFileDialog dialog = new OpenFileDialog { Filter = "JSON (*.json)|*.json" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    Catalog imported = CatalogStore.ReadFile(dialog.FileName);
                    if (MessageBox.Show(this, String.Format("{0} موضوع در فایل وجود دارد. همهٔ موضوع‌های فعلی با آن جایگزین شوند؟ برای نگه‌داشتن نسخهٔ فعلی، پیش از بازیابی از آن پشتیبان بگیر.", imported.topics.Count),
                        "بازیابی موضوع‌ها", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    if (!SaveCatalog(imported)) return; catalog = imported; thresholdBox.Value = (decimal)catalog.threshold;
                    RefreshTopics(); MarkStale();
                }
                catch (Exception ex) { MessageBox.Show(this, "فایل بازیابی نشد؛ اطلاعات فعلی حفظ شده است.\n" + ex.Message); }
            }
        }
        private void SaveReport()
        {
            if (lastResult == null) return;
            warningGrid.EndEdit();
            using (SaveFileDialog dialog = new SaveFileDialog { Filter = "Text (*.txt)|*.txt", FileName = "ChangeChecklist-" + lastTime.ToString("yyyyMMdd-HHmmss") + ".txt" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    StringBuilder sb = new StringBuilder();
                    sb.AppendLine("یادآور اثر تغییرات — سینتون"); sb.AppendLine("زمان بررسی: " + lastTime.ToString("yyyy-MM-dd HH:mm:ss zzz"));
                    sb.AppendLine("حالت: " + (lastResult.mode == "semantic" ? "مفهومی + مستقیم" : "فقط مستقیم"));
                    sb.AppendLine(); sb.AppendLine("متن بررسی‌شده:"); sb.AppendLine(lastText); sb.AppendLine();
                    foreach (string notice in lastResult.notices) sb.AppendLine("توضیح: " + notice);
                    sb.AppendLine(); sb.AppendLine("موضوع‌های مرتبط:");
                    foreach (TopicMatch match in lastResult.matches)
                    {
                        sb.AppendLine("• " + match.name + " | " + (match.kind == "direct" ? "مستقیم" : "مفهومی") + (match.uncertain ? " | بازبینی نفی" : ""));
                        sb.AppendLine("  شاهد: " + match.evidence);
                    }
                    sb.AppendLine(); sb.AppendLine("چک‌لیست:");
                    foreach (DataGridViewRow row in warningGrid.Rows)
                    {
                        ResultWarning warning = row.Tag as ResultWarning; if (warning == null) continue;
                        sb.AppendLine((Convert.ToBoolean(row.Cells[0].Value) ? "[✓] " : "[ ] ") + "[" + warning.severity + "] " + warning.area + " — " + warning.text);
                        sb.AppendLine("    موضوع: " + String.Join("، ", warning.topics));
                    }
                    sb.AppendLine(); sb.AppendLine("نبود هشدار، تضمین بی‌خطر بودن تغییر نیست. این ابزار فقط وابستگی‌های ثبت‌شده را یادآوری می‌کند.");
                    File.WriteAllText(dialog.FileName, sb.ToString(), new UTF8Encoding(true));
                    MessageBox.Show(this, "چک‌لیست همراه وضعیت تیک‌ها ذخیره شد.");
                }
                catch (Exception ex) { MessageBox.Show(this, "ذخیره نشد: " + ex.Message); }
            }
        }
        private static void ApplyDialogTheme(Form dialog)
        {
            PaintControlTree(dialog);
            dialog.Shown += delegate { DarkTitle(dialog); };
        }
        private static void PaintControlTree(Control control)
        {
            control.BackColor = Surface; control.ForeColor = Ink;
            TextBox text = control as TextBox;
            if (text != null) { text.BackColor = Field; text.ForeColor = text.ReadOnly ? Muted : Ink; text.BorderStyle = BorderStyle.FixedSingle; }
            Button button = control as Button;
            if (button != null) { button.FlatStyle = FlatStyle.Flat; button.FlatAppearance.BorderColor = Outline;
                button.FlatAppearance.MouseOverBackColor = Selected; button.BackColor = Selected; button.ForeColor = Ink; }
            CheckBox check = control as CheckBox;
            if (check != null) check.FlatStyle = FlatStyle.Flat;
            DataGridView grid = control as DataGridView;
            if (grid != null)
            {
                StyleGrid(grid); grid.RowHeadersVisible = true;
                grid.RowHeadersDefaultCellStyle.BackColor = Field;
                grid.RowHeadersDefaultCellStyle.ForeColor = Muted;
                grid.RowHeadersDefaultCellStyle.SelectionBackColor = Selected;
                grid.EditingControlShowing += delegate(object sender, DataGridViewEditingControlShowingEventArgs e)
                { e.Control.BackColor = Field; e.Control.ForeColor = Ink;
                    ComboBox combo = e.Control as ComboBox; if (combo != null) combo.FlatStyle = FlatStyle.Flat; };
                return;
            }
            foreach (Control child in control.Controls) PaintControlTree(child);
        }
        private static GraphicsPath Round(RectangleF rectangle, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            radius = Math.Min(radius, Math.Min(rectangle.Width, rectangle.Height) / 2F);
            if (radius <= 0) { path.AddRectangle(rectangle); return path; }
            float d = radius * 2;
            path.AddArc(rectangle.X, rectangle.Y, d, d, 180, 90);
            path.AddArc(rectangle.Right - d, rectangle.Y, d, d, 270, 90);
            path.AddArc(rectangle.Right - d, rectangle.Bottom - d, d, d, 0, 90);
            path.AddArc(rectangle.X, rectangle.Bottom - d, d, d, 90, 90);
            path.CloseFigure(); return path;
        }
        private static Color ParentColor(Control control)
        {
            Control parent = control.Parent;
            while (parent != null)
            { if (parent.BackColor.A == 255) return parent.BackColor; parent = parent.Parent; }
            return Canvas;
        }
        private sealed class RoundedPanel : Panel
        {
            public RoundedPanel()
            { BackColor = Surface; SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
            protected override void OnPaintBackground(PaintEventArgs e)
            {
                e.Graphics.Clear(ParentColor(this));
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath path = Round(new RectangleF(.5F, .5F, Math.Max(0, Width - 1), Math.Max(0, Height - 1)), 12F * e.Graphics.DpiX / 96F))
                using (Brush fill = new SolidBrush(Surface))
                using (Pen border = new Pen(Outline))
                { e.Graphics.FillPath(fill, path); e.Graphics.DrawPath(border, path); }
            }
        }
        private sealed class ActionButton : Button
        {
            public bool Primary { get; set; }
            public bool Selected { get; set; }
            public bool Navigation { get; set; }
            public bool Danger { get; set; }
            private bool hover;
            private bool pressed;
            public ActionButton()
            {
                FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
                UseVisualStyleBackColor = false; BackColor = Surface; ForeColor = Ink;
                Font = new Font(UiFamily, 9.5F); Cursor = Cursors.Hand;
                RightToLeft = RightToLeft.Yes; UseMnemonic = false;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            }
            protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { hover = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
            protected override void OnMouseDown(MouseEventArgs e) { pressed = true; Invalidate(); base.OnMouseDown(e); }
            protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
            protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
            protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
            protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(ParentColor(this)); e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                Color fill = Primary ? Accent : Selected ? MainForm.Selected : hover ? Color.FromArgb(43, 61, 81) : Surface;
                Color foreground = Primary ? Canvas : Selected ? Accent : Danger ? Coral : Ink;
                if (pressed && Enabled) fill = Primary ? Color.FromArgb(65, 191, 157) : Color.FromArgb(33, 48, 65);
                if (!Enabled) { fill = Field; foreground = Color.FromArgb(105, 124, 145); }
                using (GraphicsPath path = Round(new RectangleF(.5F, .5F, Math.Max(0, Width - 1), Math.Max(0, Height - 1)), 8F * e.Graphics.DpiX / 96F))
                using (Brush brush = new SolidBrush(fill))
                using (Pen border = new Pen(Selected ? Accent : Primary ? fill : Outline))
                { e.Graphics.FillPath(brush, path); e.Graphics.DrawPath(border, path); }
                TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.RightToLeft |
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | (Navigation ? TextFormatFlags.Right : TextFormatFlags.HorizontalCenter);
                TextRenderer.DrawText(e.Graphics, Text, Font, Rectangle.Inflate(ClientRectangle, -12, -4), foreground, flags);
                if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -5, -5), foreground, fill);
            }
        }
        private sealed class ProgressLine : Control
        {
            public double Fraction { get; set; }
            public ProgressLine()
            { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(Outline);
                int completed = (int)(Width * Math.Max(0, Math.Min(1, Fraction)));
                using (Brush fill = new SolidBrush(Accent)) e.Graphics.FillRectangle(fill, Width - completed, 0, completed, Height);
            }
        }
    }
}
