using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace SyntunChangeGuard
{
    internal sealed class TopicEditor : Form
    {
        private readonly Topic original;
        private TextBox nameBox, aliasBox, exampleBox;
        private CheckBox enabledBox;
        private DataGridView warningGrid;
        public Topic Value { get; private set; }
        public TopicEditor(Topic topic)
        {
            original = Json.Clone(topic);
            Text = "تعریف موضوع و هشدارهای وابسته";
            Font = new Font("Tahoma", 10F); RightToLeft = RightToLeft.Yes; RightToLeftLayout = true;
            Size = new Size(920, 790); MinimumSize = new Size(780, 650);
            StartPosition = FormStartPosition.CenterParent; AutoScaleMode = AutoScaleMode.Dpi;
            TableLayoutPanel layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(14), ColumnCount = 1, RowCount = 8 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 55));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 26));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 30));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 44));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            TableLayoutPanel header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3 };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 95));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 95));
            header.Controls.Add(Label("عنوان موضوع:"), 0, 0);
            nameBox = new TextBox { Dock = DockStyle.Fill, MaxLength = 120, Text = topic.name };
            header.Controls.Add(nameBox, 1, 0);
            enabledBox = new CheckBox { Text = "فعال", Checked = topic.enabled, Dock = DockStyle.Fill };
            header.Controls.Add(enabledBox, 2, 0);
            layout.Controls.Add(header, 0, 0);
            layout.Controls.Add(Label("عبارت‌های مستقیم — هر عبارت در یک خط؛ مثال: تفصیلی، تفاصیل، TafsilId"), 0, 1);
            aliasBox = Multiline(String.Join(Environment.NewLine, topic.aliases));
            layout.Controls.Add(aliasBox, 0, 2);
            layout.Controls.Add(Label("جمله‌های نمونه برای تشخیص مفهومی — هر جمله در یک خط؛ نام جدول و متد را هم می‌توان نوشت"), 0, 3);
            exampleBox = Multiline(String.Join(Environment.NewLine, topic.examples));
            layout.Controls.Add(exampleBox, 0, 4);
            layout.Controls.Add(Label("هشدارهای دستی — در ردیف خالی بنویس؛ برای حذف، سرِ ردیف را انتخاب کن و Delete بزن"), 0, 5);
            warningGrid = new DataGridView
            {
                Dock = DockStyle.Fill, AutoGenerateColumns = false, AllowUserToAddRows = true,
                AllowUserToDeleteRows = true, BackgroundColor = Color.White, RowHeadersWidth = 30,
                AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells, BorderStyle = BorderStyle.FixedSingle
            };
            warningGrid.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            warningGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "text", HeaderText = "متن هشدار", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 65 });
            warningGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "area", HeaderText = "بخش / فرم / متد", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 25 });
            DataGridViewComboBoxColumn severity = new DataGridViewComboBoxColumn { Name = "severity", HeaderText = "اهمیت", Width = 90 };
            severity.Items.AddRange("کم", "متوسط", "زیاد"); warningGrid.Columns.Add(severity);
            warningGrid.DefaultValuesNeeded += delegate(object sender, DataGridViewRowEventArgs e) { e.Row.Cells["severity"].Value = "متوسط"; };
            foreach (WarningRule warning in topic.warnings) warningGrid.Rows.Add(warning.text, warning.area, warning.severity);
            layout.Controls.Add(warningGrid, 0, 6);
            FlowLayoutPanel buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
            Button save = new Button { Text = "ذخیرهٔ موضوع", Width = 140, Height = 34 };
            save.Click += delegate { SaveTopic(); };
            Button cancel = new Button { Text = "انصراف", Width = 100, Height = 34, DialogResult = DialogResult.Cancel };
            buttons.Controls.Add(save); buttons.Controls.Add(cancel); layout.Controls.Add(buttons, 0, 7);
            Controls.Add(layout); CancelButton = cancel;
        }
        private static Label Label(string text) { return new Label { Text = text, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }; }
        private static TextBox Multiline(string text)
        { return new TextBox { Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, Text = text }; }
        private static List<string> Lines(TextBox box)
        { return box.Lines.Select(x => x.Trim()).Where(x => x.Length > 0).Distinct().ToList(); }
        private void SaveTopic()
        {
            try
            {
                warningGrid.EndEdit();
                Topic topic = Json.Clone(original);
                topic.name = nameBox.Text.Trim(); topic.enabled = enabledBox.Checked;
                topic.aliases = Lines(aliasBox); topic.examples = Lines(exampleBox);
                topic.warnings = new List<WarningRule>();
                foreach (DataGridViewRow row in warningGrid.Rows)
                {
                    if (row.IsNewRow) continue;
                    string text = Convert.ToString(row.Cells["text"].Value).Trim();
                    string area = Convert.ToString(row.Cells["area"].Value).Trim();
                    if (text.Length == 0 && area.Length == 0) continue;
                    string severity = Convert.ToString(row.Cells["severity"].Value);
                    topic.warnings.Add(new WarningRule { text = text, area = area, severity = severity.Length == 0 ? "متوسط" : severity });
                }
                CatalogStore.Validate(new Catalog { topics = new List<Topic> { topic } });
                Value = topic; DialogResult = DialogResult.OK; Close();
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "اطلاعات موضوع", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }
    }
}
