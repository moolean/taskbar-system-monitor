using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace TaskbarSystemMonitor
{
    // Only the floating notebook uses this layout. The settings page keeps
    // its two columns and shares the same selection, drag and undo logic.
    internal sealed partial class WorkWorkspace
    {
        private bool creating;
        internal bool ReturnsToList { get; private set; }
        private int hotRow = -1;
        private WorkItem returnItem;
        private const int RowHeight = 34, ListTop = 48, ListFooter = 42;
        internal bool Creating { get { return compactList && creating; } }

        internal void EnableCompact()
        {
            compact = true;
            gap.Visible = false;
            sidebar.Dock = editor.Dock = DockStyle.None;
            sidebar.Frameless = editor.Frameless = true;
            foreach (Control parent in new Control[] { sidebar, editor })
                foreach (Control child in parent.Controls) child.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            foreach (var field in new[] { search, keyword, notes, link })
                ((SettingsCard)field.Parent).Frameless = true;
            search.Cue = "搜索关键词，按 Enter 新建"; link.Cue = "https://…";
            keyword.Cue = "关键词"; notes.Cue = "写点什么…";
            notesLabel.Visible = linkLabel.Visible = false;
            Font = new Font("Microsoft YaHei UI", 9f);
            keyword.Font = new Font("Microsoft YaHei UI", 12f, FontStyle.Bold);
            notes.Font = new Font("Microsoft YaHei UI", 10f);
            link.Font = search.Font = list.Font = new Font("Microsoft YaHei UI", 9.5f);
            count.Font = linkHint.Font = hint.Font = new Font("Microsoft YaHei UI", 8.5f);
            count.TextAlign = ContentAlignment.MiddleLeft;
            linkHint.TextAlign = hint.TextAlign = ContentAlignment.MiddleLeft;
            open.Text = "打开链接"; open.AccessibleName = "打开关键词链接";
            open.Icon = WorkGlyph.Open; open.Emphasis = true;
            remove.AccessibleName = "从列表删除关键词"; remove.Text = "删除";
            remove.Icon = WorkGlyph.Remove; remove.Danger = true;
            undo.Icon = WorkGlyph.Undo;
            up.Icon = WorkGlyph.Up; down.Icon = WorkGlyph.Down;
            up.Text = down.Text = "";
            add.Icon = WorkGlyph.Add; add.Round = true; add.Selected = true;
            sidebar.Paint += DrawPaper;
            editor.Paint += DrawPaper;
            list.Cursor = Cursors.Hand;
            list.MouseMove += delegate(object sender, MouseEventArgs e) { HoverRow(list.IndexFromPoint(e.Location)); };
            list.MouseLeave += delegate { HoverRow(-1); };
            Resize += delegate { LayoutCompact(); };
            UpdateActions(); NotifyView();
        }

        private void ApplyCompactTheme()
        {
            foreach (var box in new[] { keyword, search, notes, link })
            {
                box.Parent.BackColor = box.BackColor = colors.Card;
                box.CueColor = colors.Muted;
            }
            open.BackColor = add.BackColor = linkHint.BackColor = hint.BackColor = colors.Card;
            count.BackColor = colors.Background;
            count.ForeColor = hint.ForeColor = linkHint.ForeColor = colors.Muted;
            add.Selected = add.Enabled;
        }

        // A temporary filter must not replace the note that Back returns to.
        internal void ShowEntry(bool newKeyword)
        {
            if (compact)
            {
                if (!compactList) returnItem = Selected;
                ReturnsToList = newKeyword && (compactList || returnItem == null);
                creating = newKeyword;
                compactList = true;
                if (search.TextLength > 0) search.Clear();
                else NotifyView();
                search.SetCue(creating ? "输入新关键词" : "搜索关键词，按 Enter 新建");
            }
            search.Focus(); search.SelectAll();
        }

        internal void BackToNote()
        {
            if (creating && ReturnsToList) { FocusQuickEntry(); return; }
            int index = items.IndexOf(returnItem);
            if (index < 0) index = Math.Max(0, SelectedIndex);
            SelectItem(index);
        }

        internal void SetCompactView(bool showList, bool showLink)
        {
            bool changed = compactList != showList || compactLink != showLink || creating;
            compactList = showList; compactLink = showLink;
            creating = ReturnsToList = false;
            if (changed) NotifyView();
        }

        internal void ToggleCompactLink()
        {
            if (Selected == null) return;
            SetCompactView(false, !compactLink);
            if (compactLink) { link.Focus(); link.SelectionStart = link.TextLength; } else FocusNotes();
        }
        internal void SetCompactDpi(int dpi) { compactDpi = dpi; LayoutCompact(); }
        private int Px(int value) { return (int)Math.Round(value * compactDpi / 96.0); }
        private bool ShowingRows { get { return !creating && list.Items.Count > 0; } }
        private int NoteHeight(int width)
        {
            return TextRenderer.MeasureText(notes.TextLength == 0 ? " " : notes.Text, notes.Font,
                new Size(Math.Max(40, width), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding).Height;
        }
        internal int PreferredCompactHeight
        {
            get
            {
                if (compactList)
                {
                    int rows = ShowingRows ? Px(RowHeight) * Math.Min(6, list.Items.Count) : Px(36);
                    return Px(ListTop + 8 + ListFooter) + rows;
                }
                int measured = NoteHeight(Width - Px(32));
                int noteHeight = Math.Max(96, Math.Min(208, (int)Math.Ceiling((measured * 96.0 / compactDpi + 20) / 24) * 24));
                return Px(60 + noteHeight + (compactLink ? 62 : 0));
            }
        }

        private void LayoutCompact()
        {
            if (!compact || keyword == null) return;
            SuspendLayout();
            sidebar.Visible = compactList; editor.Visible = !compactList;
            sidebar.Bounds = editor.Bounds = ClientRectangle;
            if (compactList) LayoutList();
            else LayoutNote();
            (compactList ? sidebar : editor).Invalidate();
            ResumeLayout(false);
        }

        private void LayoutList()
        {
            bool hasQuery = search.Text.Trim().Length > 0;
            int y = Height - Px(35);
            count.SetBounds(Px(7), y, Px(126), Px(28));
            count.Text = items.Count + " / 30" + (creating || !ShowingRows ? "" : hasQuery ? "   ·   " + list.Items.Count + " 个结果" : "   ·   拖动排序");
            search.Parent.SetBounds(Px(40), Px(9), Math.Max(Px(60), Width - Px(90)), Px(28));
            CenterField(search);
            bool duplicate = hasQuery && items.Any(x => string.Equals(x.Keyword.Trim(), search.Text.Trim(), StringComparison.CurrentCultureIgnoreCase));
            bool limit = items.Count >= 30 && !duplicate;
            add.Visible = creating || hasQuery;
            add.Enabled = hasQuery && !limit;
            add.Selected = add.Enabled;
            add.Icon = duplicate ? WorkGlyph.Open : WorkGlyph.Done;
            add.AccessibleName = duplicate ? "打开同名关键词" : "添加输入的关键词";
            add.SetBounds(Width - Px(39), Px(9), Px(28), Px(28));
            list.Visible = ShowingRows;
            hint.Visible = !ShowingRows;
            if (!ShowingRows)
            {
                hint.Text = limit ? "已达 30 项上限，请先移除旧项" : duplicate ? "已有同名笔记，按 Enter 打开"
                    : creating ? "按 Enter 新建并开始记录" : hasQuery ? "没有匹配项，按 Enter 新建" : "输入第一个关键词，按 Enter 开始记录";
                hint.SetBounds(Px(16), Px(50), Width - Px(32), Px(32));
            }
            list.ItemHeight = Px(RowHeight);
            list.SetBounds(Px(7), Px(ListTop), Math.Max(Px(40), Width - Px(14)), Math.Max(1, Height - Px(ListTop + 8 + ListFooter)));
            up.Visible = down.Visible = ShowingRows && !hasQuery && items.Count > 1;
            up.SetBounds(Px(136), y, Px(28), Px(28)); down.SetBounds(Px(166), y, Px(28), Px(28));
            remove.Visible = ShowingRows && Selected != null;
            remove.SetBounds(Width - Px(58), y, Px(56), Px(28));
            undo.Visible = !creating && CanUndoRemove;
            undo.SetBounds(Width - Px(remove.Visible ? 121 : 59), y, Px(56), Px(28));
        }

        private static void CenterField(TextBox field)
        {
            field.SetBounds(0, Math.Max(0, (field.Parent.Height - field.PreferredHeight) / 2), field.Parent.Width, field.PreferredHeight);
        }

        private void LayoutNote()
        {
            bool canOpen = ModulePopup.IsWebLink(link.Text.Trim());
            keyword.Parent.SetBounds(Px(16), Px(8), Math.Max(40, Width - Px(canOpen ? 107 : 32)), Px(34));
            CenterField(keyword);
            open.Visible = canOpen; open.SetBounds(Width - Px(90), Px(11), Px(82), Px(28));
            notes.Parent.SetBounds(Px(16), Px(59), Math.Max(40, Width - Px(32)), Math.Max(Px(26), Height - Px(70 + (compactLink ? 62 : 0))));
            notes.Bounds = notes.Parent.ClientRectangle;
            if (!notes.Composing)
            {
                var scroll = NoteHeight(notes.Width) > notes.ClientSize.Height ? ScrollBars.Vertical : ScrollBars.None;
                if (notes.ScrollBars != scroll) notes.ScrollBars = scroll;
            }
            link.Parent.Visible = linkHint.Visible = compactLink;
            link.Parent.SetBounds(Px(40), Height - Px(67), Math.Max(40, Width - Px(56)), Px(29));
            CenterField(link);
            linkHint.SetBounds(Px(16), Height - Px(36), Math.Max(40, Width - Px(32)), Px(25));
        }

        private void DrawPaper(object sender, PaintEventArgs e)
        {
            if (colors == null) return;
            var g = e.Graphics;
            var area = new Rectangle(0, 0, Width - 1, Height - 1 - (compactList ? Px(ListFooter) : 0));
            WorkLook.Fill(g, area, Px(17), colors.Card, SystemInformation.HighContrast ? colors.Text : Color.FromArgb(95, colors.Border));
            using (var line = new Pen(colors.Border))
            {
                int y = Px(compactList ? 45 : 48);
                g.DrawLine(line, Px(16), y, Width - Px(16), y);
                if (compactList)
                    WorkLook.Glyph(g, creating ? WorkGlyph.Note : WorkGlyph.Search, colors.Action, Px(14), Px(14), Px(18));
                else if (compactLink)
                {
                    g.DrawLine(line, Px(16), Height - Px(72), Width - Px(16), Height - Px(72));
                    WorkLook.Glyph(g, WorkGlyph.Link, colors.Action, Px(16), Height - Px(61), Px(17));
                }
            }
        }

        private void HoverRow(int index)
        {
            if (hotRow == index) return;
            hotRow = index;
            list.Invalidate();
        }

        private void DrawCompactRow(DrawItemEventArgs e)
        {
            var c = colors ?? SettingsColors.From(new Settings());
            var item = (WorkItem)list.Items[e.Index];
            bool selected = (e.State & DrawItemState.Selected) != 0;
            bool high = SystemInformation.HighContrast;
            var g = e.Graphics;
            var box = e.Bounds;
            using (var brush = new SolidBrush(c.Card)) g.FillRectangle(brush, box);
            if (selected || hotRow == e.Index)
                WorkLook.Fill(g, Rectangle.Inflate(box, -1, -Px(1)), Px(10),
                    selected ? c.Selected : Palette.Blend(c.Card, c.Muted, .08), Color.Empty);
            Color title = selected ? high ? c.ActionText : c.Action : c.Text;
            Color sub = selected && high ? c.ActionText : c.Muted;
            int mid = box.Top + box.Height / 2;
            if (search.TextLength == 0)
                using (var dot = new SolidBrush(sub))
                    for (int i = 0; i < 6; i++)
                        g.FillEllipse(dot, Px(11 + (i % 2) * 4), mid + Px((i / 2 - 1) * 4 - 1), Px(2), Px(2));
            bool linked = !string.IsNullOrWhiteSpace(item.Link);
            if (linked) WorkLook.Glyph(g, WorkGlyph.Link, title, box.Right - Px(28), mid - Px(8), Px(16));
            int left = Px(search.TextLength == 0 ? 27 : 12), right = box.Right - Px(linked ? 36 : 12);
            string note = (item.Notes ?? "").TrimStart();
            int lineBreak = note.IndexOfAny(new[] { '\n', '\r' });
            if (lineBreak >= 0) note = note.Substring(0, lineBreak);
            const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            int titleWidth = Math.Max(1, right - left);
            if (note.Length > 0)
            {
                int measured = TextRenderer.MeasureText(g, item.ToString(), list.Font, Size.Empty, flags).Width;
                titleWidth = Math.Min(titleWidth, Math.Max(Px(104), Math.Min(Px(170), measured + Px(8))));
                int start = left + titleWidth + Px(12);
                if (right > start) TextRenderer.DrawText(g, note, list.Font, new Rectangle(start, box.Top, right - start, box.Height), sub, flags);
            }
            TextRenderer.DrawText(g, item.ToString(), list.Font, new Rectangle(left, box.Top, titleWidth, box.Height), title, flags);
            if (dropSlot == e.Index || (dropSlot == list.Items.Count && e.Index == list.Items.Count - 1))
            {
                int y = dropSlot == e.Index ? box.Top + 1 : box.Bottom - 2;
                using (var pen = new Pen(c.Action, Px(2))) g.DrawLine(pen, Px(6), y, box.Right - Px(6), y);
            }
            if ((e.State & DrawItemState.Focus) != 0 && SystemInformation.HighContrast) e.DrawFocusRectangle();
        }
    }
}
