using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace TaskbarSystemMonitor
{
    internal sealed class WorkForm : DpiDialog
    {
        private readonly WorkWorkspace workspace;
        private readonly UiButton retry;
        private readonly WorkButton browse, newItem, linkToggle, pin, close, deleteItem, undoDelete;
        private readonly ToolTip tips = new ToolTip { InitialDelay = 350 };
        private readonly Label status, caption;
        private readonly SettingsColors colors;
        private readonly Func<List<WorkItem>, bool> persist;
        private readonly Timer autosave = new Timer { Interval = 650 };
        private readonly Timer motion = new Timer { Interval = 15 };
        private readonly Stopwatch motionClock = new Stopwatch();
        private Rectangle motionFrom, motionTo;
        private double opacityFrom, opacityTo;
        private int motionDuration, dpi = 96;
        private Action motionDone;
        private Point anchor;
        private bool saving, ready, moving, applyingBounds, dismissing;
        private bool pending, saveError;
        private int requestedIndex = -1;
        private int activeNote = -1;
        internal event Action<int> NoteChanged;
        internal int SelectedIndex { get { return workspace.SelectedIndex; } }
        internal bool Animating { get { return motion.Enabled; } }
        internal bool Browsing { get { return workspace.ListVisible; } }
        internal bool KeepOpen { get { return pin.Selected; } set { pin.Selected = value; pin.Invalidate(); } }
        internal WorkForm(Settings settings, Func<List<WorkItem>, bool> saveItems, WorkUndoHistory undoHistory = null)
        {
            persist = saveItems; SuspendLayout();
            Text = "工作追踪 · 随手记"; ClientSize = new Size(420, 242);
            FormBorderStyle = FormBorderStyle.None; MaximizeBox = false; MinimizeBox = false;
            ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Font = new Font("Microsoft YaHei UI", 9f); DoubleBuffered = true;
            caption = SettingsUi.Label(this, "随手记", 14, 11, 142, 24, 10);
            caption.Font = new Font("Microsoft YaHei UI", 11.5f, FontStyle.Bold);
            caption.TextAlign = ContentAlignment.MiddleLeft;
            caption.Cursor = Cursors.SizeAll;
            caption.MouseDown += DragPanel;
            MouseDown += delegate(object sender, MouseEventArgs e) { if (e.Y < Px(42)) DragPanel(sender, e); };
            browse = ActionButton(WorkGlyph.List, "切换关键词列表");
            browse.Click += delegate { if (workspace.ListVisible) workspace.BackToNote(); else workspace.FocusQuickEntry(); };
            newItem = ActionButton(WorkGlyph.Add, "快速新建关键词");
            newItem.Click += delegate { workspace.ShowEntry(true); };
            linkToggle = ActionButton(WorkGlyph.Link, "展开或收起链接");
            linkToggle.Click += delegate { workspace.ToggleCompactLink(); };
            pin = ActionButton(WorkGlyph.Pin, "保持面板展开（不置顶）");
            pin.Click += delegate { KeepOpen = !KeepOpen; };
            close = ActionButton(WorkGlyph.Close, "收起随手记"); close.Click += delegate { Dismiss(); };
            workspace = new WorkWorkspace(undoHistory) { Location = new Point(12, 44), Size = new Size(396, 160) };
            Controls.Add(workspace); workspace.LoadItems(settings.WorkItems, false); workspace.EnableCompact();
            status = SettingsUi.Label(this, "自动保存", 14, 214, 286, 22, 8.5f, true);
            status.Font = new Font("Microsoft YaHei UI", 8.5f);
            status.TextAlign = ContentAlignment.MiddleLeft;
            retry = SettingsUi.Button(this, "重试", 344, 208, 62); retry.Visible = false; retry.Click += delegate { SaveDraft(); };
            deleteItem = ActionButton(WorkGlyph.Remove, "删除当前关键词", "删除");
            deleteItem.Danger = true;
            deleteItem.Click += delegate
            {
                if (workspace.IsComposing) return;
                workspace.RemoveSelected();
                if (workspace.Count == 0) workspace.FocusQuickEntry(); else workspace.FocusNotes();
            };
            undoDelete = ActionButton(WorkGlyph.Undo, "撤销删除关键词", "撤销");
            undoDelete.Click += delegate { if (!workspace.IsComposing) workspace.UndoRemove(); };
            workspace.Changed += OnDraftChanged;
            workspace.ViewChanged += delegate { UpdatePanel(true); };
            autosave.Tick += delegate { autosave.Stop(); if (workspace.IsComposing) { autosave.Start(); return; } SaveDraft(); };
            motion.Tick += delegate { StepMotion(); };
            KeyPreview = true;
            KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (workspace.IsComposing) return;
                if (e.Control && (e.KeyCode == Keys.Enter || e.KeyCode == Keys.S)) { e.SuppressKeyPress = true; SaveDraft(); }
                else if (e.Control && (e.KeyCode == Keys.N || e.KeyCode == Keys.F)) { e.SuppressKeyPress = true; workspace.ShowEntry(e.KeyCode == Keys.N); }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; Dismiss(); }
            };
            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                // A successful flush needs no confirmation. Failed writes never
                // silently discard the only in-memory copy.
                if (e.CloseReason == CloseReason.UserClosing && !SaveDraft(true)) e.Cancel = true;
            };
            colors = WorkLook.Colors(settings); SettingsUi.Theme(this, colors); workspace.ApplyTheme(settings);
            caption.BackColor = status.BackColor = colors.Background;
            ResumeLayout(true);
        }
        private WorkButton ActionButton(WorkGlyph icon, string name, string text = "")
        {
            var action = new WorkButton { Text = text, Icon = icon, Round = text.Length == 0, AccessibleName = name };
            Controls.Add(action); tips.SetToolTip(action, name);
            return action;
        }
        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ClassStyle |= 0x00020000; // CS_DROPSHADOW
                p.ExStyle |= 0x80; // WS_EX_TOOLWINDOW
                return p;
            }
        }
        private int Px(int value) { return (int)Math.Round(value * dpi / 96.0); }
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e); dpi = Native.Dpi(Handle); workspace.SetCompactDpi(dpi);
            anchor = BarAnchor(OpeningPoint ?? Cursor.Position);
            UpdatePanel(false);
            if (PanelMotion.Enabled) Opacity = 0.01;
        }
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (requestedIndex >= 0) workspace.SelectItem(requestedIndex); else workspace.ShowEntry(requestedIndex == -1);
            UpdatePanel(false); ready = true;
            if (PanelMotion.Enabled)
            {
                var target = Bounds; applyingBounds = true; Top += Px(8); Opacity = 0.01; applyingBounds = false;
                Animate(target, 1, 150, null);
            }
        }
        private Point BarAnchor(Point click)
        {
            return new Point(click.X, Screen.FromPoint(click).WorkingArea.Bottom - Px(6));
        }
        internal void OpenAt(int index, Point click)
        {
            if (!Visible)
            {
                // Share the captured anchor with DpiDialog.OnLoad. Falling
                // back to a cursor on a different monitor changes the DPI.
                PositionAt(click);
                Show();
            }
            else anchor = BarAnchor(click);
            OpenItem(index);
        }
        internal void OpenItem(int index)
        {
            // Shown can be queued after Show returns; preserve the click target
            // so initial focus cannot jump back to search on the next message.
            requestedIndex = index;
            if (dismissing) { motion.Stop(); motionDone = null; dismissing = false; workspace.Enabled = true; Opacity = 1; }
            Activate();
            if (index >= 0) { workspace.SetCompactView(false, false); workspace.SelectItem(index); } else workspace.ShowEntry(index == -1);
            UpdatePanel(ready);
        }
        internal bool ReorderItem(int source, int target)
        {
            if (workspace.IsComposing || !SaveDraft(true)) return false;
            int selected = workspace.SelectedIndex;
            bool browsing = workspace.ListVisible;
            // Clear only the search filter; keep the same notes and current view.
            workspace.SelectItem(source); workspace.MoveItem(source, target);
            if (selected == source) selected = target;
            else if (source < selected && target >= selected) selected--;
            else if (source > selected && target <= selected) selected++;
            workspace.SelectItem(selected);
            if (browsing) workspace.FocusQuickEntry();
            return SaveDraft(true);
        }
        private bool ShowFooter { get { return !workspace.ListVisible || saveError; } }

        private void UpdatePanel(bool animate)
        {
            if (workspace == null || status == null || dismissing) return;
            bool list = workspace.ListVisible;
            int next = list ? -1 : workspace.SelectedIndex;
            if (next != activeNote)
            {
                activeNote = next;
                if (NoteChanged != null) NoteChanged(next);
            }
            browse.Icon = list ? WorkGlyph.Back : WorkGlyph.List;
            browse.Visible = !list || workspace.Creating || workspace.Count > 0;
            string hint = list ? workspace.ReturnsToList ? "返回列表" : "返回笔记" : "关键词列表  Ctrl+F";
            if (tips.GetToolTip(browse) != hint) tips.SetToolTip(browse, hint);
            linkToggle.Visible = !list;
            linkToggle.Selected = workspace.LinkVisible;
            linkToggle.Emphasis = workspace.HasLink;
            linkToggle.Invalidate();
            newItem.Visible = !workspace.Creating;
            caption.Text = !list ? "工作笔记" : workspace.Creating ? "新建关键词" : "关键词列表";
            deleteItem.Visible = !list && workspace.SelectedIndex >= 0;
            undoDelete.Visible = !list && workspace.CanUndoRemove;
            status.Visible = ShowFooter;
            if (!IsHandleCreated) return;
            var target = PanelMotion.Place(anchor, new Size(Px(420), workspace.PreferredCompactHeight + Px(48 + (ShowFooter ? 42 : 0))), Screen.FromPoint(anchor).WorkingArea);
            LayoutPanel();
            if (motion.Enabled && motionTo == target) return;
            if (Bounds == target && !motion.Enabled) return;
            if (animate && ready) Animate(target, 1, 150, null);
            else SetPanelBounds(target);
        }
        private void LayoutPanel()
        {
            if (workspace == null || status == null) return;
            int right = Width - Px(15);
            foreach (var action in new[] { close, pin, linkToggle, newItem, browse })
            {
                if (!action.Visible) continue;
                right -= Px(28);
                action.SetBounds(right, Px(10), Px(28), Px(28));
                right -= Px(7);
            }
            caption.SetBounds(Px(46), Px(8), Math.Max(Px(70), right - Px(50)), Px(32));
            workspace.SetBounds(Px(12), Px(48), Math.Max(Px(100), ClientSize.Width - Px(24)),
                Math.Max(Px(78), ClientSize.Height - Px(48 + (ShowFooter ? 42 : 0))));
            right = Width - Px(14);
            foreach (var button in new UiButton[] { deleteItem, undoDelete, retry })
            {
                if (button == null || !button.Visible) continue;
                right -= Px(52); button.SetBounds(right, ClientSize.Height - Px(35), Px(52), Px(28)); right -= Px(6);
            }
            status.SetBounds(Px(39), ClientSize.Height - Px(35), Math.Max(Px(100), right - Px(43)), Px(28));
            Invalidate();
        }
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Width > 2 && Height > 2)
                using (var mask = SettingsUi.Round(ClientRectangle, Px(ResourcePanel.Radius))) Region = new Region(mask);
            LayoutPanel();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); if (colors == null || Width < 3 || Height < 3) return;
            var g = e.Graphics;
            WorkLook.Fill(g, new Rectangle(0, 0, Width - 1, Height - 1), Px(ResourcePanel.Radius), colors.Background, colors.Border);
            WorkLook.Glyph(g, workspace.Creating ? WorkGlyph.Add : workspace.ListVisible ? WorkGlyph.List : WorkGlyph.Note,
                colors.Action, Px(18), Px(14), Px(20));
            if (!ShowFooter) return;
            if (saveError || pending)
                WorkLook.Glyph(g, WorkGlyph.Note, colors.Muted, Px(19), ClientSize.Height - Px(29), Px(16));
            else
                WorkLook.Glyph(g, WorkGlyph.Done, colors.Action, Px(19), ClientSize.Height - Px(29), Px(16));
        }
        private void DragPanel(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || dismissing) return;
            motion.Stop(); Opacity = 1; moving = true;
            try { PanelMotion.ReleaseCapture(); PanelMotion.SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero); }
            finally
            {
                moving = false; anchor = new Point(Left + Width / 2, Bottom);
                SetPanelBounds(PanelMotion.Place(anchor, Size, Screen.FromRectangle(Bounds).WorkingArea));
                anchor = new Point(Left + Width / 2, Bottom);
            }
        }
        private void SetPanelBounds(Rectangle bounds) { applyingBounds = true; try { Bounds = bounds; } finally { applyingBounds = false; } }
        protected override void OnLocationChanged(EventArgs e)
        {
            base.OnLocationChanged(e);
            if (ready && !applyingBounds && !motion.Enabled) anchor = new Point(Left + Width / 2, Bottom);
        }
        private void Animate(Rectangle target, double opacity, int duration, Action complete)
        {
            motion.Stop(); motionDone = null;
            if (!PanelMotion.Enabled) { SetPanelBounds(target); Opacity = opacity; if (complete != null) complete(); return; }
            motionFrom = Bounds; motionTo = target; opacityFrom = Opacity; opacityTo = opacity; motionDuration = duration; motionDone = complete;
            motionClock.Restart(); motion.Start();
        }
        private void StepMotion()
        {
            double progress = Math.Min(1, motionClock.Elapsed.TotalMilliseconds / motionDuration);
            if (!PanelMotion.Enabled) progress = 1;
            SetPanelBounds(PanelMotion.Blend(motionFrom, motionTo, progress));
            Opacity = opacityFrom + (opacityTo - opacityFrom) * PanelMotion.Ease(progress);
            if (progress < 1) return;
            motion.Stop(); var complete = motionDone; motionDone = null; if (complete != null) complete();
        }
        internal void Dismiss()
        {
            if (dismissing || !SaveDraft(true)) return;
            if (!Visible) { Close(); return; }
            dismissing = true; workspace.Enabled = false;
            var target = Bounds; target.Offset(0, Px(6));
            Animate(target, 0, 110, delegate { Close(); });
        }
        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (!ready || moving || dismissing || KeepOpen || workspace.Reordering || !IsHandleCreated) return;
            BeginInvoke(new MethodInvoker(delegate { if (!IsDisposed && Visible && !ContainsFocus && !moving && !KeepOpen && !workspace.IsComposing && !workspace.Reordering) Dismiss(); }));
        }
        private void OnDraftChanged()
        {
            if (saving) return;
            bool dismissedError = saveError;
            autosave.Stop(); retry.Visible = saveError = false;
            pending = workspace.IsDirty;
            status.Text = pending ? "正在保存…" : "已保存";
            if (pending) autosave.Start();
            if (dismissedError) UpdatePanel(true);
            else Invalidate();
        }
        internal bool HasUnsavedChanges { get { return workspace.IsDirty; } }
        internal bool SaveDraft(bool focusError = false)
        {
            autosave.Stop();
            if (workspace.IsComposing) { status.Text = "请完成输入后再收起"; autosave.Start(); return false; }
            if (!workspace.IsDirty) return true;
            List<WorkItem> result; string error;
            if (!workspace.TryGetItems(out result, out error, focusError)) { status.Text = error; saveError = true; UpdatePanel(true); return false; }
            bool success;
            try { saving = true; success = persist(result); }
            catch { success = false; }
            finally { saving = false; }
            if (!success) { status.Text = "保存失败，已保留草稿"; retry.Visible = saveError = true; UpdatePanel(true); return false; }
            saving = true; try { workspace.MarkSaved(); } finally { saving = false; }
            status.Text = "已保存"; retry.Visible = saveError = pending = false; UpdatePanel(true); return true;
        }
        protected override void Dispose(bool disposing) { if (disposing) { autosave.Dispose(); motion.Dispose(); tips.Dispose(); } base.Dispose(disposing); }
    }
}
