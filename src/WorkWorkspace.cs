using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace TaskbarSystemMonitor
{
    internal sealed class WorkTextBox : TextBox
    {
        internal string Cue = "";
        internal Color CueColor = SystemColors.GrayText;
        internal void SetCue(string text)
        {
            Cue = text;
            Invalidate();
        }
        internal bool Composing { get; private set; }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x10D) Composing = true; // WM_IME_STARTCOMPOSITION
            base.WndProc(ref m);
            if (m.Msg == 0x10E) { Composing = false; Invalidate(); } // WM_IME_ENDCOMPOSITION
            // Native cue banners ignore dark colors and multiline edit controls.
            // Only paint the hint; all editing, selection and IME remain native.
            if ((m.Msg != 0xF && m.Msg != 0x318) || Composing || Cue.Length == 0 || TextLength != 0 || !IsHandleCreated) return;
            using (var g = m.WParam == IntPtr.Zero ? Graphics.FromHwnd(Handle) : Graphics.FromHdc(m.WParam))
                TextRenderer.DrawText(g, Cue, Font, new Rectangle(2, 0, Math.Max(1, Width - 3), Height), CueColor,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }
    internal sealed class RemovedKeyword
    {
        internal WorkItem Item;
        internal int Index;
    }
    internal sealed class WorkUndoHistory
    {
        internal readonly List<RemovedKeyword> Removed = new List<RemovedKeyword>();
    }
    internal sealed partial class WorkWorkspace : UserControl
    {
        private List<WorkItem> items = new List<WorkItem>();
        private string baseline = "";
        private bool updating, dragging, suppressListClick;
        private int dropSlot = -1;
        private readonly Stopwatch dragScroll = Stopwatch.StartNew();
        internal bool Reordering { get { return dragging; } }
        private Point dragStart;
        private WorkItem dragged;
        private readonly WorkUndoHistory history;
        private readonly SettingsCard sidebar, editor;
        private readonly Panel gap;
        private readonly Panel empty;
        private readonly Label emptyText, count, hint, linkHint, notesLabel, linkLabel;
        private readonly WorkTextBox search, keyword, notes, link;
        private readonly ListBox list;
        private readonly WorkButton add, remove, up, down, open, undo;
        private SettingsColors colors;
        internal event Action Changed;
        internal event Action ViewChanged;
        private bool compact, compactList = true, compactLink;
        private int compactDpi = 96;
        internal bool ListVisible { get { return compactList; } }
        internal bool LinkVisible { get { return compactLink; } }
        internal bool HasLink { get { return Selected != null && !string.IsNullOrWhiteSpace(Selected.Link); } }
        internal bool CanUndoRemove { get { return history.Removed.Count > 0 && items.Count < 30; } }
        internal bool IsDirty { get { return Signature(items) != baseline; } }
        internal bool IsComposing { get { return search.Composing || keyword.Composing || notes.Composing || link.Composing; } }
        internal int Count { get { return items.Count; } }
        internal int SelectedIndex { get { return Selected == null ? -1 : items.IndexOf(Selected); } }
        private WorkItem Selected { get { return list.SelectedItem as WorkItem; } }

        internal WorkWorkspace(WorkUndoHistory undoHistory = null)
        {
            history = undoHistory ?? new WorkUndoHistory();
            AutoScaleMode = AutoScaleMode.None; Font = new Font("Segoe UI", 9.5f);
            Size = new Size(720, 400);
            sidebar = new SettingsCard { Dock = DockStyle.Left, Width = 220 }; Controls.Add(sidebar);
            gap = new Panel { Dock = DockStyle.Left, Width = 12 }; Controls.Add(gap); gap.BringToFront();
            editor = new SettingsCard { Dock = DockStyle.Fill }; Controls.Add(editor); editor.BringToFront();

            count = SettingsUi.Label(sidebar, "搜索 / 新建关键词", 14, 14, 192, 24, 10);
            search = Input(sidebar, "搜索或新建关键词", 12, 44, 154, 34, false); search.MaxLength = 150;
            add = WorkControl(sidebar, "＋", 174, 44, 34, true); add.AccessibleName = "添加输入的关键词"; add.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            hint = SettingsUi.Label(sidebar, "输入关键词，Enter 添加", 14, 86, 192, 22, 8.5f, true);
            list = new ListBox { AccessibleName = "关键词列表", Location = new Point(12, 116), Size = new Size(196, 224),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                BorderStyle = BorderStyle.None, IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 36, AllowDrop = true };
            sidebar.Controls.Add(list); list.DrawItem += DrawKeyword;
            list.FontChanged += delegate { list.ItemHeight = Math.Max(36, list.Font.Height * 2 + 6); };
            up = WorkControl(sidebar, "↑", 12, 354, 32); up.AccessibleName = "关键词上移"; up.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            down = WorkControl(sidebar, "↓", 48, 354, 32); down.AccessibleName = "关键词下移"; down.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            remove = WorkControl(sidebar, "移除", 84, 354, 58); remove.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            undo = WorkControl(sidebar, "撤销", 148, 354, 60); undo.AccessibleName = "撤销移除"; undo.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;

            keyword = Input(editor, "关键词", 20, 20, 448, 38, false); keyword.MaxLength = 150; keyword.Font = new Font("Segoe UI", 13);
            notesLabel = SettingsUi.Label(editor, "笔记", 20, 76, 400, 22, 10);
            notes = Input(editor, "关键词笔记", 20, 104, 448, 178, true); notes.MaxLength = 8000;
            notes.Parent.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            linkLabel = SettingsUi.Label(editor, "关联链接 · 可选", 20, 298, 400, 22, 9, true); linkLabel.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            link = Input(editor, "关键词链接", 20, 326, 356, 34, false); link.MaxLength = 2000; link.Parent.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            open = WorkControl(editor, "打开 ↗", 388, 326, 80); open.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            linkHint = SettingsUi.Label(editor, "链接只在点击“打开”时访问。", 20, 370, 448, 22, 8.5f, true); linkHint.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

            empty = new Panel { Dock = DockStyle.Fill }; editor.Controls.Add(empty); empty.BringToFront();
            emptyText = SettingsUi.Label(empty, "", 24, 136, 440, 120, 12, true); emptyText.TextAlign = ContentAlignment.MiddleCenter; emptyText.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            add.Click += delegate { CommitQuickEntry(); };
            up.Click += delegate { MoveSelected(-1); }; down.Click += delegate { MoveSelected(1); };
            remove.Click += delegate { RemoveSelected(); }; undo.Click += delegate { UndoRemove(); };
            search.TextChanged += delegate { if (!updating) RebuildList(Selected); };
            search.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (search.Composing) return;
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; CommitQuickEntry(); }
                else if (e.KeyCode == Keys.Down && list.Items.Count > 0) { e.SuppressKeyPress = true; list.Focus(); }
            };
            list.SelectedIndexChanged += delegate { if (!updating) ShowSelection(); };
            list.MouseClick += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left && !dragging && !suppressListClick && list.IndexFromPoint(e.Location) >= 0) FocusNotes(); };
            list.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; FocusNotes(); }
                else if (e.KeyCode == Keys.Delete) { e.SuppressKeyPress = true; RemoveSelected(); }
                else if (e.Alt && (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)) { e.SuppressKeyPress = true; MoveSelected(e.KeyCode == Keys.Up ? -1 : 1); }
            };
            list.MouseDown += delegate(object sender, MouseEventArgs e)
            { suppressListClick = false; dragStart = e.Location; int index = list.IndexFromPoint(e.Location); dragged = e.Button == MouseButtons.Left && index >= 0 ? list.Items[index] as WorkItem : null; };
            list.MouseMove += delegate(object sender, MouseEventArgs e)
            {
                if (dragged == null || search.Text.Length > 0 || e.Button != MouseButtons.Left) return;
                var threshold = new Rectangle(dragStart.X - SystemInformation.DragSize.Width / 2, dragStart.Y - SystemInformation.DragSize.Height / 2, SystemInformation.DragSize.Width, SystemInformation.DragSize.Height);
                if (threshold.Contains(e.Location)) return;
                dragging = suppressListClick = true;
                try { list.DoDragDrop(dragged, DragDropEffects.Move); }
                finally { dragged = null; dragging = false; dropSlot = -1; list.Invalidate(); }
            };
            list.DragEnter += PreviewDrop;
            list.DragOver += PreviewDrop;
            list.DragLeave += delegate { dropSlot = -1; list.Invalidate(); };
            list.DragDrop += delegate(object sender, DragEventArgs e)
            {
                var item = e.Data.GetData(typeof(WorkItem)) as WorkItem;
                if (item == null || item != dragged || !items.Contains(item) || search.Text.Length > 0) return;
                int source = items.IndexOf(item);
                int target = WorkOrder.TargetIndex(source, ListDropSlot(list.PointToClient(new Point(e.X, e.Y))), items.Count);
                MoveItem(source, target); dropSlot = -1; list.Invalidate();
            };
            keyword.TextChanged += Edit; notes.TextChanged += Edit; link.TextChanged += Edit;
            keyword.KeyDown += delegate(object sender, KeyEventArgs e) { if (!keyword.Composing && e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; FocusNotes(); } };
            open.Click += delegate
            {
                string target = link.Text.Trim(); if (!ModulePopup.IsWebLink(target)) return;
                try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
                catch { linkHint.Text = "无法打开，请检查默认浏览器。"; }
            };
            LoadItems(new WorkItem[0], false);
        }
        private static WorkTextBox Input(Control parent, string name, int x, int y, int width, int height, bool multiline)
        {
            var frame = new SettingsCard { Location = new Point(x, y), Size = new Size(width, height), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            parent.Controls.Add(frame);
            var box = new WorkTextBox { AccessibleName = name, BorderStyle = BorderStyle.None, Location = new Point(10, 8), Size = new Size(width - 20, height - 16),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right, Multiline = multiline,
                AcceptsReturn = multiline, ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None };
            frame.Controls.Add(box); return box;
        }
        internal void ApplyTheme(Settings settings)
        {
            colors = compact ? WorkLook.Colors(settings) : SettingsColors.From(settings);
            SettingsUi.Theme(this, colors);
            if (compact) ApplyCompactTheme();
            list.Invalidate();
        }
        internal void LoadItems(IEnumerable<WorkItem> values, bool resetUndo = true)
        {
            items = values.Select(x => x.Copy()).ToList(); baseline = Signature(items);
            if (resetUndo) history.Removed.Clear();
            updating = true; search.Clear(); updating = false; RebuildList(items.FirstOrDefault());
        }
        internal List<WorkItem> Snapshot() { return items.Select(x => x.Copy()).ToList(); }
        internal void MarkSaved() { baseline = Signature(items); Notify(); }
        private static string Signature(IEnumerable<WorkItem> values) { return new System.Xml.Linq.XElement("workItems", values.Select(x => x.Save())).ToString(); }
        internal bool TryGetItems(out List<WorkItem> value, out string error, bool focusError = true)
        {
            value = Snapshot(); error = "";
            for (int i = 0; i < value.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(value[i].Keyword))
                {
                    error = "关键词不能为空，内容仍保留在窗口中。";
                    if (focusError) { updating = true; search.Clear(); updating = false; RebuildList(items[i]); if (compact) SetCompactView(false, compactLink); keyword.Focus(); }
                    return false;
                }
                // Partial links can be saved as text without blocking typing.
                // The Open action alone enforces the http/https safety boundary.
                value[i].Validate();
            }
            return true;
        }
        internal void FocusQuickEntry() { ShowEntry(false); }
        internal void FocusNotes() { if (Selected != null) { if (compact) SetCompactView(false, compactLink); notes.Focus(); notes.SelectionStart = notes.TextLength; } }
        internal void SelectItem(int index)
        {
            if (index < 0 || index >= items.Count) { FocusQuickEntry(); return; }
            updating = true; search.Clear(); updating = false; RebuildList(items[index]); FocusNotes();
        }
        internal bool CommitQuickEntry()
        {
            if (search.Composing) return false;
            string text = search.Text.Trim(); if (text.Length == 0) { FocusQuickEntry(); return false; }
            var existing = items.FirstOrDefault(x => string.Equals(x.Keyword.Trim(), text, StringComparison.CurrentCultureIgnoreCase));
            if (existing != null)
            { updating = true; search.Clear(); updating = false; RebuildList(existing); FocusNotes(); return true; }
            if (items.Count >= 30) { hint.Text = "已达 30 项上限，可移除旧项"; NotifyView(); return false; }
            var item = new WorkItem { Keyword = text }; items.Add(item);
            if (compact) compactLink = false;
            updating = true; search.Clear(); updating = false; RebuildList(item); FocusNotes(); Notify(); return true;
        }
        internal void RemoveSelected()
        {
            var item = Selected; if (item == null) return;
            int index = items.IndexOf(item);
            history.Removed.Add(new RemovedKeyword { Item = item.Copy(), Index = index });
            if (history.Removed.Count > 30) history.Removed.RemoveAt(0);
            items.Remove(item);
            RebuildList(items.Count == 0 ? null : items[Math.Min(index, items.Count - 1)]); Notify();
        }
        internal bool UndoRemove()
        {
            if (history.Removed.Count == 0 || items.Count >= 30) return false;
            var removed = history.Removed[history.Removed.Count - 1]; history.Removed.RemoveAt(history.Removed.Count - 1);
            var item = removed.Item.Copy(); items.Insert(Math.Min(removed.Index, items.Count), item);
            updating = true; search.Clear(); updating = false; RebuildList(item); FocusNotes(); Notify(); return true;
        }
        internal void MoveSelected(int offset) { MoveItem(SelectedIndex, SelectedIndex + offset); }
        internal void MoveItem(int index, int target)
        {
            if (search.Text.Length > 0 || index < 0 || target < 0 || index >= items.Count || target >= items.Count || index == target) return;
            var item = items[index]; WorkOrder.Move(items, index, target); RebuildList(item); Notify();
        }
        private int ListDropSlot(Point point)
        {
            if (!list.ClientRectangle.Contains(point) || items.Count == 0) return -1;
            int index = list.IndexFromPoint(point);
            if (index < 0) return items.Count;
            var row = list.GetItemRectangle(index);
            return index + (point.Y >= row.Top + row.Height / 2 ? 1 : 0);
        }
        private void PreviewDrop(object sender, DragEventArgs e)
        {
            bool valid = dragged != null && search.Text.Length == 0 && e.Data.GetDataPresent(typeof(WorkItem)) && e.Data.GetData(typeof(WorkItem)) == dragged && items.Contains(dragged);
            e.Effect = valid ? DragDropEffects.Move : DragDropEffects.None;
            var point = list.PointToClient(new Point(e.X, e.Y));
            if (valid && dragScroll.ElapsedMilliseconds >= 120 && list.ClientRectangle.Contains(point))
            {
                int direction = point.Y < Px(18) ? -1 : point.Y > list.Height - Px(18) ? 1 : 0;
                if (direction != 0) { list.TopIndex = Math.Max(0, Math.Min(list.Items.Count - 1, list.TopIndex + direction)); dragScroll.Restart(); }
            }
            int slot = valid ? ListDropSlot(point) : -1;
            if (dropSlot != slot) { dropSlot = slot; list.Invalidate(); }
        }
        private void RebuildList(WorkItem selected)
        {
            updating = true; list.BeginUpdate(); list.Items.Clear();
            string query = search.Text.Trim();
            foreach (var item in items.Where(x => query.Length == 0 || x.Keyword.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0)) list.Items.Add(item);
            if (selected != null && list.Items.Contains(selected)) list.SelectedItem = selected;
            else if (list.Items.Count > 0) list.SelectedIndex = 0;
            list.EndUpdate(); updating = false; ShowSelection();
        }
        private void ShowSelection()
        {
            updating = true; var item = Selected;
            keyword.Text = item == null ? "" : item.Keyword;
            notes.Text = item == null ? "" : item.Notes.Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "\r\n");
            link.Text = item == null ? "" : item.Link;
            empty.Visible = item == null;
            emptyText.Text = items.Count == 0 ? "在左侧输入一个关键词\n按 Enter，开始记录。" : "没有找到这个关键词\n按 Enter，直接新建。";
            updating = false; UpdateActions(); NotifyView();
        }
        private void Edit(object sender, EventArgs e)
        {
            if (updating || Selected == null) return;
            Selected.Keyword = keyword.Text; Selected.Notes = notes.Text; Selected.Link = link.Text;
            list.Invalidate(); UpdateActions(); Notify(); NotifyView();
        }
        private void UpdateActions()
        {
            int index = SelectedIndex; count.Text = "关键词  " + items.Count + " / 30" + (compact ? search.Text.Length == 0 ? "  ·  拖动排序" : "  ·  清空搜索可排序" : "");
            hint.Text = search.Text.Trim().Length == 0 ? "输入搜索 · Enter 新建" : "Enter 打开同名项，或新建";
            add.Enabled = search.Text.Trim().Length > 0; remove.Enabled = index >= 0;
            undo.Enabled = history.Removed.Count > 0 && items.Count < 30;
            up.Enabled = search.Text.Length == 0 && index > 0;
            down.Enabled = search.Text.Length == 0 && index >= 0 && index < items.Count - 1;
            open.Enabled = ModulePopup.IsWebLink(link.Text.Trim());
            linkHint.Text = link.Text.Trim().Length > 0 && !open.Enabled ? "链接文字会保存；补全 http / https 后可打开。" : "链接只在点击“打开”时访问。";
        }
        private void Notify() { if (Changed != null) Changed(); }
        private void NotifyView() { if (compact) { LayoutCompact(); if (ViewChanged != null) ViewChanged(); } }
        private static WorkButton WorkControl(Control parent, string text, int x, int y, int width, bool primary = false)
        {
            var button = new WorkButton { Text = text, Location = new Point(x,y), Size = new Size(width,34), Primary = primary };
            parent.Controls.Add(button);
            return button;
        }
        private void DrawKeyword(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= list.Items.Count) return;
            if (compact) { DrawCompactRow(e); return; }
            var c = colors ?? SettingsColors.From(new Settings()); bool selected = (e.State & DrawItemState.Selected) != 0;
            using (var brush = new SolidBrush(selected ? c.Selected : c.Card)) e.Graphics.FillRectangle(brush, e.Bounds);
            if (search.Text.Length == 0)
                using (var grip = new SolidBrush(c.Muted))
                    for (int row = -1; row <= 1; row++) for (int column = 0; column < 2; column++)
                        e.Graphics.FillEllipse(grip, e.Bounds.Left + Px(10 + column * 4), e.Bounds.Top + e.Bounds.Height / 2 + Px(row * 4) - 1, Px(2), Px(2));
            var textBounds = new Rectangle(e.Bounds.Left + Px(26), e.Bounds.Top + 2, Math.Max(1, e.Bounds.Width - Px(34)), e.Bounds.Height - 4);
            TextRenderer.DrawText(e.Graphics, list.Items[e.Index].ToString(), list.Font, textBounds,
                selected && SystemInformation.HighContrast ? c.ActionText : c.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (dropSlot == e.Index || (dropSlot == list.Items.Count && e.Index == list.Items.Count - 1))
            {
                int y = dropSlot == e.Index ? e.Bounds.Top + 1 : e.Bounds.Bottom - 2;
                using (var pen = new Pen(c.Action, Px(2))) e.Graphics.DrawLine(pen, e.Bounds.Left + Px(6), y, e.Bounds.Right - Px(6), y);
            }
            if ((e.State & DrawItemState.Focus) != 0) e.DrawFocusRectangle();
        }
    }

}
